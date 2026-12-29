// Keep individual keystrokes local, including on interactive server connections.
export function attachNumeric(input, scale, point, group, sizes, minus) {
    const lifetime = new AbortController();
    const on = (type, handler) => input.addEventListener(type, handler, { signal: lifetime.signal });
    const locked = () => input.disabled || input.readOnly;
    let dirty = false;

    function format(digits, negative) {
        if (!digits) return "";
        const padded = digits.replace(/^0+/, "").padStart(scale + 1, "0");
        let integer = padded.slice(0, padded.length - scale);
        let tail = scale ? point + padded.slice(-scale) : "";
        for (let i = 0; group && sizes.length; i++) {
            const size = sizes[Math.min(i, sizes.length - 1)];
            if (!size || integer.length <= size) break;
            tail = group + integer.slice(-size) + tail;
            integer = integer.slice(0, -size);
        }
        return (negative ? minus : "") + integer + tail;
    }

    function update(value) {
        input.value = value;
        input.setSelectionRange(value.length, value.length);
        dirty = true;
        input.dispatchEvent(new Event("input", { bubbles: true }));
    }

    on("beforeinput", event => {
        if (locked() || event.isComposing) return;
        const all = input.selectionStart === 0 && input.selectionEnd === input.value.length;
        const digits = all ? "" : input.value.replace(/\D/g, "");
        const negative = !all && input.value.startsWith(minus);
        if (event.inputType.startsWith("delete")) {
            event.preventDefault();
            update(format(digits.slice(0, -1).replace(/^0+/, ""), negative));
        } else if (event.inputType === "insertText") {
            event.preventDefault();
            if (event.data === "-") update(format(digits || "0", !negative));
            else if (/^\d+$/.test(event.data)) update(format(digits + event.data, negative));
        }
    });
    on("paste", event => {
        if (locked()) return;
        event.preventDefault();
        const text = event.clipboardData.getData("text/plain").trim();
        if (/^-?\d+$/.test(text)) update(format(text.replace("-", ""), text.startsWith("-")));
        else update(text);
    });
    const commit = () => {
        if (!dirty || locked()) return;
        dirty = false;
        input.dispatchEvent(new Event("change", { bubbles: true }));
    };
    on("blur", commit);
    on("keydown", event => {
        if (event.key === "Enter") commit();
    });
    return { dispose: () => lifetime.abort() };
}
