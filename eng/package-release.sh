#!/usr/bin/env bash
# Publishes EdsDcf Studio for one runtime identifier and archives it.
#
#   eng/package-release.sh <version> <rid>          e.g.  eng/package-release.sh 1.0.0 win-x64
#
# Output: artifacts/release/EdsDcfStudio-<version>-<rid>.zip (Windows) or .tar.gz (Linux, macOS;
# tar keeps the executable bit, zip tooling on those platforms often does not).
#
# The application is published self-contained as a single file, so the archive holds one
# executable plus the license files (those of the packages in Licenses/; on Linux also the desktop entry and MIME types for file
# associations) and the user manual (Manual/, two PDFs) — nothing to install, no .NET runtime
# required on the target.
# On macOS the executable is wrapped in an application bundle, "EdsDcf Studio.app", which gives it
# its icon and name in Finder and the Dock, and declares the file types it opens.
# Every RID is built on Linux: a self-contained publish only needs the runtime pack for the
# target, which restore downloads.
set -euo pipefail

version="${1:?usage: package-release.sh <version> <rid>}"
rid="${2:?usage: package-release.sh <version> <rid>}"

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
publish_dir="$root/artifacts/publish/$rid"
release_dir="$root/artifacts/release"
name="EdsDcfStudio-$version-$rid"
stage_dir="$root/artifacts/stage/$name"

rm -rf "$publish_dir" "$stage_dir"
mkdir -p "$release_dir" "$stage_dir"

# Elsewhere the native libraries travel inside the executable, which unpacks them at start. On macOS
# they stay files of the bundle: only then can each be signed, and the hardened runtime refuses a
# library that is not signed like the executable.
case "$rid" in
  osx-*) embed_native=false ;;
  *)     embed_native=true ;;
esac

dotnet publish "$root/src/EdsDcfStudio.App/EdsDcfStudio.App.csproj" \
  --configuration Release \
  --runtime "$rid" \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=$embed_native \
  -p:PublishReadyToRun=true \
  -p:DebugType=none \
  -p:Version="$version" \
  --output "$publish_dir"

# What went into the executable, for the SBOM (eng/complete-sbom.mjs): the publish's dependency list
# and the hash of the .NET runtime pack, which restore put into the NuGet package folder.
sbom_dir="$root/artifacts/sbom/$rid"
packages_dir="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
rm -rf "$sbom_dir"
mkdir -p "$sbom_dir"
deps="$root/src/EdsDcfStudio.App/obj/Release/net10.0/$rid/EdsDcfStudio.deps.json"
cp "$deps" "$sbom_dir/"
runtime_version="$(sed -nE "s#.*\"runtimepack\.Microsoft\.NETCore\.App\.Runtime\.$rid/([^\"]+)\": \{.*#\1#p" "$deps" | head -n 1)"
runtime_pack="microsoft.netcore.app.runtime.$rid"
cp "$packages_dir/$runtime_pack/$runtime_version/$runtime_pack.$runtime_version.nupkg.sha512" "$sbom_dir/"

# Only the executable and the manual ship. The publish directory can also contain native debug
# symbols of dependencies (libSkiaSharp.pdb alone is about 80 MB), which no user needs.
case "$rid" in
  win-*) executable="EdsDcfStudio.exe" ;;
  *)     executable="EdsDcfStudio" ;;
esac
cp "$root/LICENSE" "$root/THIRD-PARTY-NOTICES.md" "$stage_dir/"
# The license texts of the packages, collected by the publish (AddPackageLicenses in the project file).
for licensed in SkiaSharp HarfBuzzSharp Microsoft.NETCore.App.Runtime Inter "JetBrains Mono"; do
  compgen -G "$publish_dir/Licenses/$licensed*/*" > /dev/null || {
    echo "The publish output lacks the license of $licensed." >&2
    exit 1
  }
done
cp -R "$publish_dir/Licenses" "$stage_dir/"

case "$rid" in
  win-*)
    cp "$publish_dir/$executable" "$stage_dir/"
    cp -R "$publish_dir/Manual" "$stage_dir/"
    (cd "$root/artifacts/stage" && zip -q -r "$release_dir/$name.zip" "$name")
    echo "$release_dir/$name.zip"
    ;;
  osx-*)
    # The bundle is plain directories and one property list, so it is assembled here rather than
    # by a macOS tool. The executable keeps the ad-hoc signature the .NET SDK gave it; the release
    # workflow signs the bundle afterwards, on macOS (eng/macos/sign.sh).
    contents="$stage_dir/EdsDcf Studio.app/Contents"
    mkdir -p "$contents/MacOS" "$contents/Resources"
    cp "$publish_dir/$executable" "$publish_dir"/*.dylib "$contents/MacOS/"
    chmod +x "$contents/MacOS/$executable"
    cp "$root/src/EdsDcfStudio.App/Assets/EdsDcfStudio.icns" "$contents/Resources/"
    # Beside the executable a signature would count the PDFs as code; the application looks here too.
    cp -R "$publish_dir/Manual" "$contents/Resources/"
    # The license travels with the bundle when it is moved out of the unpacked folder.
    cp "$root/LICENSE" "$root/THIRD-PARTY-NOTICES.md" "$contents/Resources/"
    cp -R "$publish_dir/Licenses" "$contents/Resources/"

    # Bundle versions are up to three dot-separated numbers; a pre-release label is dropped.
    bundle_version="$(printf '%s' "$version" | sed -E 's/^([0-9]+(\.[0-9]+){0,2}).*$/\1/')"
    cat > "$contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>EdsDcf Studio</string>
  <key>CFBundleDisplayName</key>
  <string>EdsDcf Studio</string>
  <key>CFBundleIdentifier</key>
  <string>net.eds-dcf.studio</string>
  <key>CFBundleExecutable</key>
  <string>$executable</string>
  <key>CFBundleIconFile</key>
  <string>EdsDcfStudio.icns</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleShortVersionString</key>
  <string>$bundle_version</string>
  <key>CFBundleVersion</key>
  <string>$bundle_version</string>
  <key>LSApplicationCategoryType</key>
  <string>public.app-category.developer-tools</string>
  <key>NSHighResolutionCapable</key>
  <true/>
  <key>NSPrincipalClass</key>
  <string>NSApplication</string>
  <key>CFBundleDocumentTypes</key>
  <array>
    <dict>
      <key>CFBundleTypeName</key>
      <string>Electronic data sheet (EDS)</string>
      <key>CFBundleTypeRole</key>
      <string>Viewer</string>
      <key>LSHandlerRank</key>
      <string>Alternate</string>
      <key>LSItemContentTypes</key>
      <array>
        <string>net.eds-dcf.studio.eds</string>
      </array>
    </dict>
    <dict>
      <key>CFBundleTypeName</key>
      <string>Device configuration file (DCF)</string>
      <key>CFBundleTypeRole</key>
      <string>Viewer</string>
      <key>LSHandlerRank</key>
      <string>Alternate</string>
      <key>LSItemContentTypes</key>
      <array>
        <string>net.eds-dcf.studio.dcf</string>
      </array>
    </dict>
    <dict>
      <key>CFBundleTypeName</key>
      <string>XML device description (XDD)</string>
      <key>CFBundleTypeRole</key>
      <string>Viewer</string>
      <key>LSHandlerRank</key>
      <string>Alternate</string>
      <key>LSItemContentTypes</key>
      <array>
        <string>net.eds-dcf.studio.xdd</string>
      </array>
    </dict>
    <dict>
      <key>CFBundleTypeName</key>
      <string>XML device configuration (XDC)</string>
      <key>CFBundleTypeRole</key>
      <string>Viewer</string>
      <key>LSHandlerRank</key>
      <string>Alternate</string>
      <key>LSItemContentTypes</key>
      <array>
        <string>net.eds-dcf.studio.xdc</string>
      </array>
    </dict>
  </array>
  <key>UTImportedTypeDeclarations</key>
  <array>
    <dict>
      <key>UTTypeIdentifier</key>
      <string>net.eds-dcf.studio.eds</string>
      <key>UTTypeDescription</key>
      <string>Electronic data sheet (EDS)</string>
      <key>UTTypeConformsTo</key>
      <array>
        <string>public.data</string>
        <string>public.plain-text</string>
      </array>
      <key>UTTypeTagSpecification</key>
      <dict>
        <key>public.filename-extension</key>
        <array>
          <string>eds</string>
        </array>
      </dict>
    </dict>
    <dict>
      <key>UTTypeIdentifier</key>
      <string>net.eds-dcf.studio.dcf</string>
      <key>UTTypeDescription</key>
      <string>Device configuration file (DCF)</string>
      <key>UTTypeConformsTo</key>
      <array>
        <string>public.data</string>
        <string>public.plain-text</string>
      </array>
      <key>UTTypeTagSpecification</key>
      <dict>
        <key>public.filename-extension</key>
        <array>
          <string>dcf</string>
        </array>
      </dict>
    </dict>
    <dict>
      <key>UTTypeIdentifier</key>
      <string>net.eds-dcf.studio.xdd</string>
      <key>UTTypeDescription</key>
      <string>XML device description (XDD)</string>
      <key>UTTypeConformsTo</key>
      <array>
        <string>public.data</string>
        <string>public.xml</string>
      </array>
      <key>UTTypeTagSpecification</key>
      <dict>
        <key>public.filename-extension</key>
        <array>
          <string>xdd</string>
        </array>
      </dict>
    </dict>
    <dict>
      <key>UTTypeIdentifier</key>
      <string>net.eds-dcf.studio.xdc</string>
      <key>UTTypeDescription</key>
      <string>XML device configuration (XDC)</string>
      <key>UTTypeConformsTo</key>
      <array>
        <string>public.data</string>
        <string>public.xml</string>
      </array>
      <key>UTTypeTagSpecification</key>
      <dict>
        <key>public.filename-extension</key>
        <array>
          <string>xdc</string>
        </array>
      </dict>
    </dict>
  </array>
  <key>NSHumanReadableCopyright</key>
  <string>Copyright (c) 2026 Dietmar Borgards. MIT License.</string>
</dict>
</plist>
PLIST

    tar -C "$root/artifacts/stage" -czf "$release_dir/$name.tar.gz" "$name"
    echo "$release_dir/$name.tar.gz"
    ;;
  *)
    cp "$publish_dir/$executable" "$stage_dir/"
    cp -R "$publish_dir/Manual" "$stage_dir/"
    chmod +x "$stage_dir/$executable"
    # Desktop entry and MIME types, for the user to register (see docs/release-process.md).
    cp "$root/eng/linux/eds-dcf-studio.desktop" "$root/eng/linux/eds-dcf-studio-mime.xml" "$stage_dir/"
    tar -C "$root/artifacts/stage" -czf "$release_dir/$name.tar.gz" "$name"
    echo "$release_dir/$name.tar.gz"
    ;;
esac
