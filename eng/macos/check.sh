#!/usr/bin/env bash
# Unpacks a macOS archive or disk image the way a user would, checks its signature and starts the
# application.
# Runs on macOS only, on the architecture of the archive, and needs no credentials.
#
#   eng/macos/check.sh <archive.tar.gz | image.dmg>
set -euo pipefail

package="${1:?usage: check.sh <archive.tar.gz | image.dmg>}"
name="$(basename "$package")"
work="$(mktemp -d)"
pid=""
volume=""
cleanup() {
  [ -z "$pid" ] || kill "$pid" 2>/dev/null || true
  [ -z "$volume" ] || hdiutil detach -force -quiet "$volume" || true
  rm -rf "$work"
}
trap cleanup EXIT

case "$package" in
  *.dmg)
    # The image has a signature of its own, and Gatekeeper judges it when it is opened.
    details="$(codesign --display --verbose=2 "$package" 2>&1 || true)"
    echo "$details"
    if grep -q '^Authority=Developer ID Application: ' <<< "$details"; then
      codesign --verify --strict --verbose=2 "$package"
      xcrun stapler validate "$package"
      spctl --assess --type open --context context:primary-signature --verbose=2 "$package"
    fi
    volume="$work/volume"
    mkdir "$volume"
    hdiutil attach -readonly -nobrowse -noautoopen -mountpoint "$volume" "$package"
    if [ "$(readlink "$volume/Applications")" != /Applications ] || [ ! -f "$volume/.DS_Store" ]; then
      echo "::error title=Disk image incomplete::$name lacks the link to Applications or the window layout."
      exit 1
    fi
    app="$work/EdsDcf Studio.app"
    ditto "$volume/EdsDcf Studio.app" "$app"
    hdiutil detach "$volume" || hdiutil detach -force "$volume"
    volume=""
    ;;
  *)
    tar -xpzf "$package" -C "$work"
    app="$work/$(basename "$package" .tar.gz)/EdsDcf Studio.app"
    ;;
esac

# Copied to /Applications, the bundle has to work for every user of the Mac.
private="$(find "$app" ! -perm -o=r -o -type d ! -perm -o=x)"
if [ -n "$private" ]; then
  echo "::error title=Private files::Only one account can read these files of $name:"
  echo "$private"
  exit 1
fi

details="$(codesign --display --verbose=2 "$app" 2>&1 || true)"
echo "$details"

if grep -q '^Authority=Developer ID Application: ' <<< "$details"; then
  codesign --verify --deep --strict --verbose=2 "$app"
  xcrun stapler validate "$app"
  # What Gatekeeper decides about a download.
  xattr -w com.apple.quarantine "0081;00000000;Safari;" "$app"
  spctl --assess --type execute --verbose=2 "$app"
  xattr -d com.apple.quarantine "$app"
elif grep -q '^Sealed Resources version' <<< "$details"; then
  codesign --verify --deep --strict --verbose=2 "$app"
  echo "::notice title=macOS signature::$name has an ad-hoc signature only."
else
  echo "::warning title=macOS signature::$name is not signed."
fi

# A missing entitlement or a library the hardened runtime refuses ends the process within a second.
mkdir "$work/home"
HOME="$work/home" "$app/Contents/MacOS/EdsDcfStudio" > "$work/output.txt" 2>&1 &
pid=$!
for _ in $(seq 15); do
  sleep 1
  if ! kill -0 "$pid" 2>/dev/null; then
    status=0
    wait "$pid" || status=$?
    pid=""
    cat "$work/output.txt"
    echo "::error title=Does not start::$name ended on its own with exit code $status."
    exit 1
  fi
done
# Skia is loaded for the first frame, so its presence says that a window was drawn.
libraries="$(vmmap "$pid" 2>/dev/null | grep -oE 'lib(AvaloniaNative|SkiaSharp|HarfBuzzSharp)\.dylib' | sort -u | tr '\n' ' ' || true)"
echo "Running after 15 seconds, with: $libraries"
cat "$work/output.txt"
