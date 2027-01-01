"""Stage the static homepage and verify its local links before publishing."""

from functools import cache
from html import escape
import json
from html.parser import HTMLParser
from pathlib import Path
import re
import shutil
import sys
import tempfile
from urllib.parse import urlsplit


ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "docs/manual"))
from content import titles
from web import PICTURES, SLUGS, WebBook, plain

OUT = ROOT / "artifacts/pages"


class Page(HTMLParser):
    def __init__(self):
        super().__init__()
        self.ids = set()
        self.references = set()
        self.canonical = None

    def handle_starttag(self, tag, attrs):
        if tag == "link" and ("rel", "canonical") in attrs:
            self.canonical = dict(attrs)["href"]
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
# The answers to common questions about file tools, in the two languages of the imprint.
TOOLS = {"en": "canopen-file-tools.html", "de": "canopen-dateiwerkzeuge.html"}
HOME = "https://studio.eds-dcf.net/"
REPO = "https://github.com/dborgards/eds-dcf-studio"


def components(lang, text):
    # Keep URLs, markup and literal commands out of the translation files.
    manual = "Handbuch-de" if lang == "de" else "Manual-en"
    return {
        "dot": "<span>·</span>",
        "canopen": "<em>CANopen</em>",
        "manual": f'<a href="manual/EdsDcf-Studio-{manual}.pdf">{text["manual"]}</a>',
        "github": f'<a href="{REPO}/releases/latest">GitHub Releases</a>',
        "chmod": "<code>chmod +x</code>",
        "store": '<a href="https://apps.microsoft.com/detail/9P1F1LP0388K">Microsoft Store</a>',
        "id": "<code>9P1F1LP0388K</code>",
        "command": "<code>edsdcf-studio</code>",
        "chocolatey": '<a href="https://community.chocolatey.org/packages/edsdcf-studio">Chocolatey</a>',
        "chocoInstall": "<code>choco install edsdcf-studio</code>",
        "chocoUpgrade": "<code>choco upgrade edsdcf-studio</code>",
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
    for name in TOOLS.values():
        if f"ersion {version}" not in (SOURCE / name).read_text(encoding="utf-8"):
            raise ValueError(f"website/{name} does not name version {version}, which README.md calls released")
    return version


def application(lang, messages, version):
    """What the application is, for search engines (schema.org), only with facts the page states too."""
    data = {
        "@context": "https://schema.org", "@type": "SoftwareApplication",
        "name": "EdsDcf Studio", "description": messages["description"], "inLanguage": lang,
        "url": f"{HOME}{lang}.html", "image": f"{HOME}media/overview-light.png",
        "applicationCategory": "DeveloperApplication", "operatingSystem": "Windows, macOS, Linux",
        "softwareVersion": version, "downloadUrl": f"{REPO}/releases/latest",
        "license": f"{REPO}/blob/main/LICENSE",
        "offers": {"@type": "Offer", "price": "0", "priceCurrency": "EUR"},
        "author": {"@type": "Person", "name": "Dietmar Borgards", "url": "https://github.com/dborgards"},
        "sameAs": [REPO, "https://apps.microsoft.com/detail/9P1F1LP0388K"],
    }
    # The text must not be able to close the script element.
    return json.dumps(data, ensure_ascii=False).replace("<", "\\u003c")


def render_pages(site, version):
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
        text |= {"application": application(lang, messages, version), "toolsFile": TOOLS["de" if lang == "de" else "en"]}
        text.update(lang=lang, file=f"{lang}.html", code=lang.split("-")[0].upper(),
                    alternates="\n    ".join(alternates), languages="\n                        ".join(links),
                    docs="de" if lang == "de" else "en",
                    detect="", imprintLang="de" if lang == "de" else "en",
                    imprintFile="impressum.html" if lang == "de" else "imprint.html")
        # Only the neutral entry point negotiates. Shared language links always win.
        for filename in ([f"{lang}.html", "index.html"] if lang == "en" else [f"{lang}.html"]):
            if filename == "index.html":
                text["detect"] = '<script src="language.js"></script>'
            (site / filename).write_text(fill(template, text), encoding="utf-8")


def fill(template, text):
    return re.sub(r"{{(\w+)}}", lambda match: text[match[1]], template)


def summary(text, limit=155):
    """The first sentences of a text, or its first words, for the results of a search engine."""
    if len(text) <= limit:
        return text
    end = text.rfind(". ", 0, limit)
    return text[:end + 1] if end > 60 else text[:text.rfind(" ", 0, limit)] + " …"


def docs_contents(book, parts, current=None):
    """The chapters of all parts. The current one also lists its sections."""
    html = ""
    for colour, part, _, chapters in parts:
        items = ""
        for number, title in chapters:
            here = current is not None and number == current.number
            sections = "".join(f'<li><a href="#{name}">{escape(text)}</a></li>' for name, text, _ in current.sections if name) if here else ""
            items += (f'<li><a href="{SLUGS[number]}.html"{" aria-current=page" if here else ""}><b>{number}</b><span>{title}</span></a>'
                      f'{f"<ol>{sections}</ol>" if sections else ""}</li>')
        html += f'<section class="{colour}"><h2>{part}</h2><ol>{items}</ol></section>\n'
    return html


def render_docs(site):
    docs = site / "docs"
    docs.mkdir()
    for name in ("index.html", "language.js", "docs.css", "docs.js"):
        shutil.copyfile(SOURCE / "docs" / name, docs / name)
    template = (SOURCE / "docs/page.html").read_text(encoding="utf-8")
    texts = {lang: json.loads((SOURCE / f"docs/locales/{lang}.json").read_text(encoding="utf-8")) for lang in ("en", "de")}
    if texts["en"].keys() != texts["de"].keys():
        raise ValueError(f"docs: different keys {texts['en'].keys() ^ texts['de'].keys()}")

    for lang, other in (("en", "de"), ("de", "en")):
        folder = docs / lang
        folder.mkdir()
        book = WebBook(lang)
        parts = titles(book.t)
        # The names of the site's own controls and links are those of the homepage.
        text = {key: escape(value) for key, value in translations(lang).items()} | {key: escape(value) for key, value in texts[lang].items()}
        pdf = "EdsDcf-Studio-Handbuch-de.pdf" if lang == "de" else "EdsDcf-Studio-Manual-en.pdf"
        text["trademarks"] = text["trademarks"].format_map(components(lang, text))
        text.update(lang=lang, otherLang=other, otherName=LANGUAGES[other], pdf=pdf, pdfName=text["pdf"],
                    imprintFile="impressum.html" if lang == "de" else "imprint.html")

        state = text["state"].format(version=book.version, key="<kbd>F1</kbd>", pdf=f'<a href="../../manual/{pdf}">{text["pdfName"]}</a>')
        home = f'<h1>{text["documentation"]}</h1><p class="lead">{text["lead"]}</p><p>{state}</p><div class="parts">'
        for colour, part, about, chapters in parts:
            items = "".join(f'<li><a href="{SLUGS[number]}.html"><b>{number}</b><span>{title}</span></a></li>' for number, title in chapters)
            home += f'<section class="{colour}"><h2>{part}</h2><p>{about}</p><ol>{items}</ol></section>'
        (folder / "index.html").write_text(fill(template, text | {
            "title": text["documentation"], "address": "", "homeCurrent": ' aria-current="page"', "colour": "n",
            "contents": docs_contents(book, parts), "body": home + "</div>"}), encoding="utf-8")

        index = []
        for position, chapter in enumerate(book.chapters):
            address = f"{chapter.slug}.html"
            steer = ""
            for rel, step in (("prev", -1), ("next", 1)):
                if 0 <= position + step < len(book.chapters):
                    target = book.chapters[position + step]
                    label = text["previous" if rel == "prev" else "next"]
                    steer += f'<a rel="{rel}" href="{target.slug}.html"><small>{label}</small>{target.title}</a>'
            body = (f'<p class="part">{chapter.part}</p><h1><i>{chapter.number}</i>{chapter.title}</h1>'
                    f'<p class="lead">{chapter.lead}</p>{chapter.html}'
                    f'<div class="steer" role="navigation" aria-label="{text["pagination"]}">{steer}</div>')
            (folder / address).write_text(fill(template, text | {
                "title": escape(plain(chapter.title)), "description": escape(summary(plain(chapter.lead))), "address": address,
                "homeCurrent": "", "colour": chapter.colour, "contents": docs_contents(book, parts, chapter), "body": body}), encoding="utf-8")
            word = text["chapter"] if chapter.number.isdigit() else text["appendix"]
            index += [{"url": address + (f"#{name}" if name else ""), "title": title, "text": words,
                       "chapter": f"{word} {chapter.number}" + (f" · {plain(chapter.title)}" if name else "")}
                      for name, title, words in chapter.sections]
        (folder / "search.json").write_text(json.dumps(index, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")

        media = docs / "media" / lang
        media.mkdir(parents=True)
        for name in sorted(book.used):
            shutil.copyfile(PICTURES / lang / name, media / name)


def write_sitemap(site):
    # The neutral entry points name another page as the one to list.
    pages = sorted({parse(path).canonical for path in site.rglob("*.html")})
    for url in pages:
        target = site / url.removeprefix(HOME)
        if not url.startswith(HOME) or not (target / "index.html" if target.is_dir() else target).is_file():
            raise ValueError(f"The canonical address {url} is no page of this website")
    urls = "".join(f"  <url><loc>{escape(url)}</loc></url>\n" for url in pages)
    (site / "sitemap.xml").write_text('<?xml version="1.0" encoding="UTF-8"?>\n'
        f'<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n{urls}</urlset>\n', encoding="utf-8")
    (site / "robots.txt").write_text(f"User-agent: *\nAllow: /\n\nSitemap: {HOME}sitemap.xml\n", encoding="utf-8")


def prepare(site):
    version = check_version()
    # Publish only the website and the shared assets it uses.
    for name in ("language.js", "studio.css", "studio.js", "theme.js", "sections.svg",
                 "imprint.html", "impressum.html", "borgards-biz-light.png", "borgards-biz-dark.png",
                 "fonts/inter-latin.woff2", "fonts/OFL.txt", "octicons-LICENSE.txt"):
        (site / name).parent.mkdir(exist_ok=True)
        shutil.copyfile(ROOT / "website" / name, site / name)
    media = site / "media"
    media.mkdir()
    shutil.copyfile(ROOT / "src/EdsDcfStudio.App/Assets/app-icon.svg", media / "app-icon.svg")
    for image in ("overview-light.png", "edit-light.png", "finding-dark.png", "pdo-light.png",
                  "compare-light.png", "new-device-light.png", "simulator-light.png",
                  "compatibility-light.png", "migration-light.png", "srdo-light.png",
                  "counterexample-light.png"):
        shutil.copyfile(ROOT / "docs/design/screenshots" / image, media / image)

    for name in TOOLS.values():
        shutil.copyfile(SOURCE / name, site / name)

    (site / "manual").mkdir()
    for pdf in ("EdsDcf-Studio-Handbuch-de.pdf", "EdsDcf-Studio-Manual-en.pdf"):
        shutil.copyfile(ROOT / "docs/manual" / pdf, site / "manual" / pdf)

    render_pages(site, version)
    render_docs(site)
    for path in site.rglob("*.html"):
        check_links(site, path)
    write_sitemap(site)


@cache
def parse(path):
    page = Page()
    page.feed(path.read_text(encoding="utf-8"))
    return page


def check_links(site, path):
    page = parse(path)
    references = {(path.parent, ref) for ref in page.references}
    for style in [ref for ref in page.references if ref.endswith(".css")]:
        css = path.parent / style
        references.update((css.parent, ref) for ref in re.findall(r'url\("([^"]+)"\)', css.read_text(encoding="utf-8")))
    for folder, ref in references:
        url = urlsplit(ref)
        if url.scheme in ("https", "mailto", "tel"):
            continue
        if ref.startswith("#") and url.fragment in page.ids:
            continue
        target = (folder / url.path).resolve()
        if target.is_dir():
            target /= "index.html"
        if not url.scheme and not url.netloc and url.path and target.is_relative_to(site) and target.is_file():
            if not url.fragment or url.fragment in parse(target).ids:
                continue
        raise ValueError(f"Invalid website reference in {path.relative_to(site)}: {ref}")


if __name__ == "__main__":
    OUT.parent.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=OUT.parent) as temp:
        staging = Path(temp).resolve()
        prepare(staging)
        if OUT.exists():
            shutil.rmtree(OUT)
        staging.rename(OUT)
    print(f"Website ready in {OUT}")
