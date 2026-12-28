#!/usr/bin/env bash
# Signs the application bundle in a macOS archive, has Apple notarize it and packs it twice: as an
# archive again and as a disk image (.dmg), which is signed and notarized as well.
# Runs on macOS only. It never starts the application, so it may run beside the credentials.
#
#   eng/macos/sign.sh <archive.tar.gz> <output directory>
#
# Credentials, all from the environment (docs/release-process.md, "macOS signature"):
#   MACOS_CERTIFICATE           Developer ID Application certificate with its key, .p12 in base64
#   MACOS_CERTIFICATE_PASSWORD  password of the .p12
#   APPLE_API_KEY               App Store Connect API key, content of the .p8 file
#   APPLE_API_KEY_ID            its key ID
#   APPLE_API_ISSUER_ID         its issuer ID
#
# With none of them the archive is passed on unchanged and the disk image is not signed, with a
# warning; with only some of them the script fails. MACOS_AD_HOC=1 signs without a certificate and
# without notarization: CI uses it to try the bundle under the same hardened runtime.
set -euo pipefail

archive="${1:?usage: sign.sh <archive.tar.gz> <output directory>}"
output="${2:?usage: sign.sh <archive.tar.gz> <output directory>}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
name="$(basename "$archive" .tar.gz)"
mkdir -p "$output"

missing=""
present=""
for variable in MACOS_CERTIFICATE MACOS_CERTIFICATE_PASSWORD APPLE_API_KEY APPLE_API_KEY_ID APPLE_API_ISSUER_ID; do
  if [ -n "${!variable:-}" ]; then present="$present $variable"; else missing="$missing $variable"; fi
done

ad_hoc="${MACOS_AD_HOC:-}"
if [ -z "$ad_hoc" ] && [ -z "$present" ]; then
  echo "::warning title=macOS archive not signed::No signing credentials are set; $name is released without a signature."
  unsigned=1
else
  unsigned=""
fi
if [ -z "$ad_hoc" ] && [ -z "$unsigned" ] && [ -n "$missing" ]; then
  echo "::error title=Signing credentials incomplete::Missing:$missing"
  exit 1
fi

# mktemp makes the folder private to this account, which protects the key files in it. The umask stays
# as it is: codesign and stapler add files to the bundle that every user of a Mac has to read.
umask 022
work="$(mktemp -d)"
keychain="$work/signing.keychain-db"
cleanup() {
  security delete-keychain "$keychain" 2>/dev/null || true
  rm -rf "$work"
}
trap cleanup EXIT

# The bundle keeps the permissions it was packed with.
mkdir "$work/content"
tar -xpzf "$archive" -C "$work/content"
app="$work/content/$name/EdsDcf Studio.app"

# The disk image shows the application beside a link to the Applications folder, to drag it there.
# The license is inside the bundle. The window's layout comes from generate-disk-image-layout.py.
create_disk_image() {
  local folder="$work/disk-image"
  mkdir "$folder"
  ditto "$app" "$folder/$(basename "$app")"
  ln -s /Applications "$folder/Applications"
  cp "$here/disk-image.DS_Store" "$folder/.DS_Store"
  # ULMO is LZMA, a quarter smaller than the archive.
  # hdiutil now and then reports "Resource busy" when the system scans the new volume.
  local attempt
  for attempt in 1 2 3 4 5; do
    if hdiutil create -volname "EdsDcf Studio" -srcfolder "$folder" -fs HFS+ -format ULMO -ov "$disk_image"; then
      return 0
    fi
    echo "hdiutil failed, attempt $attempt"
    sleep 10
  done
  echo "::error title=No disk image::hdiutil could not create $name.dmg."
  return 1
}
disk_image="$output/$name.dmg"

if [ -n "$unsigned" ]; then
  cp "$archive" "$output/"
  create_disk_image
  exit 0
fi

entitlements="$work/entitlements.plist"
cp "$here/entitlements.plist" "$entitlements"

if [ -n "$ad_hoc" ]; then
  identity="-"
  timestamp="--timestamp=none"
  # Without a certificate there is no team the libraries and the executable could share.
  /usr/libexec/PlistBuddy -c "Add :com.apple.security.cs.disable-library-validation bool true" "$entitlements"
else
  printf '%s' "$MACOS_CERTIFICATE" | base64 -D > "$work/certificate.p12"
  printf '%s\n' "$APPLE_API_KEY" > "$work/key.p8"
  keychain_password="$(uuidgen)"
  security create-keychain -p "$keychain_password" "$keychain"
  security set-keychain-settings -lut 7200 "$keychain"
  security unlock-keychain -p "$keychain_password" "$keychain"
  security import "$work/certificate.p12" -k "$keychain" -f pkcs12 -P "$MACOS_CERTIFICATE_PASSWORD" -T /usr/bin/codesign
  security set-key-partition-list -S apple-tool:,apple: -s -k "$keychain_password" "$keychain" > /dev/null
  security list-keychains -d user -s "$keychain" login.keychain-db

  identity="$(security find-identity -v -p codesigning "$keychain" | awk '/"Developer ID Application: / { print $2; exit }')"
  if [ -z "$identity" ]; then
    echo "::error title=No usable certificate::MACOS_CERTIFICATE holds no valid Developer ID Application certificate with its private key."
    exit 1
  fi
  timestamp="--timestamp"
fi

# From the inside out: the libraries first, then the bundle, which signs the executable and seals
# the resources. Only the executable gets entitlements.
find "$app/Contents/MacOS" -name '*.dylib' -print0 |
  xargs -0 codesign --force --options runtime "$timestamp" --sign "$identity"
codesign --force --options runtime "$timestamp" --entitlements "$entitlements" --sign "$identity" "$app"
codesign --verify --deep --strict --verbose=2 "$app"

notary() {
  local command="$1"
  shift
  xcrun notarytool "$command" "$@" --key "$work/key.p8" --key-id "$APPLE_API_KEY_ID" --issuer "$APPLE_API_ISSUER_ID"
}

# Sends a file to Apple and waits for the answer.
notarize() {
  local file="$1" submission status
  # A rejected submission is not an error to notarytool in every version: read the status.
  notary submit "$file" --wait --timeout 90m --output-format json > "$work/result.json" || true
  cat "$work/result.json"
  echo
  submission="$(plutil -extract id raw -o - "$work/result.json" || true)"
  status="$(plutil -extract status raw -o - "$work/result.json" || true)"
  if [ "$status" != "Accepted" ]; then
    # The log says which file Apple objects to. There is none while Apple is still working.
    [ -z "$submission" ] || notary log "$submission" || true
    echo "::error title=Not notarized::Apple's answer for $(basename "$file") of $name: ${status:-none}"
    exit 1
  fi
}

# The ticket travels with the bundle, so the first start needs no network. The bundle therefore goes
# to Apple before the disk image is made from it: a ticket for the image alone would stay behind when
# the application is dragged out of it.
if [ -z "$ad_hoc" ]; then
  ditto -c -k --keepParent "$app" "$work/submission.zip"
  notarize "$work/submission.zip"
  xcrun stapler staple "$app"
fi

# No AppleDouble files: another tar would unpack them into the bundle and break the signature.
COPYFILE_DISABLE=1 tar --no-mac-metadata --no-xattrs -C "$work/content" -czf "$output/$name.tar.gz" "$name"
echo "$output/$name.tar.gz"

create_disk_image
codesign --force "$timestamp" --sign "$identity" "$disk_image"
if [ -z "$ad_hoc" ]; then
  notarize "$disk_image"
  xcrun stapler staple "$disk_image"
fi
echo "$disk_image"
