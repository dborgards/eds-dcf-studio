# EdsDcf Studio homepage

The [Studio website](https://studio.eds-dcf.net/) uses HTML, CSS and a small browser script.
The website and the desktop app share the icon and the screenshots in
[`docs/design/screenshots`](../docs/design/screenshots). The interactive example shows the seven
objects in [sample-node.dcf](../tests/EdsDcfStudio.Core.Tests/TestData/sample-node.dcf).
Update the example if that file changes.

## Local preview

Run these commands from the repository root with Python 3 installed.

```sh
python3 eng/prepare-pages.py
python3 -m http.server 8080 --bind 127.0.0.1 --directory artifacts/pages
```

Open [the preview](http://127.0.0.1:8080/). Run the first command again after editing.
It checks links and asset paths and replaces the generated `artifacts/pages` directory.
Only the files selected in that script are published.

## Publishing

The [Pages workflow](../.github/workflows/pages.yml) checks the website on pull requests.
A push to `main` touching the site or its shared assets publishes the checked directory.
To redeploy, run the workflow manually on `main`.

GitHub Pages uses **GitHub Actions** as the source. Its custom domain is
`studio.eds-dcf.net`, configured under **Settings → Pages**. The DNS record for `studio`
is a CNAME to `dborgards.github.io.`. See [GitHub's custom domain guide](https://docs.github.com/en/pages/configuring-a-custom-domain-for-your-github-pages-site/managing-a-custom-domain-for-your-github-pages-site).

At the first binary release, update Downloads and the project status in `index.html` and the
repository README. Keep the signing policy accurate for the binaries being distributed and link
to it from the release notes.

## Assets

- [Inter](https://rsms.me/inter/) Latin variable font from `@fontsource-variable/inter` 5.3.2,
  distributed under the [SIL Open Font License](fonts/OFL.txt).
- GitHub mark from [Octicons](https://github.com/primer/octicons) under the
  [MIT license](octicons-LICENSE.txt).
