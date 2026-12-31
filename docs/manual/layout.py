"""Building blocks of the manual: texts in two languages, screenshots with numbered marks, pages."""
import base64
import io
import pathlib
import re
import xml.etree.ElementTree as ElementTree

HERE = pathlib.Path(__file__).resolve().parent
REPO = HERE.parents[1]
FONTS = REPO / "src/EdsDcfStudio.App/Assets/Fonts"
ICON = (REPO / "src/EdsDcfStudio.App/Assets/app-icon.svg").read_text(encoding="utf-8")
ICON = ICON[ICON.index("<svg"):]

LANGUAGES = {"de": 0, "en": 1}
KEYS = {"Ctrl": "Strg", "Shift": "Umschalt", "Del": "Entf", "Enter": "Eingabe"}


def _strings(name):
    root = ElementTree.parse(REPO / "src/EdsDcfStudio.Presentation/Localization" / name).getroot()
    return {d.get("name"): d.findtext("value") for d in root.findall("data")}


class Book:
    """Collects the pages of one language. Chapter pages are known after the first run, so build twice."""

    def __init__(self, lang, shots, version, pages=None):
        self.lang, self.shots, self.version = lang, pathlib.Path(shots) / lang, version
        self.strings = _strings("Strings.de.resx" if lang == "de" else "Strings.resx")
        self.known, self.starts, self.html, self.number = pages or {}, {}, [], 1
        self.part = self.heading = ""

    # --- Texts -------------------------------------------------------------------------------

    def t(self, *texts):
        return texts[LANGUAGES[self.lang]]

    def ui(self, key, *values):
        """A text of the user interface in quotation marks, read from the application's own resources."""
        text = self.strings[key].format(*values) if values else self.strings[key]
        return f"„{text}“" if self.lang == "de" else f"“{text}”"

    def k(self, *names):
        return " ".join(f"<kbd>{KEYS.get(n, n) if self.lang == 'de' else n}</kbd>" for n in names)

    def ref(self, chapter):
        word = self.t("Kapitel", "chapter") if chapter.isdigit() else self.t("Anhang", "appendix")
        return f'<a href="#ch{chapter}">{word} {chapter}</a>'

    # --- Pictures ----------------------------------------------------------------------------

    def _bounds(self, scene):
        found = {}
        for line in (self.shots / f"{scene}.txt").read_text(encoding="utf-8").splitlines():
            name, *numbers = line.split("\t")
            if len(numbers) == 4:
                found.setdefault(name, []).append([float(n) for n in numbers])
        return found

    def _dots(self, scene, box, marks):
        x0, y0, w, h = box
        dots = []
        for number, *place in marks:
            if isinstance(place[0], str):
                x, y, cw, ch = self._bounds(scene)[place[0]][place[3] if len(place) > 3 else 0]
                place = (x + cw * place[1], y + ch * place[2])
            left, top = (place[0] - x0) / w * 100, (place[1] - y0) / h * 100
            dots.append(f'<b class="mark" style="left:{left:.2f}%;top:{top:.2f}%">{number}</b>')
        return "".join(dots)

    def shot(self, scene, alt, box=None, marks=(), cls=""):
        """A screenshot or a part of it: box is x, y, width, height in window units (1240 x 800).

        A mark is (number, x, y), or (number, control, fx, fy[, n]): a place inside the n-th control
        of that name, so that it stays right when texts of another language move the control.
        """
        from PIL import Image  # Not at the top: the website reads the texts without Pillow.

        image = Image.open(self.shots / f"{scene}.png").convert("RGB")
        scale = 2
        x0, y0, w, h = box or (0, 0, image.width / scale, image.height / scale)
        image = image.crop([round(v * scale) for v in (x0, y0, x0 + w, y0 + h)])
        data = io.BytesIO()
        image.save(data, "PNG")
        source = "data:image/png;base64," + base64.b64encode(data.getvalue()).decode()
        return f'<div class="shot {cls}"><img src="{source}" alt="{alt}">{self._dots(scene, (x0, y0, w, h), marks)}</div>'

    # --- Parts of a page ---------------------------------------------------------------------

    @staticmethod
    def cap(text):
        return f'<p class="cap">{text}</p>'

    @staticmethod
    def steps(*items):
        return '<ol class="steps">' + "".join(f"<li>{i}</li>" for i in items) + "</ol>"

    @staticmethod
    def legend(*items, cls=""):
        cls = cls or ("three" if len(items) == 3 else "")
        return f'<dl class="key {cls}">' + "".join(
            f'<div><dt><b class="mark">{n}</b></dt><dd><strong>{t}</strong> {d}</dd></div>' for n, (t, d) in enumerate(items, 1)
        ) + "</dl>"

    @staticmethod
    def bullets(*items):
        return '<ul class="dots">' + "".join(f"<li>{i}</li>" for i in items) + "</ul>"

    @staticmethod
    def note(text):
        return f'<div class="note">{text}</div>'

    @staticmethod
    def two(left, right, columns="1fr 1fr", style=""):
        return f'<div class="two" style="grid-template-columns:{columns};{style}"><div>{left}</div><div>{right}</div></div>'

    @staticmethod
    def table(head, *rows, widths=(), cls=""):
        columns = "".join(f'<col style="width:{w}">' for w in widths)
        top = "<thead><tr>" + "".join(f"<th>{h}</th>" for h in head) + "</tr></thead>" if head else ""
        body = "".join("<tr>" + "".join(f"<td>{c}</td>" for c in row) + "</tr>" for row in rows)
        return f'<table class="{cls}"><colgroup>{columns}</colgroup>{top}<tbody>{body}</tbody></table>'

    @staticmethod
    def code(text):
        text = text.replace("&", "&amp;").replace("<", "&lt;")
        return f"<pre>{text}</pre>"

    # --- Pages -------------------------------------------------------------------------------

    def chapter(self, number, title, lead, *body, colour, part):
        self.part, self.colour, self.heading = part, colour, title
        self.starts[number] = self.number + 1
        self.page(f'<h1 id="ch{number}"><i>{number}</i>{title}</h1><p class="lead">{lead}</p>', *body)

    def page(self, *body):
        self.number += 1
        foot = f"EdsDcf Studio {self.version} · " + self.t("Handbuch", "User manual")
        self.html.append(
            f'<section class="page {self.colour}"><div class="run"><span>{self.part}</span><span>{self.heading}</span></div>'
            f'{"".join(body)}<footer><span>{foot}</span><span>{self.number}</span></footer></section>')

    def raw(self, html):
        self.html.append(html)

    def document(self):
        css = (HERE / "manual.css").read_text(encoding="utf-8")
        for name in re.findall(r"url\(font:([^)]+)\)", css):
            font = base64.b64encode((FONTS / name).read_bytes()).decode()
            css = css.replace(f"url(font:{name})", f"url(data:font/ttf;base64,{font})")
        title = "EdsDcf Studio – " + self.t("Handbuch", "User manual")
        return (f'<!doctype html><html lang="{self.lang}"><meta charset="utf-8"><title>{title}</title>'
                f"<style>{css}</style>{''.join(self.html)}</html>")
