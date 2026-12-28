#!/usr/bin/env bash
# Makes the Mac App Store package out of a macOS archive: the same application, sandboxed.
# Runs on macOS only. It never starts the application, so it may run beside the credentials.
#
#   eng/macos/package-store.sh <archive-osx-arm64.tar.gz> <output directory>
#
# Credentials, all from the environment (docs/release-process.md, "Mac App Store"):
#   MAC_STORE_CERTIFICATES          Apple Distribution and Mac Installer Distribution certificate
#                                   with their keys, one .p12 in base64
#   MAC_STORE_CERTIFICATES_PASSWORD password of the .p12
#   MAC_STORE_PROFILE               Mac App Store provisioning profile, .provisionprofile in base64
#
# With none of them nothing is made, with a notice; with only some of them the script fails.
# MACOS_AD_HOC=1 signs without a certificate and leaves the application itself in the output
# directory: CI starts that in the sandbox. A package signed for the Store starts on no Mac before
# Apple has signed it again.
#
# BUILD_NUMBER is the build (CFBundleVersion). App Store Connect takes each one once per version.
set -euo pipefail

archive="${1:?usage: package-store.sh <archive.tar.gz> <output directory>}"
output="${2:?usage: package-store.sh <archive.tar.gz> <output directory>}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
name="$(basename "$archive" .tar.gz)"
mkdir -p "$output"

missing=""
present=""
for variable in MAC_STORE_CERTIFICATES MAC_STORE_CERTIFICATES_PASSWORD MAC_STORE_PROFILE; do
  if [ -n "${!variable:-}" ]; then present="$present $variable"; else missing="$missing $variable"; fi
done

ad_hoc="${MACOS_AD_HOC:-}"
if [ -z "$ad_hoc" ] && [ -z "$present" ]; then
  echo "::notice title=No Mac App Store package::No Mac App Store credentials are set."
  exit 0
fi
if [ -z "$ad_hoc" ] && [ -n "$missing" ]; then
  echo "::error title=Mac App Store credentials incomplete::Missing:$missing"
  exit 1
fi

umask 022
work="$(mktemp -d)"
keychain="$work/signing.keychain-db"
cleanup() {
  security delete-keychain "$keychain" 2>/dev/null || true
  rm -rf "$work"
}
trap cleanup EXIT

mkdir "$work/content"
tar -xpzf "$archive" -C "$work/content"
app="$work/content/$name/EdsDcf Studio.app"
plist="$app/Contents/Info.plist"
entitlements="$work/entitlements.plist"
cp "$here/store-entitlements.plist" "$entitlements"

# The oldest system .NET 10 supports. The Store takes an application for Apple silicon alone only with a
# minimum from macOS 12 on.
plutil -replace LSMinimumSystemVersion -string "15.0" "$plist"
plutil -replace CFBundleSupportedPlatforms -json '["MacOSX"]' "$plist"
plutil -replace CFBundleVersion -string "${BUILD_NUMBER:-1}" "$plist"
# Nothing in the application encrypts data, which App Store Connect otherwise asks at every upload.
plutil -replace ITSAppUsesNonExemptEncryption -bool false "$plist"
# The Store shows these languages, and the system's dialogs follow them.
languages="$(find "$root/src/EdsDcfStudio.Presentation/Localization" -name 'Strings.*.resx' |
  sed -E 's#.*/Strings\.(.+)\.resx#"\1"#' | grep -v '"resx"' | sort | paste -sd, -)"
plutil -replace CFBundleLocalizations -json "[\"en\",$languages]" "$plist"
# The application writes these files too; the sandbox hands them over accordingly.
sed -i '' 's#<string>Viewer</string>#<string>Editor</string>#' "$plist"
plutil -lint "$plist"

if [ -n "$ad_hoc" ]; then
  identity="-"
  options=(--timestamp=none)
else
  printf '%s' "$MAC_STORE_CERTIFICATES" | base64 -D > "$work/certificates.p12"
  printf '%s' "$MAC_STORE_PROFILE" | base64 -D > "$app/Contents/embedded.provisionprofile"
  security cms -D -i "$app/Contents/embedded.provisionprofile" > "$work/profile.plist"

  # The signature has to claim what the profile allows, no more and no less.
  for key in com.apple.application-identifier com.apple.developer.team-identifier; do
    value="$(/usr/libexec/PlistBuddy -c "Print :Entitlements:$key" "$work/profile.plist")"
    /usr/libexec/PlistBuddy -c "Add :$key string $value" "$entitlements"
  done
  identifier="$(/usr/libexec/PlistBuddy -c "Print :com.apple.application-identifier" "$entitlements")"
  bundle_identifier="$(plutil -extract CFBundleIdentifier raw -o - "$plist")"
  if [ "${identifier#*.}" != "$bundle_identifier" ]; then
    echo "::error title=Wrong provisioning profile::MAC_STORE_PROFILE is for $identifier, the application is $bundle_identifier."
    exit 1
  fi

  keychain_password="$(uuidgen)"
  security create-keychain -p "$keychain_password" "$keychain"
  security set-keychain-settings -lut 7200 "$keychain"
  security unlock-keychain -p "$keychain_password" "$keychain"
  security import "$work/certificates.p12" -k "$keychain" -f pkcs12 -P "$MAC_STORE_CERTIFICATES_PASSWORD" -T /usr/bin/codesign -T /usr/bin/productbuild
  security set-key-partition-list -S apple-tool:,apple: -s -k "$keychain_password" "$keychain" > /dev/null
  security list-keychains -d user -s "$keychain" login.keychain-db

  # Both kinds have an older name, which Apple still gives out for the Mac.
  identity="$(security find-identity -v -p codesigning "$keychain" |
    awk '/"(Apple Distribution|3rd Party Mac Developer Application): / { print $2; exit }')"
  installer="$(security find-identity -v "$keychain" |
    awk '/"(Mac Installer Distribution|3rd Party Mac Developer Installer): / { print $2; exit }')"
  lacking=""
  [ -n "$identity" ] || lacking="Apple Distribution"
  [ -n "$installer" ] || lacking="${lacking:+$lacking and }Mac Installer Distribution"
  if [ -n "$lacking" ]; then
    # What was found, also what macOS does not trust, with the reason. The last list has every certificate:
    # one that is only there has no private key, or shares it with another certificate.
    security find-identity -p codesigning "$keychain"
    security find-identity "$keychain"
    echo "All certificates:"
    security find-certificate -a -p "$keychain" | awk -v folder="$work" \
      '/BEGIN CERTIFICATE/ { file = folder "/found-" ++n ".pem" } { print > file }'
    for certificate in "$work"/found-*.pem; do
      [ ! -f "$certificate" ] || openssl x509 -in "$certificate" -noout -subject -issuer -dates
    done
    echo "::error title=No usable certificate::MAC_STORE_CERTIFICATES holds no valid certificate with its private key for: $lacking."
    exit 1
  fi
  options=(--timestamp)
fi

# App Store Connect refuses files that are marked as downloaded.
xattr -cr "$app"

find "$app/Contents/MacOS" -name '*.dylib' -print0 | xargs -0 codesign --force "${options[@]}" --sign "$identity"
codesign --force "${options[@]}" --entitlements "$entitlements" --sign "$identity" "$app"
codesign --verify --deep --strict --verbose=2 "$app"

package="$output/$name-app-store.pkg"
if [ -n "$ad_hoc" ]; then
  productbuild --component "$app" /Applications "$package"
  ditto "$app" "$output/EdsDcf Studio.app"
else
  productbuild --component "$app" /Applications --sign "$installer" --keychain "$keychain" --timestamp "$package"
  pkgutil --check-signature "$package"
fi
echo "$package"
