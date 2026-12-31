"use strict";

import assert from "node:assert/strict";
import fs from "node:fs";
import test from "node:test";
import vm from "node:vm";

const docs = "artifacts/pages/docs";
const pages = lang => fs.readdirSync(`${docs}/${lang}`).filter(name => name.endsWith(".html")).sort();
const read = path => fs.readFileSync(`${docs}/${path}`, "utf8");

// The search without the page around it.
const source = read("docs.js");
const functions = source.slice(source.indexOf("function fold("), source.indexOf("const form ="));
const { findSections, excerpt } = vm.runInNewContext(`${functions}; ({ findSections, excerpt })`);

test("both languages have the same chapters, linked with each other", () => {
    assert.deepEqual(pages("de"), pages("en"));
    assert.ok(pages("en").length > 25);
    for (const [lang, other] of [["de", "en"], ["en", "de"]]) {
        for (const name of pages(lang)) {
            const html = read(`${lang}/${name}`);
            assert.ok(html.includes(`<html lang="${lang}">`), name);
            assert.ok(html.includes(`href="../${other}/${name === "index.html" ? "" : name}"`), name);
            assert.doesNotMatch(html, /{{|\dmm\b[^<]*"/, name);
        }
    }
});

test("every language of the homepage links to the documentation", () => {
    for (const tag of ["de", "en", "es", "fr", "it", "ja", "ko", "zh-Hans"]) {
        const html = fs.readFileSync(`artifacts/pages/${tag}.html`, "utf8");
        assert.ok(html.includes(`<a href="docs/${tag === "de" ? "de" : "en"}/"`), tag);
    }
});

test("the search finds the section, with or without umlauts", () => {
    const german = JSON.parse(read("de/search.json"));
    for (const query of ["Prüfsumme 13ff", "pruefsumme 13FF", "prufsumme 13ff"]) {
        assert.equal(findSections(german, query)[0].url, "srdo.html#die-pruefsumme-in-0x13ff", query);
    }
    const english = JSON.parse(read("en/search.json"));
    assert.match(findSections(english, "dbc")[0].url, /^reports.html#/);
    assert.equal(findSections(english, "dbc nosuchword").length, 0);
    assert.equal(findSections(english, "  ").length, 0);
});

test("the excerpt shows the words around the match", () => {
    const text = Array.from({ length: 60 }, (_, i) => `w${i}x`).join(" ");
    assert.match(excerpt(text, "w40x"), /^… w34x .*w40x.* …$/);
    assert.equal(excerpt("short text", "text"), "short text");
});

test("the address without a language follows the saved choice, then the browser", () => {
    const script = new vm.Script(read("language.js"));
    const destination = (languages, choice) => {
        let result;
        script.runInNewContext({
            navigator: { languages },
            localStorage: { getItem() {
                if (choice instanceof Error) throw choice;
                return choice;
            } },
            location: { search: "", hash: "", replace(url) { result = url; } },
        });
        return result;
    };
    assert.equal(destination(["de-AT", "en"]), "de/");
    assert.equal(destination(["fr", "de"]), "en/");
    assert.equal(destination(["nl", "de"]), "de/");
    assert.equal(destination(["sv"]), "en/");
    assert.equal(destination(["en"], "de"), "de/");
    assert.equal(destination(["de"], "ja"), "en/");
    assert.equal(destination(["de"], new Error("blocked")), "de/");
});
