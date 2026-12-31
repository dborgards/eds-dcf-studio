"""The manual as web pages, one per chapter: the documentation on the website.

eng/prepare-pages.py uses this module. It needs only the standard library: the pictures are in
`pictures`, where build.py puts them together with the manuals.
"""
import json
import re
from html import unescape

import content
from layout import HERE, Book

PICTURES = HERE / "pictures"

# The addresses of the chapters, the same in both languages. Others link to them, so keep an address
# when a chapter gets another title or number.
SLUGS = {
    "1": "introduction", "2": "install", "3": "first-steps",
    "4": "window", "5": "open-files", "6": "find-objects", "7": "object-details", "8": "findings",
    "9": "folders-and-rules", "10": "node-ids-and-can-ids",
    "11": "new-device", "12": "edit-values", "13": "edit-objects", "14": "pdo-mapping", "15": "pdo-simulator",
    "16": "srdo", "17": "profile-objects",
    "18": "create-dcf", "19": "convert", "20": "compare", "21": "compatibility", "22": "migrate",
    "23": "target-systems", "24": "reports",
    "A": "shortcuts", "B": "language-theme-zoom", "C": "help", "D": "glossary",
}

# What the text says about the paper it is printed on.
PAPER = {
    "de": [("wie auf der nächsten Seite beschrieben", "wie weiter unten beschrieben"),
           ("siehe nächste Seite", "siehe unten"),
           ("wie auf der vorigen Seite beschrieben", "wie weiter oben beschrieben"),
           ("steht auf den nächsten Seiten", "steht weiter unten"),
           ("Öffnet dieses PDF", "Öffnet das Handbuch als PDF")],
    "en": [("as described on the next page", "as described below"),
           ("see the next page", "see below"),
           ("as described on the previous page", "as described above"),
           ("The next pages show", "The sections below show"),
           ("Opens this PDF", "Opens the manual as a PDF")],
}
LEFTOVER = re.compile(r"(?:nächsten?|vorigen?) Seiten?\b|(?:next|previous) pages?\b|diese[sm]? PDF|this PDF")


def picture_name(scene, box):
    return "-".join([scene, *(f"{v:g}" for v in box or ())]) + ".webp"


def plain(html):
    """The text of a piece of HTML, for the search and the description of a page."""
    html = re.sub(r'<b class="mark".*?</b>', "", html)
    html = re.sub(r"</?(?:p|h\d|li|td|th|tr|div|dt|dd|pre|br)\b[^>]*>", " ", html)
    return " ".join(unescape(re.sub(r"<[^>]+>", "", html)).split())


def anchor(title, taken):
    text = plain(title).lower()
    for umlaut, letters in (("ä", "ae"), ("ö", "oe"), ("ü", "ue"), ("ß", "ss")):
        text = text.replace(umlaut, letters)
    name = base = re.sub(r"[^a-z0-9]+", "-", text).strip("-")
    number = 2
    while name in taken:
        name, number = f"{base}-{number}", number + 1
    taken.add(name)
    return name


class Chapter:
    def __init__(self, number, title, lead, colour, part):
        self.number, self.title, self.lead, self.colour, self.part = number, title, lead, colour, part
        self.slug, self.html = SLUGS[number], ""
        self.sections = []  # (anchor, title, text); the first one is the text before any heading

    def finish(self, lang):
        html = self.lead + "\0" + self.html
        for paper, web in PAPER[lang]:
            html = html.replace(paper, web)
        if LEFTOVER.search(html):
            raise ValueError(f"Chapter {self.number} ({lang}) speaks of pages: {LEFTOVER.search(html)[0]}")
        # Distances in millimetres belong to the printed page.
        html = re.sub(r""" style=(["'])[^"']*\bmargin[^"']*\1""", "", html)
        html = re.sub(r'href="#ch(\w+)"', lambda match: f'href="{SLUGS[match[1]]}.html"', html)
        self.lead, html = html.split("\0")

        # Anchors must not meet the ids of the page template.
        taken = {"main", "search", "results", "chapters"}
        first, *parts = re.split(r"<h2>(.*?)</h2>", html)
        self.sections = [("", self.title, plain(self.lead + " " + first))]
        self.html = first
        for title, body in zip(parts[::2], parts[1::2]):
            name = anchor(title, taken)
            self.sections.append((name, plain(title), plain(body)))
            self.html += f'<h2 id="{name}"><a href="#{name}">{title}</a></h2>{body}'


class WebBook(Book):
    """Collects chapters instead of printed pages."""

    def __init__(self, lang):
        index = json.loads((PICTURES / "index.json").read_text(encoding="utf-8"))
        super().__init__(lang, PICTURES, index["version"])
        self.pictures, self.chapters, self.used = index[lang], [], set()
        content.write(self)
        for chapter in self.chapters:
            chapter.finish(lang)
        if [chapter.number for chapter in self.chapters] != list(SLUGS):
            raise ValueError("SLUGS in docs/manual/web.py does not name the chapters of the manual in their order")

    def _bounds(self, scene):
        return self.pictures["controls"][scene]

    def shot(self, scene, alt, box=None, marks=(), cls=""):
        name = picture_name(scene, box)
        if name not in self.pictures["sizes"]:
            raise ValueError(f"{self.lang}/{name} is missing in docs/manual/pictures: run docs/manual/build.py")
        w, h = self.pictures["sizes"][name]
        self.used.add(name)
        source = f"../media/{self.lang}/{name}"
        return (f'<a class="shot" href="{source}" style="max-width:{w}px"><img loading="lazy" src="{source}" '
                f'width="{w}" height="{h}" alt="{alt}">{self._dots(scene, box or (0, 0, w, h), marks)}</a>')

    @staticmethod
    def two(left, right, columns="1fr 1fr", style=""):
        # Two columns share the 170 mm between the margins of the paper, 8 of them the gap.
        first, second = columns.split()
        mm = [float(c[:-2]) if c.endswith("mm") else None for c in (first, second)]
        if any(mm):
            mm = [m or 162 - (mm[0] or mm[1]) for m in mm]
            first, second = (f"{m:g}fr" for m in mm)
        return (f'<div class="two" style="--columns:minmax(0,{first}) minmax(0,{second})">'
                f"<div>{left}</div><div>{right}</div></div>")

    @staticmethod
    def table(head, *rows, widths=(), cls=""):
        return f'<div class="scroll">{Book.table(head, *rows, widths=widths, cls=cls)}</div>'

    def raw(self, html):
        pass  # The cover.

    def chapter(self, number, title, lead, *body, colour, part):
        self.chapters.append(Chapter(number, title, lead, colour, part))
        self.page(*body)

    def page(self, *body):
        if self.chapters:  # Before the first chapter there is the table of contents.
            self.chapters[-1].html += "".join(body)
