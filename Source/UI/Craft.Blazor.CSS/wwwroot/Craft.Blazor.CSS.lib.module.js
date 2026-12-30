export function afterWebStarted() {
    document.addEventListener("focusin", event => {
        if (event.target.matches("[data-craft-select]"))
            event.target.select?.();
    });
}
