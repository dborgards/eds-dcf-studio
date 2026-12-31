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

test("German links to the German imprint, every other language to the English one", () => {
    for (const { hreflang: tag } of links.filter(link => link.hreflang !== "x-default")) {
        const copy = JSON.parse(fs.readFileSync(`website/locales/${tag}.json`, "utf8"));
        const html = fs.readFileSync(`artifacts/pages/${tag}.html`, "utf8");
        const target = tag === "de" ? 'hreflang="de" href="impressum.html"' : 'hreflang="en" href="imprint.html"';
        assert.ok(html.includes(`<a ${target}>${copy.imprint}</a>`), tag);
        assert.doesNotMatch(html, /mailto:|tel:|<address>/, tag);
    }
});

test("both imprints have the same contact details and link to each other", () => {
    const english = fs.readFileSync("artifacts/pages/imprint.html", "utf8");
    const german = fs.readFileSync("artifacts/pages/impressum.html", "utf8");
    assert.match(english, /<html lang="en">/);
    assert.match(german, /<html lang="de">/);
    assert.match(english, /<a [^>]*href="impressum.html">Deutsch</);
    assert.match(german, /<a [^>]*href="imprint.html">English</);
    const contacts = html => html.match(/(?:mailto|tel):[^"]+/g);
    assert.equal(contacts(english).length, 2);
    assert.deepEqual(contacts(german), contacts(english));
    assert.doesNotMatch(english + german, /{{/);
});

test("the sitemap lists every page once, and robots.txt names it", () => {
    const urls = Array.from(fs.readFileSync("artifacts/pages/sitemap.xml", "utf8").matchAll(/<loc>([^<]+)<\/loc>/g), match => match[1]);
    assert.equal(new Set(urls).size, urls.length);
    for (const page of ["en.html", "de.html", "canopen-file-tools.html", "canopen-dateiwerkzeuge.html", "docs/en/", "docs/de/findings.html"]) {
        assert.ok(urls.includes(`https://studio.eds-dcf.net/${page}`), page);
    }
    // These two only choose a language.
    for (const page of ["", "index.html", "docs/", "docs/index.html"]) {
        assert.ok(!urls.includes(`https://studio.eds-dcf.net/${page}`), page);
    }
    const robots = fs.readFileSync("artifacts/pages/robots.txt", "utf8");
    assert.match(robots, /^Sitemap: https:\/\/studio\.eds-dcf\.net\/sitemap\.xml$/m);
    assert.doesNotMatch(robots, /Disallow/);
});

test("every homepage describes the released application for search engines", () => {
    const version = fs.readFileSync("README.md", "utf8").match(/version (\d+\.\d+\.\d+) is released/)[1];
    for (const { hreflang: tag } of links.filter(link => link.hreflang !== "x-default")) {
        const html = fs.readFileSync(`artifacts/pages/${tag}.html`, "utf8");
        const data = JSON.parse(html.match(/<script type="application\/ld\+json">(.*?)<\/script>/)[1]);
        assert.equal(data["@type"], "SoftwareApplication");
        assert.equal(data.softwareVersion, version);
        assert.equal(data.description, JSON.parse(fs.readFileSync(`website/locales/${tag}.json`, "utf8")).description);
        assert.ok(html.includes(`href="${tag === "de" ? "canopen-dateiwerkzeuge" : "canopen-file-tools"}.html"`), tag);
    }
});

test("every image on every page has a description", () => {
    const pages = fs.readdirSync("artifacts/pages", { recursive: true }).filter(name => name.endsWith(".html"));
    assert.ok(pages.length > 60);
    for (const page of pages) {
        for (const [image] of fs.readFileSync(`artifacts/pages/${page}`, "utf8").matchAll(/<img\b[^>]*>/g)) {
            assert.match(image, / alt="[^"]*\S[^"]*"/, `${page}: ${image}`);
        }
    }
});

test("search engines show the title and the description of every page in full", () => {
    const text = html => html.replaceAll("&amp;", "&").replaceAll("&#x27;", "'").replaceAll("&quot;", '"');
    for (const page of fs.readdirSync("artifacts/pages", { recursive: true }).filter(name => name.endsWith(".html"))) {
        const html = fs.readFileSync(`artifacts/pages/${page}`, "utf8");
        const title = text(html.match(/<title>(.*?)<\/title>/)[1]);
        const description = text(html.match(/<meta name="description" content="([^"]*)"/)?.[1] ?? "");
        assert.ok(title.length <= 70, `${page}: title of ${title.length} characters`);
        assert.ok(description.length >= 25 && description.length <= 160, `${page}: description of ${description.length} characters`);
        assert.equal(html.match(/<h1\b/g)?.length, 1, `${page}: number of h1`);
        assert.match(html, /<link rel="canonical" href="https:/, page);
    }
});
