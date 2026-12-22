# ADR 0029 — The user manual is a PDF in every package

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability |
| See also | [docs/manual](../manual/README.md) |

## Context

The application needs a manual with pictures, in German and English. It works offline, and users of
different versions need the text that fits theirs.

## Decision

1. There is one PDF per language. The German user interface opens the German one, every other
   language the English one.
2. Both files are part of every package, in the folder `Manual` beside the executable. On macOS they
   are in `Contents/Resources`, because a signature treats files beside the executable as code.
3. If the file is missing, for example because only the executable was copied, the application opens
   the copy on the website.
4. The PDFs are committed. Text, layout and the code that takes the screenshots are in the repository
   too, but building the application needs neither Python nor a browser.
5. The screenshots come from the application itself, rendered without a display by a test that runs on
   request only. They show the sample files of the repository.

## Consequences

- Every download grows by about 7.5 MB.
- The manual is rebuilt by hand before a release that changes what it shows. No test notices if this is
  forgotten.
- The website has the manual of `main`, which can be ahead of the released version.
