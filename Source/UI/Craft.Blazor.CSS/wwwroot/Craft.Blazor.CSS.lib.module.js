let initialized = false;

export function afterWebStarted() {
    if (initialized) return;
    initialized = true;
    document.addEventListener("focusin", event => {
        event.target.closest(".craft-preview")?.removeAttribute("data-dismissed");
        if (event.target.matches("[data-craft-select]"))
            event.target.select?.();
    });
    document.addEventListener("input", ({ target }) => {
        if (target.matches("[data-craft-otp]"))
            target.value = target.value.replace(/\D/g, "").slice(0, Number(target.dataset.craftOtp));
    }, true);
    document.addEventListener("pointerover", event => {
        event.target.closest(".craft-preview")?.removeAttribute("data-dismissed");
    });
    document.addEventListener("keydown", event => {
        const input = event.target;
        if (event.isComposing) return;
        if (event.key === "Escape")
            document.querySelectorAll(".craft-preview:is(:hover,:focus-within)").forEach(card => card.dataset.dismissed = "");
        if (event.key === "Enter" && input.matches("[data-craft-inline]"))
            event.preventDefault();
        if (event.altKey && event.key === "/") {
            const search = document.querySelector('[data-craft-search="shortcut"]:enabled');
            if (search) {
                event.preventDefault();
                search.focus();
            }
        }
        if (event.key === "Enter" && input.matches("[data-craft-tag]")) {
            event.preventDefault();
            input.nextElementSibling.click();
        }
        if (event.key === "Escape" && input.matches("[data-craft-search]:enabled:not([readonly])")) {
            event.preventDefault();
            input.value = "";
            input.dispatchEvent(new Event("input", { bubbles: true }));
        }
    });
    for (const name of ["keyup", "keydown", "focusout"]) {
        document.addEventListener(name, event => {
            if (event.target.matches("[data-craft-password]")) {
                const warning = event.target.closest(".craft-field")?.querySelector("[data-craft-caps]");
                if (warning) warning.hidden = !event.getModifierState?.("CapsLock");
            }
        });
    }
}

export const afterStarted = afterWebStarted;
