#!/usr/bin/env python3
"""Regenerates the layout of the macOS disk image's window.

    python3 eng/macos/generate-disk-image-layout.py

Writes eng/macos/disk-image.DS_Store, which eng/macos/sign.sh puts into the disk image as .DS_Store.
Finder reads from it that the window shows two large icons side by side, the application and the
link to the Applications folder. It is made here, once, so that no release needs a Finder session.

Needs ds_store (pip install ds_store==1.3.1). Commit the result; the build does not run this.
"""
from pathlib import Path

from ds_store import DSStore

TARGET = Path(__file__).resolve().parent / "disk-image.DS_Store"
WIDTH, HEIGHT = 540, 360
ICONS = {"EdsDcf Studio.app": (140, 150), "Applications": (400, 150)}

TARGET.unlink(missing_ok=True)
with DSStore.open(str(TARGET), "w+") as store:
    store["."]["vSrn"] = ("long", 1)
    store["."]["vstl"] = ("type", b"icnv")
    store["."]["icvl"] = ("type", b"icnv")
    store["."]["bwsp"] = {
        "WindowBounds": f"{{{{200, 200}}, {{{WIDTH}, {HEIGHT}}}}}",
        "ShowSidebar": False,
        "ShowStatusBar": False,
        "ShowTabView": False,
        "ShowToolbar": False,
        "ShowPathbar": False,
        "ContainerShowSidebar": False,
    }
    # Background type 0 is Finder's own, which follows the light or dark appearance. The colour is not
    # used then, but Finder ignores the whole record, the size of the icons too, if a value is missing.
    store["."]["icvp"] = {
        "viewOptionsVersion": 1,
        "backgroundType": 0,
        "backgroundColorRed": 1.0,
        "backgroundColorGreen": 1.0,
        "backgroundColorBlue": 1.0,
        "arrangeBy": "none",
        "iconSize": 128.0,
        "textSize": 13.0,
        "gridSpacing": 100.0,
        "gridOffsetX": 0.0,
        "gridOffsetY": 0.0,
        "scrollPositionX": 0.0,
        "scrollPositionY": 0.0,
        "labelOnBottom": True,
        "showIconPreview": True,
        "showItemInfo": False,
    }
    for name, position in ICONS.items():
        store[name]["Iloc"] = position
print(TARGET)
