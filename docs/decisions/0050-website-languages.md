# ADR 0050 — Generate a static homepage for each Studio language

## Context

The [homepage](../../website/README.md) runs on GitHub Pages. It needs the eight
languages of [ADR 0004](0004-localization.md), stable links to downloads and
policies, and a way to override the browser's preference.

## Decision

Generate one HTML file per language from a shared template and UTF-8 JSON
catalogues. The Pages build checks the English key set, named placeholders and
local references before replacing the output. Each page carries its own metadata
and alternate links. The screenshots and the two manual PDFs remain shared.

Only the neutral entry point negotiates the language. It tries a saved choice,
then the browser's language list in order, and falls back to English. Chinese
variants use Simplified Chinese. Selecting the browser default clears the choice.
Direct links to a particular language bypass this logic. Language changes keep the
query and fragment, including links to the two policies.

## Consequences

The site needs no translation service or server-side routing. A manual selection
works without JavaScript or storage through ordinary links. Without JavaScript
the root shows English, and without storage a choice applies to the current URL.
Switching language loads a new document and resets transient demo state.
