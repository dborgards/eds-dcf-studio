#!/usr/bin/env bash
# Starts the application in the App Sandbox and checks that a file the user opened comes back after
# a restart. Runs on macOS only, on an application that package-store.sh signed with MACOS_AD_HOC=1.
#
#   eng/macos/check-store.sh <application bundle> <device description>
set -euo pipefail

app="$(cd "$(dirname "${1:?usage: check-store.sh <application bundle> <device description>}")" && pwd)/$(basename "$1")"
source="${2:?usage: check-store.sh <application bundle> <device description>}"
identifier="$(plutil -extract CFBundleIdentifier raw -o - "$app/Contents/Info.plist")"
data="$HOME/Library/Containers/$identifier/Data/Library/Application Support/EdsDcfStudio"

# Outside the container and outside the temporary folder: only what is handed over can be read.
folder="$HOME/store-check"
mkdir -p "$folder"
file="$folder/$(basename "$source")"
cp "$source" "$file"

stop() {
  pkill -x EdsDcfStudio || true
  for _ in $(seq 20); do pgrep -x EdsDcfStudio > /dev/null || return 0; sleep 0.5; done
  pkill -9 -x EdsDcfStudio || true
}
trap stop EXIT

in_session() { plutil -extract session json -o - "$data/settings.json" 2>/dev/null | grep -qF "$(basename "$file")"; }
wait_for() { for _ in $(seq 60); do "$@" && return 0; sleep 0.5; done; return 1; }
fail() {
  echo "::error title=Mac App Store variant::$1"
  cat "$data/settings.json" 2>/dev/null || true
  exit 1
}

echo "Opening the file as Finder does"
open -n -a "$app" "$file"
wait_for in_session || fail "The sandboxed application did not open the file."
wait_for test -s "$data/file-grants.json" || fail "The access to the file was not kept."
sleep 2
stop

# The application drops a file of the last session that it cannot read.
echo "Starting again without the file"
open -n -a "$app"
sleep 10
pgrep -x EdsDcfStudio > /dev/null || fail "The application ended on its own."
in_session || fail "After a restart the sandboxed application could not read the file."
stop

echo "Starting again without the kept access"
rm "$data/file-grants.json"
open -n -a "$app"
sleep 10
if in_session; then fail "The file was readable without the kept access: this check proves nothing."; fi
echo "The file came back after a restart, and only with the kept access."
