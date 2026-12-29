"use strict";

const theme = document.querySelector(".theme");
function setTheme(dark) {
    document.documentElement.classList.toggle("dark", dark);
    theme.setAttribute("aria-pressed", String(dark));
    theme.title = dark ? theme.dataset.light : theme.dataset.dark;
}
setTheme(window.matchMedia("(prefers-color-scheme: dark)").matches);
theme.hidden = false;
theme.onclick = () => setTheme(!document.documentElement.classList.contains("dark"));
