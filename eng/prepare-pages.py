"""Stage the static homepage and verify its local links before publishing."""

from html import escape
import json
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


LANGUAGES = {
    "en": "English", "de": "Deutsch", "fr": "Français", "es": "Español",
    "it": "Italiano", "zh-Hans": "简体中文", "ko": "한국어", "ja": "日本語",
}
SOURCE = ROOT / "website"
HOME = "https://studio.eds-dcf.net/"
REPO = "https://github.com/dborgards/eds-dcf-studio"
MAC_STORE = "https://apps.apple.com/app/id6853299184"
MICROSOFT_STORE = "https://apps.microsoft.com/detail/9P1F1LP0388K"


def components(lang, text):
    # Keep URLs, markup and literal commands out of the translation files.
    manual = "Handbuch-de" if lang == "de" else "Manual-en"
    return {
        "dot": "<span>·</span>",
        "canopen": "<em>CANopen</em>",
        "manual": f'<a href="manual/EdsDcf-Studio-{manual}.pdf">{text["manual"]}</a>',
        "github": f'<a href="{REPO}/releases/latest">GitHub Releases</a>',
        "chmod": "<code>chmod +x</code>",
        "store": f'<a href="{MICROSOFT_STORE}">Microsoft Store</a>',
        "macStore": f'<a href="{MAC_STORE}">Mac App Store</a>',
        "id": "<code>9P1F1LP0388K</code>",
        "command": "<code>edsdcf-studio</code>",
        "git": '<a href="https://git-scm.com/downloads">Git</a>',
        "sdk": '<a href="https://dotnet.microsoft.com/download/dotnet/10.0">.NET 10 SDK</a>',
        "sample": f'<a href="{REPO}/blob/main/tests/EdsDcfStudio.Core.Tests/TestData/sample-node.dcf"><code>sample-node.dcf</code></a>',
        "mit": f'<a href="{REPO}/blob/main/LICENSE">{text["license"]}</a>',
        "library": '<a href="https://www.eds-dcf.net/">EdsDcfNet</a>',
        "security": f'<a href="https://docs.github.com/en/pages/getting-started-with-github-pages/what-is-github-pages#data-collection">{text["ipLog"]}</a>',
        "policy": f'<a href="https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement">{text["statement"]}</a>',
        "signpath": '<a href="https://signpath.org/">SignPath Foundation</a>',
        "maintainer": '<a href="https://github.com/dborgards">Dietmar Borgards</a>',
    }


def translations(lang):
    path = SOURCE / "locales" / f"{lang}.json"
    return json.loads(path.read_text(encoding="utf-8"))


def check_version():
    # One version is described in several places; after a release none may be left behind.
    version = re.search(r"version (\d+\.\d+\.\d+) is released", (ROOT / "README.md").read_text(encoding="utf-8"))[1]
    places = {f"website/locales/{lang}.json": "release" for lang in LANGUAGES}
    for name, key in places.items():
        if version not in json.loads((ROOT / name).read_text(encoding="utf-8"))[key]:
            raise ValueError(f"{name}: \"{key}\" does not name version {version}, which README.md calls released")
    for name in ("docs/COMPARISON.md", "docs/ROADMAP.md", "docs/architecture/arc42.md"):
        if version not in (ROOT / name).read_text(encoding="utf-8"):
            raise ValueError(f"{name} does not name version {version}, which README.md calls released")


def render_pages(site):
    template = (SOURCE / "index.html").read_text(encoding="utf-8")
    reference = translations("en")
    alternates = [f'<link rel="alternate" hreflang="{tag}" href="{HOME}{tag}.html">'
                  for tag in LANGUAGES]
    alternates.append(f'<link rel="alternate" hreflang="x-default" href="{HOME}">')
    for lang in LANGUAGES:
        messages = translations(lang)
        if messages.keys() != reference.keys():
            raise ValueError(f"{lang}: different keys {messages.keys() ^ reference.keys()}")
        text = {key: escape(value) for key, value in messages.items()}
        parts = components(lang, text)
        for key, value in text.items():
            tokens = sorted(re.findall(r"{\w+}", value))
            if not value.strip() or tokens != sorted(re.findall(r"{\w+}", reference[key])):
                raise ValueError(f"{lang}: empty text or different placeholders in {key}")
            text[key] = value.format_map(parts)

        links = []
        for tag, name in LANGUAGES.items():
            current = ' aria-current="page"' if tag == lang else ""
            links.append(f'<a lang="{tag}" hreflang="{tag}" href="{tag}.html"{current}>{name}</a>')
        text.update(lang=lang, file=f"{lang}.html", code=lang.split("-")[0].upper(),
                    alternates="\n    ".join(alternates), languages="\n                        ".join(links),
                    detect="", macStoreUrl=MAC_STORE, storeUrl=MICROSOFT_STORE,
                    imprintLang="de" if lang == "de" else "en",
                    imprintFile="impressum.html" if lang == "de" else "imprint.html")
        # Only the neutral entry point negotiates. Shared language links always win.
        for filename in ([f"{lang}.html", "index.html"] if lang == "en" else [f"{lang}.html"]):
            if filename == "index.html":
                text["detect"] = '<script src="language.js"></script>'
            html = re.sub(r"{{(\w+)}}", lambda match: text[match[1]], template)
            (site / filename).write_text(html, encoding="utf-8")


def prepare(site):
    check_version()
    # Publish only the website and the shared assets it uses.
    for name in ("language.js", "studio.css", "studio.js", "theme.js", "sections.svg",
                 "imprint.html", "impressum.html", "borgards-biz-light.png", "borgards-biz-dark.png",
                 "fonts/inter-latin.woff2", "fonts/OFL.txt", "octicons-LICENSE.txt"):
        (site / name).parent.mkdir(exist_ok=True)
        shutil.copyfile(ROOT / "website" / name, site / name)
    shutil.copytree(SOURCE / "badges", site / "badges")
    media = site / "media"
    media.mkdir()
    shutil.copyfile(ROOT / "src/EdsDcfStudio.App/Assets/app-icon.svg", media / "app-icon.svg")
    for image in ("overview-light.png", "edit-light.png", "finding-dark.png", "pdo-light.png",
                  "compare-light.png", "new-device-light.png", "simulator-light.png",
                  "compatibility-light.png", "migration-light.png", "srdo-light.png",
                  "counterexample-light.png"):
        shutil.copyfile(ROOT / "docs/design/screenshots" / image, media / image)

    (site / "manual").mkdir()
    for pdf in ("EdsDcf-Studio-Handbuch-de.pdf", "EdsDcf-Studio-Manual-en.pdf"):
        shutil.copyfile(ROOT / "docs/manual" / pdf, site / "manual" / pdf)

    render_pages(site)
    for path in site.glob("*.html"):
        check_links(site, path)


def parse(path):
    page = Page()
    page.feed(path.read_text(encoding="utf-8"))
    return page


def check_links(site, path):
    page = parse(path)
    css = (site / "studio.css").read_text(encoding="utf-8")
    page.references.update(re.findall(r'url\("([^"]+)"\)', css))
    for ref in page.references:
        url = urlsplit(ref)
        if url.scheme in ("https", "mailto", "tel"):
            continue
        if ref.startswith("#") and url.fragment in page.ids:
            continue
        if not url.scheme and not url.netloc and (site / url.path).is_file():
            if not url.fragment or url.fragment in parse(site / url.path).ids:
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
