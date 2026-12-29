#!/usr/bin/env bash
# Wraps the Linux build of EdsDcf Studio in an AppImage: one file that starts without unpacking.
#
#   eng/linux/package-appimage.sh <version> <rid>          e.g.  eng/linux/package-appimage.sh 1.0.0 linux-x64
#
# Run eng/package-release.sh with the same arguments first: the AppImage holds the files of that
# archive, so both downloads contain the same executable.
#
# Output: artifacts/release/EdsDcfStudio-<version>-<rid>.AppImage
#
# Both architectures are built on Linux x64: the image is a file system behind a prebuilt runtime,
# and nothing of the target is started here.
set -euo pipefail

version="${1:?usage: package-appimage.sh <version> <rid>}"
rid="${2:?usage: package-appimage.sh <version> <rid>}"

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
name="EdsDcfStudio-$version-$rid"
stage_dir="$root/artifacts/stage/$name"
app_dir="$root/artifacts/stage/$name.AppDir"
tools_dir="$root/artifacts/tools/appimage"
output="$root/artifacts/release/$name.AppImage"

# Both tools are pinned by version and hash. The runtime becomes the first bytes of the released
# file and appimagetool writes the rest, so neither may change without a commit.
tool_url="https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage"
tool_hash="ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0"
runtime_url="https://github.com/AppImage/type2-runtime/releases/download/20251108"
case "$rid" in
  linux-x64)
    arch="x86_64"
    runtime_hash="2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d"
    ;;
  linux-arm64)
    arch="aarch64"
    runtime_hash="00cbdfcf917cc6c0ff6d3347d59e0ca1f7f45a6df1a428a0d6d8a78664d87444"
    ;;
  *)
    echo "No AppImage for '$rid': linux-x64 or linux-arm64." >&2
    exit 2
    ;;
esac

if [ ! -x "$stage_dir/EdsDcfStudio" ]; then
  echo "'$stage_dir' is missing. Run eng/package-release.sh $version $rid first." >&2
  exit 1
fi

# fetch <url> <sha256> <file>
fetch() {
  if ! sha256sum --check --status <<< "$2  $3" 2>/dev/null; then
    curl --fail --silent --show-error --location --retry 3 --output "$3" "$1"
    sha256sum --check --quiet <<< "$2  $3"
  fi
}

mkdir -p "$tools_dir"
tool="$tools_dir/appimagetool"
runtime="$tools_dir/runtime-$arch"
fetch "$tool_url" "$tool_hash" "$tool"
fetch "$runtime_url/runtime-$arch" "$runtime_hash" "$runtime"
chmod +x "$tool"

rm -rf "$app_dir" "$output"
mkdir -p "$app_dir/usr/bin" "$app_dir/usr/share/applications" "$app_dir/usr/share/mime/packages" \
  "$app_dir/usr/share/icons/hicolor/256x256/apps" "$app_dir/usr/share/doc/eds-dcf-studio"

cp "$stage_dir/EdsDcfStudio" "$app_dir/usr/bin/"
# The application looks for the manual beside its executable.
cp -R "$stage_dir/Manual" "$app_dir/usr/bin/"
cp -R "$stage_dir/LICENSE" "$stage_dir/THIRD-PARTY-NOTICES.md" "$stage_dir/Licenses" "$app_dir/usr/share/doc/eds-dcf-studio/"
cp "$stage_dir/eds-dcf-studio.desktop" "$app_dir/usr/share/applications/"
cp "$stage_dir/eds-dcf-studio-mime.xml" "$app_dir/usr/share/mime/packages/"
# The 256-pixel icon of the Store package is the application icon without a background.
cp "$root/eng/msix/Assets/Square44x44Logo.targetsize-256_altform-unplated.png" \
  "$app_dir/usr/share/icons/hicolor/256x256/apps/eds-dcf-studio.png"

# What the AppImage format reads from the top level: what to start, the desktop entry and the icon.
ln -s usr/bin/EdsDcfStudio "$app_dir/AppRun"
ln -s usr/share/applications/eds-dcf-studio.desktop "$app_dir/eds-dcf-studio.desktop"
ln -s usr/share/icons/hicolor/256x256/apps/eds-dcf-studio.png "$app_dir/eds-dcf-studio.png"
ln -s eds-dcf-studio.png "$app_dir/.DirIcon"

# appimagetool is an AppImage itself; unpacking it instead of mounting it needs no FUSE.
ARCH="$arch" APPIMAGE_EXTRACT_AND_RUN=1 "$tool" --no-appstream --runtime-file "$runtime" "$app_dir" "$output"
echo "$output"
