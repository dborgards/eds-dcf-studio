"use strict";

import assert from "node:assert/strict";
import fs from "node:fs";
import test from "node:test";
import vm from "node:vm";

const root = fs.readFileSync("artifacts/pages/index.html", "utf8");
const script = new vm.Script(fs.readFileSync("artifacts/pages/language.js", "utf8"));
const links = Array.from(root.matchAll(/rel="alternate" hreflang="([^"]+)"/g),
    match => ({ hreflang: match[1] }));

function destination(languages, choice, language = "en") {
    let result = "index.html";
    script.runInNewContext({
        document: { documentElement: { lang: "en" }, querySelectorAll: () => links },
        navigator: { languages, language },
        localStorage: { getItem() {
            if (choice instanceof Error) throw choice;
            return choice;
        } },
        location: { search: "?ref=docs", hash: "#privacy", replace(url) { result = url; } },
    });
    return result;
}

test("all eight explicit language pages bypass detection", () => {
    assert.match(root, /src="language.js"/);
    const tags = links.map(link => link.hreflang).filter(tag => tag !== "x-default");
    assert.deepEqual(tags.sort(), ["de", "en", "es", "fr", "it", "ja", "ko", "zh-Hans"]);
    for (const tag of tags) {
        const html = fs.readFileSync(`artifacts/pages/${tag}.html`, "utf8");
        assert.ok(html.includes(`<html lang="${tag}">`));
        assert.ok(html.includes(`href="${tag}.html" aria-current="page"`));
        assert.doesNotMatch(html, /language\.js|{{/);
    }
});

test("first supported preference preserves the query and fragment", () => {
    assert.equal(destination(["de-CH", "en"]), "de.html?ref=docs#privacy");
    assert.equal(destination(["nl", "fr-CA", "de"]), "fr.html?ref=docs#privacy");
    assert.equal(destination(["en-GB", "ja"]), "index.html");
    assert.equal(destination(["ZH-CN"]), "zh-Hans.html?ref=docs#privacy");
    assert.equal(destination(["zh-Hans-SG"]), "zh-Hans.html?ref=docs#privacy");
    assert.equal(destination(["sv-SE"]), "index.html");
    assert.equal(destination([], null, "ko-KR"), "ko.html?ref=docs#privacy");
});

test("manual choice takes precedence and storage is optional", () => {
    assert.equal(destination(["fr"], "en"), "index.html");
    assert.equal(destination(["fr"], "ja"), "ja.html?ref=docs#privacy");
    assert.equal(destination(["it"], "unknown"), "it.html?ref=docs#privacy");
    assert.equal(destination(["es"], new Error("blocked")), "es.html?ref=docs#privacy");
});

test("every locale explains the offline checks on the generated page", () => {
    for (const { hreflang: tag } of links.filter(link => link.hreflang !== "x-default")) {
        const copy = JSON.parse(fs.readFileSync(`website/locales/${tag}.json`, "utf8"));
        const html = fs.readFileSync(`artifacts/pages/${tag}.html`, "utf8");
        const headline = copy.headline.replace("{canopen}", "<em>CANopen</em>");
        assert.ok(html.includes(`<h1 id="headline">${headline}</h1>`), tag);
        for (const key of ["browse", "map", "nodes", "assess", "reports"]) {
            assert.match(copy[key], /[?？]$/u, `${tag} ${key}`);
            assert.ok(html.includes(`<h3>${copy[key]}</h3>`), `${tag} ${key}`);
        }
        assert.match(copy.browseText, /1018h/);
        assert.match(copy.mapText, /64/);
        assert.match(copy.nodes, /CAN-ID/);
        assert.match(copy.reportsText, /PDF.*HTML.*Markdown/);
    }
});

test("every language links to the English imprint, which has the contact details", () => {
    for (const { hreflang: tag } of links.filter(link => link.hreflang !== "x-default")) {
        const copy = JSON.parse(fs.readFileSync(`website/locales/${tag}.json`, "utf8"));
        const html = fs.readFileSync(`artifacts/pages/${tag}.html`, "utf8");
        assert.ok(html.includes(`<a hreflang="en" href="imprint.html">${copy.imprint}</a>`), tag);
        assert.doesNotMatch(html, /mailto:|tel:|<address>/, tag);
    }
    const imprint = fs.readFileSync("artifacts/pages/imprint.html", "utf8");
    assert.match(imprint, /<html lang="en">/);
    assert.match(imprint, /mailto:/);
    assert.match(imprint, /tel:/);
    assert.doesNotMatch(imprint, /{{/);
});
