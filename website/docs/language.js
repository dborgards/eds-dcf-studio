"use strict";

// The address without a language: German for those who chose or prefer it, English for all others.
(() => {
    let choice;
    try {
        choice = localStorage.getItem("studio.language");
    } catch {
        // The browser's language decides when storage is disabled.
    }
    const supported = /^(de|en|fr|es|it|zh|ko|ja)\b/i;
    const preferences = navigator.languages?.length ? navigator.languages : [navigator.language];
    const language = [choice, ...preferences].find(tag => supported.test(tag ?? ""));
    location.replace((/^de\b/i.test(language ?? "") ? "de/" : "en/") + location.search + location.hash);
})();
