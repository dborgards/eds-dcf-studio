"""Builds the user manuals: python3 build.py SCREENSHOTS [--version 1.1]

SCREENSHOTS holds a folder per language with the pictures the test ManualScreenshots writes.
See README.md in this folder.
"""
import argparse
import pathlib
import subprocess
import tempfile
import zlib

from PIL import Image
from pypdf import PdfWriter
from pypdf.generic import ArrayObject, ByteStringObject, NameObject, NumberObject, StreamObject

import content
from layout import HERE, Book

TARGETS = {"de": "EdsDcf-Studio-Handbuch-de.pdf", "en": "EdsDcf-Studio-Manual-en.pdf"}


def shrink(path):
    """Stores the screenshots with a palette of 256 colours: half the size, and nothing to see of it."""
    writer = PdfWriter(clone_from=path)
    for item in writer._objects:
        item = item.get_object() if item is not None else None
        if not isinstance(item, StreamObject) or item.get("/Subtype") != "/Image" or item["/Width"] < 300:
            continue
        size = item["/Width"], item["/Height"]
        pixels = item.get_data()
        if len(pixels) != size[0] * size[1] * 3:  # a mask, not a picture in RGB
            continue
        image = Image.frombytes("RGB", size, pixels).quantize(256, dither=Image.Dither.NONE)
        palette = bytes(image.getpalette()).ljust(768, b"\0")
        item[NameObject("/ColorSpace")] = ArrayObject(
            [NameObject("/Indexed"), NameObject("/DeviceRGB"), NumberObject(255), ByteStringObject(palette)])
        item[NameObject("/Filter")] = NameObject("/FlateDecode")
        item.pop("/DecodeParms", None)
        item._data = zlib.compress(image.tobytes(), 9)
        item[NameObject("/Length")] = NumberObject(len(item._data))
    writer.write(path)


def main():
    options = argparse.ArgumentParser()
    options.add_argument("screenshots", type=pathlib.Path)
    options.add_argument("--version", default="1.1")
    options = options.parse_args()

    subprocess.run(["node", HERE / "reports.cjs", options.screenshots], check=True)
    for lang, name in TARGETS.items():
        pages = None
        for _ in range(2):  # The contents need the page numbers of the first run.
            book = Book(lang, options.screenshots, options.version, pages)
            content.write(book)
            pages = book.starts
        with tempfile.NamedTemporaryFile("w", suffix=".html", encoding="utf-8") as html:
            html.write(book.document())
            html.flush()
            subprocess.run(["node", HERE / "print.cjs", html.name, HERE / name], check=True)
        shrink(HERE / name)
        print(f"{name}: {book.number} pages, {(HERE / name).stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
