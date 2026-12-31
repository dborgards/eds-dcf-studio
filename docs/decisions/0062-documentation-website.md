# ADR 0062 — The documentation website is made from the manual

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-31 |
| Quality goals | Q1 Usability |
| See also | [ADR 0029](0029-manual-as-pdf-in-every-package.md), [ADR 0050](0050-website-languages.md), [docs/manual](../manual/README.md) |

## Context

The manual is a PDF of almost 70 pages. Nobody can link to one topic in it, search engines hardly find
its content, and it is hard to read on a phone. The homepage should stay short.

## Decision

1. `studio.eds-dcf.net/docs/` has one page per chapter, in the design of the homepage, with the
   chapters beside the text and a search. It is part of the same GitHub Pages site.
2. The pages are generated from `content.py`, the text of the PDFs. `docs/manual/web.py` collects
   chapters instead of printed pages. There is no second text to maintain.
3. The Pages workflow has no pictures of the application, because taking them needs a .NET build and
   Chromium. So `build.py` writes the crops the manual uses to `docs/manual/pictures`, and they are
   committed like the PDFs. The numbered marks stay HTML.
4. The documentation is in German and English. The other languages of the homepage link to the
   English one. `/docs/` itself follows the saved language, then the browser's.
5. The address of a chapter is a fixed English word (`docs/de/pdo-mapping.html`), the same in both
   languages and independent of its number and title.
6. The search runs in the browser over a JSON file per language. No service sees what is searched.

## Consequences

- A changed sentence in `content.py` is online with the merge to `main`; the PDFs follow with the next
  build of the manual. Like the PDFs on the website, the documentation can be ahead of the released version.
- A new or moved crop needs a run of `build.py`. Until then the Pages check fails and names the picture.
- Every build of the manual that changes pictures adds up to 6 MB to the repository.
