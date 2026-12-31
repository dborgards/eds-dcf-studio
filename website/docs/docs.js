"use strict";

// On a narrow screen the chapters start folded, so that the text comes first.
const chapters = document.querySelector("#chapters");
const narrow = window.matchMedia("(max-width: 61rem)");
function foldChapters() {
    chapters.open = !narrow.matches;
}
foldChapters();
narrow.addEventListener("change", foldChapters);

// The sidebar scrolls on its own. Start it at the chapter this page shows.
const current = chapters.querySelector("[aria-current]");
if (current && !narrow.matches) {
    const sidebar = document.querySelector("aside");
    const below = current.getBoundingClientRect().top - sidebar.getBoundingClientRect().top;
    if (below > sidebar.clientHeight * .6) sidebar.scrollTop = below - sidebar.clientHeight / 3;
}

// "Prüfsumme", "pruefsumme" and "prufsumme" are the same word to the search.
function fold(text) {
    return text.toLowerCase()
        .replace(/ae/g, "a").replace(/oe/g, "o").replace(/ue/g, "u").replace(/ß/g, "ss")
        .normalize("NFD").replace(/[\u0300-\u036f]/g, "");
}

// Every word has to occur in a section. A match in a title counts more than one in the text.
function findSections(sections, query) {
    const words = fold(query).split(/\s+/).filter(Boolean);
    if (!words.length) return [];
    const found = [];
    for (const section of sections) {
        const title = fold(section.title);
        const chapter = fold(section.chapter);
        const text = fold(section.text);
        let score = 0;
        for (const word of words) {
            const points = (title.includes(word) ? 8 : 0) + (chapter.includes(word) ? 3 : 0)
                + Math.min(text.split(word).length - 1, 3);
            if (!points) {
                score = 0;
                break;
            }
            score += points;
        }
        if (score) found.push({ section, score });
    }
    return found.sort((a, b) => b.score - a.score).map(item => item.section);
}

// The text around the first word that occurs in it.
function excerpt(text, query) {
    const parts = text.split(" ");
    const words = fold(query).split(/\s+/).filter(Boolean);
    const hit = parts.findIndex(part => words.some(word => fold(part).includes(word)));
    const start = Math.max(0, hit - 6);
    return (start ? "… " : "") + parts.slice(start, start + 22).join(" ") + (start + 22 < parts.length ? " …" : "");
}

const form = document.querySelector("#search");
const input = form.querySelector("input");
const results = form.querySelector("#results");
const status = results.querySelector("[role=status]");
let index;
function loadIndex() {
    index ??= fetch("search.json").then(response => {
        if (!response.ok) throw new Error(response.statusText);
        return response.json();
    }).catch(error => {
        index = undefined; // The next key press tries again.
        throw error;
    });
    return index;
}

async function search() {
    const query = input.value.trim();
    if (query.length < 2) {
        results.hidden = true;
        return;
    }
    let found = [];
    let message;
    try {
        found = findSections(await loadIndex(), query);
        message = found.length === 1 ? form.dataset.one
            : found.length ? form.dataset.many.replace("{n}", found.length) : form.dataset.none;
    } catch {
        message = form.dataset.error;
    }
    if (query !== input.value.trim()) return; // Typed on while the index was loading.
    status.textContent = message;
    results.querySelector("ol").replaceChildren(...found.slice(0, 12).map(section => {
        const item = document.createElement("li");
        const link = document.createElement("a");
        const title = document.createElement("strong");
        const place = document.createElement("small");
        const text = document.createElement("span");
        link.href = section.url;
        title.textContent = section.title;
        place.textContent = section.chapter;
        text.textContent = excerpt(section.text, query);
        link.append(title, place, text);
        item.append(link);
        return item;
    }));
    results.hidden = false;
}

form.hidden = false;
input.addEventListener("focus", () => loadIndex().catch(() => {}));
input.addEventListener("input", search);
form.addEventListener("submit", async event => {
    event.preventDefault();
    await search();
    if (!results.hidden) results.querySelector("a")?.click();
});
form.addEventListener("keydown", event => {
    if (event.key !== "Escape" || results.hidden) return;
    event.preventDefault();
    results.hidden = true;
    input.focus();
});
document.addEventListener("click", event => {
    // A result may be on this page already.
    if (!form.contains(event.target) || event.target.closest("#results a")) results.hidden = true;
});
