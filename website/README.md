# EdsDcf Studio homepage

The [Studio website](https://studio.eds-dcf.net/) uses HTML, CSS and small browser scripts.
The website and the desktop app share the icon and the screenshots in
[`docs/design/screenshots`](../docs/design/screenshots). The interactive example shows the seven
objects in [sample-node.dcf](../tests/EdsDcfStudio.Core.Tests/TestData/sample-node.dcf).
Update the example if that file changes.

## Homepage content

Lead with what can be checked offline before commissioning. The questions link
device identity to object 1018h, mapping to the 64-bit PDO frame, and CAN-ID
conflicts to the network. Explain firmware compatibility and what evidence can
be shared with suppliers. Keep examples within the published version’s scope.

## Which tool fits

`canopen-file-tools.html` and `canopen-dateiwerkzeuge.html` answer what people ask search engines and AI
assistants about file tools. Update both together and check every statement against the released version,
also the ones about what the application does not do. They agree with
[COMPARISON.md](../docs/COMPARISON.md), where the sources are.

## Search engines

The build writes `robots.txt` and `sitemap.xml` from the canonical address of each page, and a schema.org
description of the application into the homepage. Neither needs an update by hand.
A test limits titles to 70 and descriptions to 160 characters and asks for a description of every image, as
the webmaster tools of the search engines do.

## Documentation

`docs/` on the site is made from the text of the [user manual](../docs/manual/README.md), see
[ADR 0062](../docs/decisions/0062-documentation-website.md). Change the text there. This folder has only the
frame: `docs/page.html`, its styles, the search and the labels in `docs/locales`.

## Languages

Edit the shared layout in `index.html` and the copy in `locales/*.json`. Keep keys and
named placeholders in sync with `en.json`. The build escapes text, inserts links and
code from `components()` in the Pages script, and checks every generated page.
See [ADR 0050](../docs/decisions/0050-website-languages.md) for the routing decision.

Run `node --test website/tests/language.test.js website/tests/docs.test.js` after building. To exercise the
menu in a 320 px viewport, serve the repository root on localhost and open
`/website/tests/menu.html` in a fresh browser profile. This test cycles through
all eight languages and clears the test origin's language preference.

The root page uses the first supported entry in the browser's language list, ignoring
region and case. Chinese uses simplified characters. English is the fallback.
Each language also has a stable URL, e.g. `/de.html#downloads`. Explicit URLs bypass
detection. Picking a language saves it locally for future visits to the root.
Choose **Browser language** to clear the preference. With storage blocked, links
still work. With JavaScript off, the root stays in English and the menu uses plain links.
Screenshots are shared. The manual is available in English and German.

## Imprint

`impressum.html` is the German imprint and `imprint.html` the English one, which every other language
links to in its footer. They follow the [imprint of borgards.biz](https://borgards.biz/impressum);
update all three together. Two differences are intended: these pages have their own e-mail address and
no fax number. The Mac App Store listing uses `imprint.html` as the support URL, so keep the contact
details and the address of that page.

## Local preview

Run these commands from the repository root with Python 3 installed.

```sh
python3 eng/prepare-pages.py
python3 -m http.server 8080 --bind 127.0.0.1 --directory artifacts/pages
```

Open [the preview](http://127.0.0.1:8080/). Run the first command again after editing.
It checks links and asset paths and replaces the generated `artifacts/pages` directory.
Only the files selected in that script are published, with the PDFs of the [user manual](../docs/manual/README.md).

To check the sticky header, use a 320 × 260 viewport and set the root font size to 200%.
Open the menu and verify that you can scroll to its last link. Follow **Features** with
the keyboard and check that the section receives focus below the header. Restore the
font size and repeat without reloading to check that the header can shrink again.

## Publishing

The [Pages workflow](../.github/workflows/pages.yml) checks the website on pull requests.
A push to `main` touching the site or its shared assets publishes the checked directory.
To redeploy, run the workflow manually on `main`.

GitHub Pages uses **GitHub Actions** as the source. Its custom domain is
`studio.eds-dcf.net`, configured under **Settings → Pages**. The DNS record for `studio`
is a CNAME to `dborgards.github.io.`. See [GitHub's custom domain guide](https://docs.github.com/en/pages/configuring-a-custom-domain-for-your-github-pages-site/managing-a-custom-domain-for-your-github-pages-site).

The download section in each locale describes the released version.
Update all locales and the repository README with every release that changes either. Keep the signing policy accurate for the binaries being distributed and link
to it from the release notes.

## Assets

- [Inter](https://rsms.me/inter/) Latin variable font from `@fontsource-variable/inter` 5.3.2,
  distributed under the [SIL Open Font License](fonts/OFL.txt).
- `borgards-biz-light.png` and `borgards-biz-dark.png`: the logo of borgards.biz with its subtitle for
  the light and the dark theme of the imprint, scaled down from that site. Not covered by the MIT license.
- GitHub mark from [Octicons](https://github.com/primer/octicons) under the
  [MIT license](octicons-LICENSE.txt).
