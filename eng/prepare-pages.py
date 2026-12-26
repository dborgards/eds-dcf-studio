"""Stage the static homepage and verify its local links before publishing."""

from html.parser import HTMLParser
from pathlib import Path
import re
import shutil
import tempfile
from urllib.parse import urlsplit


ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "artifacts/pages"


class Page(HTMLParser):
    def __init__(self):
        super().__init__()
        self.ids = set()
        self.references = set()

    def handle_starttag(self, tag, attrs):
        for key, value in attrs:
            if key == "id":
                if value in self.ids:
                    raise ValueError(f"Duplicate id: {value}")
                self.ids.add(value)
            if key in ("src", "href") and value:
                self.references.add(value)


def prepare(site):
    # Publish only the website and the shared assets it uses.
    for name in ("index.html", "studio.css", "studio.js", "sections.svg",
                 "fonts/inter-latin.woff2", "fonts/OFL.txt", "octicons-LICENSE.txt"):
        (site / name).parent.mkdir(exist_ok=True)
        shutil.copyfile(ROOT / "website" / name, site / name)
    media = site / "media"
    media.mkdir()
    shutil.copyfile(ROOT / "src/EdsDcfStudio.App/Assets/app-icon.svg", media / "app-icon.svg")
    for image in ("overview-light.png", "edit-light.png", "finding-dark.png", "pdo-light.png",
                  "compare-light.png", "new-device-light.png", "simulator-light.png",
                  "compatibility-light.png", "migration-light.png", "srdo-light.png"):
        shutil.copyfile(ROOT / "docs/design/screenshots" / image, media / image)

    (site / "manual").mkdir()
    for pdf in ("EdsDcf-Studio-Handbuch-de.pdf", "EdsDcf-Studio-Manual-en.pdf"):
        shutil.copyfile(ROOT / "docs/manual" / pdf, site / "manual" / pdf)

    page = Page()
    page.feed((site / "index.html").read_text(encoding="utf-8"))
    css = (site / "studio.css").read_text(encoding="utf-8")
    page.references.update(re.findall(r'url\("([^"]+)"\)', css))
    for ref in page.references:
        url = urlsplit(ref)
        if url.scheme == "https":
            continue
        if ref.startswith("#") and url.fragment in page.ids:
            continue
        if not url.scheme and not url.netloc and (site / ref).is_file():
            continue
        raise ValueError(f"Invalid website reference: {ref}")


if __name__ == "__main__":
    OUT.parent.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=OUT.parent) as temp:
        staging = Path(temp)
        prepare(staging)
        if OUT.exists():
            shutil.rmtree(OUT)
        staging.rename(OUT)
    print(f"Website ready in {OUT}")
