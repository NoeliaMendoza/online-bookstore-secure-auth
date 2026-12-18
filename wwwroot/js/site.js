const siteHeader = document.querySelector("[data-site-header]");
const navToggle = siteHeader?.querySelector("[data-nav-toggle]");
const headerDisclosures = [...document.querySelectorAll("[data-header-disclosure]")];

if (siteHeader && navToggle) {
    siteHeader.dataset.enhanced = "true";
    navToggle.addEventListener("click", () => {
        const expanded = navToggle.getAttribute("aria-expanded") === "true";
        navToggle.setAttribute("aria-expanded", String(!expanded));
        siteHeader.dataset.menuOpen = String(!expanded);
        headerDisclosures.forEach(disclosure => { disclosure.open = false; });
    });
}

for (const disclosure of headerDisclosures) {
    disclosure.addEventListener("toggle", () => {
        if (!disclosure.open) return;
        for (const other of headerDisclosures) {
            if (other !== disclosure) other.open = false;
        }
    });
}

document.addEventListener("click", event => {
    for (const disclosure of headerDisclosures) {
        if (disclosure.open && !disclosure.contains(event.target)) disclosure.open = false;
    }
});

document.addEventListener("keydown", event => {
    if (event.key !== "Escape") return;
    const openDisclosure = headerDisclosures.find(disclosure => disclosure.open);
    if (openDisclosure) {
        const summary = openDisclosure.querySelector("summary");
        openDisclosure.open = false;
        summary?.focus();
    } else if (navToggle?.getAttribute("aria-expanded") === "true") {
        navToggle.click();
        navToggle.focus();
    }
});

for (const toggle of document.querySelectorAll("[data-password-toggle]")) {
    const input = document.getElementById(toggle.getAttribute("aria-controls"));
    if (!input) continue;
    toggle.hidden = false;
    toggle.addEventListener("click", () => {
        const isVisible = input.type === "text";
        input.type = isVisible ? "password" : "text";
        const spanish = document.documentElement.lang === "es";
        toggle.textContent = isVisible ? (spanish ? "Mostrar" : "Show") : (spanish ? "Ocultar" : "Hide");
        toggle.setAttribute("aria-pressed", String(!isVisible));
    });
}

for (const form of document.querySelectorAll("form[data-confirm]")) {
    form.addEventListener("submit", event => {
        if (!window.confirm(form.dataset.confirm)) event.preventDefault();
    });
}
