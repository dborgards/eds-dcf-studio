#!/usr/bin/env python3
"""Regenerates the application icon files from their SVG sources.

    python3 eng/generate-app-icon.py

Reads  src/EdsDcfStudio.App/Assets/app-icon.svg      the icon, on a 64-unit grid
       src/EdsDcfStudio.App/Assets/app-icon-16.svg   the same, redrawn for 16 x 16 pixels
Writes src/EdsDcfStudio.App/Assets/EdsDcfStudio.ico  Windows executable, and the window icon
       src/EdsDcfStudio.App/Assets/EdsDcfStudio.icns for a macOS application bundle
       eng/msix/Assets/*.png                         tile and logo files of the Microsoft Store package

Needs rsvg-convert (librsvg) on the PATH and Pillow (pip install pillow). Run it after changing
either SVG and commit the results; the build does not run it.
"""
import io
import re
import struct
import subprocess
import tempfile
from pathlib import Path

from PIL import Image

ASSETS = Path(__file__).resolve().parent.parent / "src" / "EdsDcfStudio.App" / "Assets"
MSIX_ASSETS = Path(__file__).resolve().parent / "msix" / "Assets"
ICON = ASSETS / "app-icon.svg"
ICON_16 = ASSETS / "app-icon-16.svg"

# Windows picks the entry closest to what it needs. Small entries are stored as bitmaps, which
# every reader understands; large ones as PNG, which keeps the file small.
ICO_BITMAP_SIZES = (16, 24, 32, 48)
ICO_PNG_SIZES = (64, 128, 256)

# macOS draws icons on a 1024 canvas with the tile inset, so that it matches its neighbours.
MAC_CANVAS, MAC_TILE = 1024, 824


# The Microsoft Store package (eng/msix/AppxManifest.xml). Each logo exists once without a
# qualifier (the file the manifest names, and the fallback) and once per scale; the application
# icon also exists in the exact pixel sizes the taskbar and the title bar ask for, without the plate
# Windows would otherwise put behind it (altform-unplated). Qualified names only resolve through
# resources.pri, which eng/package-msix.ps1 builds with makepri.
MSIX_SCALES = (100, 125, 150, 200, 400)
MSIX_LOGOS = {              # name -> size at 100 %
    "StoreLogo": 50,
    "Square150x150Logo": 150,
    "Square44x44Logo": 44,
}
MSIX_UNPLATED_SIZES = (16, 24, 32, 48, 256)
# Tiles and the Store logo keep a margin around the artwork; the unplated icons fill their square.
MSIX_ARTWORK_FRACTION = {"StoreLogo": 1.0, "Square150x150Logo": 0.8, "Square44x44Logo": 0.9}


def render(svg: Path, size: int) -> Image.Image:
    png = subprocess.run(
        ["rsvg-convert", "--width", str(size), "--height", str(size), str(svg)],
        check=True, capture_output=True).stdout
    return Image.open(io.BytesIO(png)).convert("RGBA")


def artwork(size: int) -> Image.Image:
    return render(ICON_16 if size <= 16 else ICON, size)


def png_bytes(image: Image.Image) -> bytes:
    buffer = io.BytesIO()
    image.save(buffer, format="PNG")
    return buffer.getvalue()


def bitmap_bytes(image: Image.Image) -> bytes:
    """A 32-bit device-independent bitmap as an .ico entry: colour rows, then the 1-bit mask."""
    size = image.width
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    colour = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")
    mask_row = bytes(((size + 31) // 32) * 4)  # all zero: the alpha channel decides
    return header + colour + mask_row * size


def write_ico(path: Path) -> None:
    entries = [(size, bitmap_bytes(artwork(size))) for size in ICO_BITMAP_SIZES]
    entries += [(size, png_bytes(artwork(size))) for size in ICO_PNG_SIZES]
    offset = 6 + 16 * len(entries)
    directory = struct.pack("<HHH", 0, 1, len(entries))
    for size, data in entries:
        directory += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    path.write_bytes(directory + b"".join(data for _, data in entries))


def write_icns(path: Path) -> None:
    body = re.search(r"<svg[^>]*>(.*)</svg>", ICON.read_text(encoding="utf-8"), re.S).group(1)
    inset = (MAC_CANVAS - MAC_TILE) / 2
    padded = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {MAC_CANVAS} {MAC_CANVAS}">'
              f'<g transform="translate({inset} {inset}) scale({MAC_TILE / 64})">{body}</g></svg>')
    with tempfile.TemporaryDirectory() as scratch:
        source = Path(scratch) / "mac.svg"
        source.write_text(padded, encoding="utf-8")
        sizes = (1024, 512, 256, 128, 64, 32, 16)
        images = [render(source, size) for size in sizes]
    images[0].save(path, format="ICNS", append_images=images[1:])


def padded(size: int, fraction: float) -> Image.Image:
    """The artwork centred on a transparent square, taking up `fraction` of its side."""
    inner = max(1, round(size * fraction))
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    offset = (size - inner) // 2
    canvas.paste(artwork(inner), (offset, offset))
    return canvas


def write_msix_assets(folder: Path) -> list[str]:
    folder.mkdir(parents=True, exist_ok=True)
    for old in folder.glob("*.png"):
        old.unlink()
    written = []

    def save(name: str, image: Image.Image) -> None:
        (folder / name).write_bytes(png_bytes(image))
        written.append(name)

    for logo, base in MSIX_LOGOS.items():
        fraction = MSIX_ARTWORK_FRACTION[logo]
        save(f"{logo}.png", padded(base, fraction))
        for scale in MSIX_SCALES:
            save(f"{logo}.scale-{scale}.png", padded((base * scale + 50) // 100, fraction))
    for size in MSIX_UNPLATED_SIZES:
        save(f"Square44x44Logo.targetsize-{size}_altform-unplated.png", padded(size, 1.0))
    return written


if __name__ == "__main__":
    write_ico(ASSETS / "EdsDcfStudio.ico")
    write_icns(ASSETS / "EdsDcfStudio.icns")
    print("Wrote EdsDcfStudio.ico and EdsDcfStudio.icns to", ASSETS)
    print(f"Wrote {len(write_msix_assets(MSIX_ASSETS))} Store package images to", MSIX_ASSETS)
