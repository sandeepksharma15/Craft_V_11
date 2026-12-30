export function focusInvalid(root) {
    const form = root.closest("form");
    const field = form?.querySelector(':is(input,textarea,select,button,[contenteditable]):enabled[aria-invalid=true], fieldset[aria-invalid=true] input:enabled, [contenteditable][aria-invalid=true]');
    field?.focus();
}
