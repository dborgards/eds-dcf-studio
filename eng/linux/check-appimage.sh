#!/usr/bin/env bash
# Starts an AppImage the way a user would and checks that it draws a window. Runs on the
# architecture of the AppImage and needs xvfb-run, because build agents have no display.
#
#   eng/linux/check-appimage.sh <file.AppImage>
set -euo pipefail

image="$(realpath "${1:?usage: check-appimage.sh <file.AppImage>}")"
name="$(basename "$image")"
work="$(mktemp -d)"
pid=""
cleanup() {
  # The whole group: xvfb-run, the display and the application.
  [ -z "$pid" ] || kill -- "-$pid" 2>/dev/null || true
  [ -z "$pid" ] || wait "$pid" 2>/dev/null || true
  rm -rf "$work"
}
trap cleanup EXIT

# Downloads arrive without the executable bit.
cp "$image" "$work/$name"
chmod +x "$work/$name"

# Mounting needs FUSE, which a build agent may not have; the runtime can unpack itself instead.
if ! command -v fusermount3 > /dev/null && ! command -v fusermount > /dev/null || [ ! -e /dev/fuse ]; then
  echo "::notice title=AppImage::No FUSE here, $name is unpacked instead of mounted."
  export APPIMAGE_EXTRACT_AND_RUN=1
fi

mkdir "$work/home"
HOME="$work/home" XDG_CONFIG_HOME="$work/home/.config" \
  setsid xvfb-run --auto-servernum "$work/$name" > "$work/output.txt" 2>&1 &
pid=$!

# Skia is loaded for the first frame, so its presence says that a window was drawn.
drawn() {
  local process
  for process in $(pgrep --pgroup "$pid" || true); do
    if grep -qs 'libSkiaSharp' "/proc/$process/maps"; then
      return 0
    fi
  done
  return 1
}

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
cat "$work/output.txt"
if ! drawn; then
  echo "::error title=No window::$name runs, but has not drawn a window after 15 seconds."
  exit 1
fi
echo "$name is running after 15 seconds and has drawn its window."
