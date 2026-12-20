#!/usr/bin/env python3
"""Regenerates the application icon files from their SVG sources.

    python3 eng/generate-app-icon.py

Reads  src/EdsDcfStudio.App/Assets/app-icon.svg      the icon, on a 64-unit grid
       src/EdsDcfStudio.App/Assets/app-icon-16.svg   the same, redrawn for 16 x 16 pixels
Writes src/EdsDcfStudio.App/Assets/EdsDcfStudio.ico  Windows executable, and the window icon
       src/EdsDcfStudio.App/Assets/EdsDcfStudio.icns for a macOS application bundle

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
ICON = ASSETS / "app-icon.svg"
ICON_16 = ASSETS / "app-icon-16.svg"

# Windows picks the entry closest to what it needs. Small entries are stored as bitmaps, which
# every reader understands; large ones as PNG, which keeps the file small.
ICO_BITMAP_SIZES = (16, 24, 32, 48)
ICO_PNG_SIZES = (64, 128, 256)

# macOS draws icons on a 1024 canvas with the tile inset, so that it matches its neighbours.
MAC_CANVAS, MAC_TILE = 1024, 824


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


if __name__ == "__main__":
    write_ico(ASSETS / "EdsDcfStudio.ico")
    write_icns(ASSETS / "EdsDcfStudio.icns")
    print("Wrote EdsDcfStudio.ico and EdsDcfStudio.icns to", ASSETS)
