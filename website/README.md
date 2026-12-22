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

Downloads in `index.html` names the released version, what it holds and what is only on `main`.
Update it, and the repository README, with every release that changes either. Keep the signing policy accurate for the binaries being distributed and link
to it from the release notes.

## Assets

- [Inter](https://rsms.me/inter/) Latin variable font from `@fontsource-variable/inter` 5.3.2,
  distributed under the [SIL Open Font License](fonts/OFL.txt).
- GitHub mark from [Octicons](https://github.com/primer/octicons) under the
  [MIT license](octicons-LICENSE.txt).
