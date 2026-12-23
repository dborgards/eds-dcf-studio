#!/usr/bin/env bash
# Unpacks a macOS archive the way a user would, checks its signature and starts the application.
# Runs on macOS only, on the architecture of the archive, and needs no credentials.
#
#   eng/macos/check.sh <archive.tar.gz>
set -euo pipefail

archive="${1:?usage: check.sh <archive.tar.gz>}"
name="$(basename "$archive" .tar.gz)"
work="$(mktemp -d)"
pid=""
cleanup() {
  [ -z "$pid" ] || kill "$pid" 2>/dev/null || true
  rm -rf "$work"
}
trap cleanup EXIT

tar -xpzf "$archive" -C "$work"
app="$work/$name/EdsDcf Studio.app"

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
