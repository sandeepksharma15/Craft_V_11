const formats = ["bold", "italic", "underline"];

function readRuns(node) {
    const runs = [];
    function visit(child, style) {
        if (child.nodeType === Node.TEXT_NODE || child.nodeName === "BR") {
            const text = child.nodeName === "BR" ? "\n" : child.data;
            if (!text) return;
            const last = runs.at(-1);
            if (last && formats.every(key => last[key] === style[key])) last.text += text;
            else runs.push({ text, ...style });
            return;
        }
        if (child.nodeType !== Node.ELEMENT_NODE) return;
        const next = { ...style };
        for (const key of formats) {
            if (child.classList.contains("craft-run--" + key)) next[key] = true;
        }
        for (const nested of child.childNodes) visit(nested, next);
    }
    if (node.childNodes.length === 1 && node.firstChild.nodeName === "BR") return [];
    for (const child of node.childNodes) visit(child, { bold: false, italic: false, underline: false });
    return runs;
}

export function attachEditor(root, receiver) {
    const editor = root.querySelector("[role=textbox]");
    const lifetime = new AbortController();
    const on = (node, event, handler) => node.addEventListener(event, handler, { signal: lifetime.signal });
    const warning = root.querySelector("[role=alert]");
    let accepted = [];
    const notify = () => {
        const runs = readRuns(editor);
        // Leave room for the interop envelope within the default Blazor Server message limit.
        if (new TextEncoder().encode(JSON.stringify(runs)).length > 24576) {
            warning.hidden = false;
            render(accepted);
            saved = null;
            return;
        }
        warning.hidden = true;
        accepted = runs;
        receiver.invokeMethodAsync("UpdateAsync", runs);
    };
    const render = runs => {
        editor.replaceChildren(...runs.filter(run => run.text).map(run => {
            const span = document.createElement("span");
            for (const key of formats) {
                if (run[key]) span.classList.add("craft-run--" + key);
            }
            span.textContent = run.text;
            return span;
        }));
    };

    let saved;
    function remember() {
        const selection = getSelection();
        if (!selection.rangeCount) return;
        const range = selection.getRangeAt(0);
        if (!editor.contains(range.commonAncestorContainer)) return;
        const prefix = document.createRange();
        prefix.selectNodeContents(editor);
        prefix.setEnd(range.startContainer, range.startOffset);
        const start = prefix.toString().length;
        saved = [start, start + range.toString().length];
    }

    function restore(start, end) {
        editor.focus();
        const range = document.createRange();
        range.selectNodeContents(editor);
        let offset = 0;
        for (const span of editor.children) {
            const next = offset + span.textContent.length;
            if (start >= offset && start <= next) range.setStart(span.firstChild, start - offset);
            if (end >= offset && end <= next) range.setEnd(span.firstChild, end - offset);
            offset = next;
        }
        getSelection().removeAllRanges();
        getSelection().addRange(range);
    }

    function format(key) {
        if (!editor.isContentEditable) return;
        remember();
        if (!saved || saved[0] === saved[1]) return;
        const [start, end] = saved;
        const runs = readRuns(editor);
        const output = [];
        const selected = [];
        let offset = 0;
        for (const run of runs) {
            const left = Math.max(0, start - offset);
            const right = Math.min(run.text.length, end - offset);
            if (right <= left) output.push(run);
            else {
                if (left) output.push({ ...run, text: run.text.slice(0, left) });
                const part = { ...run, text: run.text.slice(left, right) };
                selected.push(part);
                output.push(part);
                if (right < run.text.length) output.push({ ...run, text: run.text.slice(right) });
            }
            offset += run.text.length;
        }
        for (const prop of formats) {
            if (key !== "clear" && prop !== key) continue;
            const value = key !== "clear" && !selected.every(run => run[prop]);
            for (const part of selected) part[prop] = value;
        }
        render(output);
        restore(start, end);
        notify();
    }

    function insert(text) {
        const selection = getSelection();
        if (!editor.isContentEditable || !selection.rangeCount) return;
        const range = selection.getRangeAt(0);
        if (!editor.contains(range.commonAncestorContainer)) return;
        range.deleteContents();
        const node = document.createTextNode(text);
        range.insertNode(node);
        selection.collapse(node, text.length);
        notify();
    }

    on(editor, "input", notify);
    on(editor, "blur", remember);
    on(editor, "drop", event => event.preventDefault());
    on(editor, "paste", event => {
        event.preventDefault();
        insert(event.clipboardData.getData("text/plain"));
    });
    on(editor, "beforeinput", event => {
        if (["insertParagraph", "insertLineBreak"].includes(event.inputType)) {
            event.preventDefault();
            insert("\n");
        } else if (event.inputType.startsWith("format")) {
            event.preventDefault();
            format(event.inputType.slice(6).toLowerCase());
        }
    });
    for (const button of root.querySelectorAll("[data-format]")) {
        on(button, "mousedown", event => event.preventDefault());
        on(button, "click", () => format(button.dataset.format));
    }
    return {
        render: runs => {
            accepted = runs;
            warning.hidden = true;
            saved = null;
            render(runs);
        },
        dispose: () => lifetime.abort()
    };
}
