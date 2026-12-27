"use strict";

// Run in the head on the neutral URL, before painting the English fallback.
(() => {
    const pages = new Map();
    for (const link of document.querySelectorAll('link[rel="alternate"][hreflang]')) {
        if (link.hreflang !== "x-default") pages.set(link.hreflang.split("-")[0], link.hreflang);
    }
    let choice;
    try {
        choice = localStorage.getItem("studio.language");
    } catch {
        // Explicit language URLs still work when storage is disabled.
    }
    const preferences = navigator.languages?.length ? navigator.languages : [navigator.language];
    const language = [choice, ...preferences]
        .map(tag => pages.get(tag?.toLowerCase().split("-")[0]))
        .find(Boolean);
    if (language && language !== document.documentElement.lang) {
        location.replace(language + ".html" + location.search + location.hash);
    }
})();
