# User manual

Two PDFs, one German and one English, with the same chapters. They ship with the application
(Help, F1), with every release and on the [website](https://studio.eds-dcf.net/)
([ADR 0029](../decisions/0029-manual-as-pdf-in-every-package.md)).

| File | Content |
| --- | --- |
| `content.py` | the text of both languages, side by side, chapter by chapter |
| `layout.py`, `manual.css` | the building blocks of a page and their look |
| `build.py`, `print.cjs`, `reports.cjs` | HTML to PDF with Chromium |
| `*.pdf` | the result, committed so that a build of the application needs none of the tools |

Labels of the application are not typed in the text: `ui("Action_Save")` reads them from
`Strings*.resx`, so they match the buttons.

## Building

Needs Python 3 with `pillow` and `pypdf`, Node with `playwright` and its Chromium, and the fonts
Inter and Noto Sans CJK installed. From the repository root:

```bash
export EDSDCF_MANUAL_SCREENSHOTS=/tmp/manual-screenshots
export EDSDCF_MANUAL_DEVICES=/tmp/devices      # a new folder; the pictures show this path
dotnet build tests/EdsDcfStudio.App.Tests -c Release -p:Version=1.1.0   # the version the pictures show
dotnet test tests/EdsDcfStudio.App.Tests -c Release --no-build --filter "FullyQualifiedName~ManualScreenshots"
python3 docs/manual/build.py "$EDSDCF_MANUAL_SCREENSHOTS" --version 1.1
```

The build prints the free space of every page and stops when text runs into the footer. Look at the
pages afterwards: the numbered marks on the pictures follow the controls, but a picture's crop is fixed.

## When to rebuild

When a release changes something the manual shows or describes. Without the two environment variables
the test `ManualScreenshots` is skipped, so the only reminder is the step "Check the manual" in the
[release process](../release-process.md#cutting-a-release).
