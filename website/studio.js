"use strict";

const theme = document.querySelector(".theme");
function setTheme(dark) {
    document.documentElement.classList.toggle("dark", dark);
    theme.setAttribute("aria-pressed", String(dark));
    theme.title = dark ? "Switch to light mode" : "Switch to dark mode";
}
setTheme(window.matchMedia("(prefers-color-scheme: dark)").matches);
theme.hidden = false;
theme.onclick = () => setTheme(!document.documentElement.classList.contains("dark"));

const menu = document.querySelector(".menu");
const nav = document.querySelector("nav");
menu.hidden = false;

// Text zoom can wrap the toolbar. Keep anchor targets and the menu clear of it.
const header = document.querySelector("header");
function updateHeaderHeight() {
    const height = Math.ceil(header.getBoundingClientRect().height);
    document.documentElement.style.setProperty("--bar-height", `${height}px`);
}
updateHeaderHeight();
if ("ResizeObserver" in window) new ResizeObserver(updateHeaderHeight).observe(header);
else window.addEventListener("resize", updateHeaderHeight);

function toggleMenu(open) {
    // Return focus before hiding a link. Native fragment navigation then focuses the section.
    if (!open && nav.contains(document.activeElement)) menu.focus({ preventScroll: true });
    menu.setAttribute("aria-expanded", String(open));
    if (open) nav.querySelector("a").focus({ preventScroll: true });
}
menu.onclick = () => toggleMenu(menu.getAttribute("aria-expanded") !== "true");
// Dismiss the overlay when a link is followed or focus moves to the page underneath.
document.addEventListener("click", event => {
    if (menu.getAttribute("aria-expanded") === "true" && !menu.contains(event.target)
        && (!nav.contains(event.target) || event.target.closest("a"))) toggleMenu(false);
});
document.addEventListener("focusin", event => {
    if (menu.getAttribute("aria-expanded") === "true" && !event.target.closest("header")) toggleMenu(false);
});
document.addEventListener("keydown", event => {
    if (event.key === "Escape" && menu.getAttribute("aria-expanded") === "true") {
        toggleMenu(false);
    }
});

// A native picker replaces the tree when the two panes no longer fit side by side.
const objects = document.querySelectorAll(".tree button");
const inspector = document.querySelector(".inspector");
const picker = document.createElement("select");
picker.setAttribute("aria-label", "Select an object");
inspector.before(picker);
function inspect(button) {
    const data = button.dataset;
    const index = button.querySelector("code").textContent;
    for (const item of objects) item.setAttribute("aria-pressed", String(item === button));
    picker.value = index;
    inspector.querySelector("code").textContent = index;
    inspector.querySelector("strong").textContent = button.textContent.slice(index.length).trim();
    const list = inspector.querySelector("dl");
    list.replaceChildren();
    const fields = [
        [data.entries ? "Object type" : "Data type", data.type],
        ["Sub-objects", data.entries], ["Access", data.access], ["Default", data.default],
        ["Limits", data.limits], ["Configured", data.value], ["PDO mapping", data.pdo || "No"],
    ];
    for (const [label, value] of fields) {
        if (!value) continue;
        const term = document.createElement("dt");
        const detail = document.createElement("dd");
        term.textContent = label;
        detail.textContent = value;
        list.append(term, detail);
    }
}
for (const item of objects) {
    picker.add(new Option(item.textContent, item.querySelector("code").textContent));
    item.onclick = () => inspect(item);
}
picker.onchange = () => inspect(objects[picker.selectedIndex]);
inspect(document.querySelector(".tree [aria-pressed=true]"));
document.querySelector(".hint").hidden = false;

const dialog = document.querySelector("dialog");
for (const link of document.querySelectorAll(".shots a")) {
    link.addEventListener("click", event => {
        if (!dialog.showModal || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        const img = dialog.querySelector("img");
        img.src = link.href;
        img.alt = link.querySelector("img").alt;
        dialog.querySelector("strong").textContent = link.textContent.trim();
        dialog.showModal();
    });
}
dialog.querySelector("button").onclick = () => dialog.close();
dialog.onclick = event => {
    if (event.target === dialog) dialog.close();
};

const copy = document.querySelector(".commands button");
if (navigator.clipboard) {
    copy.hidden = false;
    copy.onclick = async () => {
        try {
            await navigator.clipboard.writeText(document.querySelector("pre code").textContent);
            copy.textContent = "Copied";
        } catch {
            copy.textContent = "Copy unavailable";
        }
        setTimeout(() => { copy.textContent = "Copy"; }, 2000);
    };
}

// Make a direct link to either policy open the relevant disclosure.
function openPolicy() {
    const target = document.getElementById(location.hash.slice(1));
    if (target instanceof HTMLDetailsElement) target.open = true;
}
window.addEventListener("hashchange", openPolicy);
for (const link of document.querySelectorAll('a[href^="#"]')) {
    link.addEventListener("click", () => {
        if (link.hash === location.hash) openPolicy();
    });
}
openPolicy();
