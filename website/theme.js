"use strict";

const theme = document.querySelector(".theme");
function setTheme(dark) {
    document.documentElement.classList.toggle("dark", dark);
    theme.setAttribute("aria-pressed", String(dark));
    theme.title = dark ? theme.dataset.light : theme.dataset.dark;
}
let savedTheme;
try {
    savedTheme = localStorage.getItem("studio.theme");
} catch {
    // The system's preference applies when storage is disabled.
}
setTheme(savedTheme ? savedTheme === "dark" : window.matchMedia("(prefers-color-scheme: dark)").matches);
theme.hidden = false;
theme.onclick = () => {
    const dark = !document.documentElement.classList.contains("dark");
    setTheme(dark);
    try {
        // Without this, the next page of the documentation would switch back.
        localStorage.setItem("studio.theme", dark ? "dark" : "light");
    } catch {
        // The choice then applies to this page.
    }
};
