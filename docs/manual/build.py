"""Builds the user manuals: python3 build.py SCREENSHOTS [--version 1.1] [--pictures-only]

SCREENSHOTS holds a folder per language with the pictures the test ManualScreenshots writes.
See README.md in this folder.
"""
import argparse
import json
import pathlib
import re
import shutil
import subprocess
import tempfile
import zlib

from PIL import Image
from pypdf import PdfWriter
from pypdf.generic import ArrayObject, ByteStringObject, NameObject, NumberObject, StreamObject

import content
from layout import HERE, Book
from web import PICTURES, picture_name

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


class Pictures(Book):
    """Writes the pictures of the documentation website, and where the controls with a mark are."""

    def __init__(self, *args):
        super().__init__(*args)
        self.sizes, self.controls = {}, {}

    def shot(self, scene, alt, box=None, marks=(), cls=""):
        name = picture_name(scene, box)
        for control in {place[0] for _, *place in marks if isinstance(place[0], str)}:
            self.controls.setdefault(scene, {})[control] = [
                [round(v) for v in place] for place in self._bounds(scene)[control]]
        if name not in self.sizes:
            image = Image.open(self.shots / f"{scene}.png").convert("RGB")
            if box:
                x, y, w, h = box
                image = image.crop([2 * v for v in (x, y, x + w, y + h)])
            self.sizes[name] = [image.width // 2, image.height // 2]
            image = image.quantize(256, dither=Image.Dither.NONE).convert("RGB")
            image.save(PICTURES / self.lang / name, lossless=True, method=6)
        return ""


def write_pictures(shots, version):
    index = {"version": version}
    for lang in TARGETS:
        folder = PICTURES / lang
        shutil.rmtree(folder, ignore_errors=True)
        folder.mkdir(parents=True)
        book = Pictures(lang, shots, version)
        content.write(book)
        index[lang] = {"sizes": book.sizes, "controls": book.controls}
        size = sum(file.stat().st_size for file in folder.iterdir())
        print(f"{folder.relative_to(HERE)}: {len(book.sizes)} pictures, {size / 1e6:.1f} MB")
    text = json.dumps(index, indent=1, sort_keys=True)
    # One line per picture and control, so that a change is readable.
    text = re.sub(r"\[[\s\d.,\[\]-]+\]", lambda numbers: re.sub(r"\s+", " ", numbers[0]), text)
    (PICTURES / "index.json").write_text(text + "\n", encoding="utf-8")


def main():
    options = argparse.ArgumentParser()
    options.add_argument("screenshots", type=pathlib.Path)
    options.add_argument("--version", default="1.1")
    options.add_argument("--pictures-only", action="store_true", help="write the pictures of the website, not the PDFs")
    options = options.parse_args()

    subprocess.run(["node", HERE / "reports.cjs", options.screenshots], check=True)
    write_pictures(options.screenshots, options.version)
    if options.pictures_only:
        return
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
