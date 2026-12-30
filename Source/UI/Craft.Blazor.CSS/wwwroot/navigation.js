function move(event, items, horizontal) {
    const index = items.indexOf(event.target);
    if (index < 0 || event.ctrlKey || event.altKey || event.metaKey) return;
    const rtl = horizontal && getComputedStyle(event.target).direction === "rtl";
    const next = horizontal ? (rtl ? "ArrowLeft" : "ArrowRight") : "ArrowDown";
    const back = horizontal ? (rtl ? "ArrowRight" : "ArrowLeft") : "ArrowUp";
    let target;
    switch (event.key) {
        case next: target = items[(index + 1) % items.length]; break;
        case back: target = items[(index + items.length - 1) % items.length]; break;
        case "Home": target = items[0]; break;
        case "End": target = items.at(-1); break;
        default:
            if (horizontal || event.key.length !== 1 || !event.key.trim()) return;
            target = [...items.slice(index + 1), ...items.slice(0, index + 1)].find(item =>
                item.textContent.trim().toLocaleLowerCase().startsWith(event.key.toLocaleLowerCase()));
    }
    if (!target) return;
    event.preventDefault();
    target.focus();
    if (horizontal) target.click();
}

function matchesShortcut(event, shortcut) {
    const keys = shortcut.toLowerCase().split("+");
    const key = keys.pop();
    const modifiers = new Set(keys);
    if (!modifiers.size || keys.some(k => !["control", "meta", "shift", "alt"].includes(k))) return false;
    return key === event.key.toLowerCase() && event.ctrlKey === modifiers.has("control")
        && event.metaKey === modifiers.has("meta") && event.shiftKey === modifiers.has("shift")
        && event.altKey === modifiers.has("alt");
}

function shortcuts(root, listen) {
    listen(document, "keydown", event => {
        if (event.defaultPrevented || event.repeat || event.isComposing || !root.isConnected) return;
        if (root.dataset.craftShortcuts !== "global" && !root.contains(event.target)) return;
        if (event.target.isContentEditable || event.target.closest("input, textarea, select, [role=textbox]")) return;
        const modal = event.target.closest("dialog[open]");
        for (const button of root.querySelectorAll("button:enabled[aria-keyshortcuts]")) {
            if (button.closest("[data-craft-shortcuts]") !== root || !button.getClientRects().length) continue;
            if (modal && !modal.contains(button) || button.closest("[inert], [aria-disabled=true]")) continue;
            if (!button.getAttribute("aria-keyshortcuts").split(/\s+/).some(key => matchesShortcut(event, key))) continue;
            event.preventDefault();
            button.click();
            return;
        }
    });
}

function palette(panel, listen) {
    const search = panel.querySelector("input[type=search]");
    const results = panel.querySelector(".craft-palette__results");
    const filter = () => {
        const term = search.value.trim().toLocaleLowerCase();
        for (const item of results.children) {
            const text = item.textContent + " " + (item.dataset.keywords ?? "");
            item.hidden = !text.toLocaleLowerCase().includes(term);
        }
        panel.querySelector("[role=status]").hidden = !!results.querySelector("button:not([hidden])");
    };
    listen(search, "input", filter);
    listen(panel, "beforetoggle", event => {
        if (event.newState !== "open") return;
        search.value = "";
        filter();
    });
    listen(panel, "keydown", event => {
        if (event.isComposing) return;
        const items = [...results.querySelectorAll("button:enabled:not([hidden])")];
        if (event.target === search) {
            if (event.key === "Enter") items[0]?.click();
            else if (event.key === "ArrowDown") items[0]?.focus();
            else if (event.key === "ArrowUp") items.at(-1)?.focus();
            else return;
            event.preventDefault();
        } else if (event.target === items[0] && event.key === "ArrowUp") {
            event.preventDefault();
            search.focus();
        } else move(event, items, false);
    });
}

function splitPanel(root, receiver, listen) {
    const layout = root.querySelector(":scope > .craft-split__layout");
    const handle = layout.querySelector(":scope > .craft-split__handle");
    const rtl = () => getComputedStyle(layout).direction === "rtl";
    const clamp = value => Math.min(+handle.ariaValueMax, Math.max(+handle.ariaValueMin, Math.round(value)));
    let drag;
    const preview = value => {
        layout.style.setProperty("--craft-first", value + "%");
        handle.ariaValueNow = String(value);
        handle.ariaValueText = value + "%";
    };
    const commit = value => {
        preview(value);
        receiver.invokeMethodAsync("ResizeAsync", value);
    };
    listen(handle, "keydown", event => {
        const step = (event.shiftKey ? 10 : 1) * (rtl() ? -1 : 1);
        const current = +handle.ariaValueNow;
        switch (event.key) {
            case "ArrowLeft": commit(clamp(current - step)); break;
            case "ArrowRight": commit(clamp(current + step)); break;
            case "Home": commit(+handle.ariaValueMin); break;
            case "End": commit(+handle.ariaValueMax); break;
            default: return;
        }
        event.preventDefault();
    });
    listen(handle, "pointerdown", event => {
        if (event.button !== 0 || drag) return;
        handle.setPointerCapture(event.pointerId);
        drag = { id: event.pointerId, start: event.clientX, size: +handle.ariaValueNow };
    });
    listen(handle, "pointermove", event => {
        if (drag?.id !== event.pointerId) return;
        const delta = (event.clientX - drag.start) * (rtl() ? -1 : 1);
        preview(clamp(drag.size + delta * 100 / layout.clientWidth));
    });
    listen(handle, "pointerup", event => {
        if (drag?.id !== event.pointerId) return;
        drag = null;
        commit(+handle.ariaValueNow);
    });
    listen(handle, "lostpointercapture", event => {
        if (drag?.id !== event.pointerId) return;
        preview(drag.size);
        drag = null;
    });
}

export function attach(root, behavior, receiver) {
    const lifetime = new AbortController();
    const listen = (node, type, handler, capture = false) =>
        node.addEventListener(type, handler, { signal: lifetime.signal, capture });
    const report = open => {
        if (root.isConnected && !lifetime.signal.aborted) receiver.invokeMethodAsync("NotifyOpenAsync", open);
    };
    const controller = { dispose: () => lifetime.abort() };

    if (behavior === "split") {
        splitPanel(root, receiver, listen);
    } else if (behavior === "calendar") {
        listen(root, "keydown", event => {
            const cell = event.target.closest("td");
            if (!cell || event.altKey || event.ctrlKey || event.metaKey) return;
            const forward = getComputedStyle(root).direction === "rtl" ? -1 : 1;
            const step = {
                ArrowLeft: -forward, ArrowRight: forward, ArrowUp: -7, ArrowDown: 7,
                Home: -cell.cellIndex, End: 6 - cell.cellIndex, PageUp: -1, PageDown: 1
            }[event.key];
            if (typeof step !== "number") return;
            event.preventDefault();
            receiver.invokeMethodAsync("NavigateAsync", step, event.key.startsWith("Page"));
        });
    } else if (behavior === "shortcuts") {
        shortcuts(root, listen);
    } else if (behavior === "tree") {
        listen(root, "keydown", event => {
            const item = event.target;
            const rows = [...root.children];
            const index = rows.indexOf(item);
            if (index < 0 || event.altKey || event.ctrlKey || event.metaKey) return;
            const expanded = item.getAttribute("aria-expanded");
            const rtl = getComputedStyle(root).direction === "rtl";
            const toggle = () => item.querySelector("[data-toggle]")?.click();
            switch (event.key) {
                case "Enter":
                case " ": item.click(); break;
                case rtl ? "ArrowLeft" : "ArrowRight":
                    if (expanded === "true") rows[index + 1]?.focus();
                    else toggle();
                    break;
                case rtl ? "ArrowRight" : "ArrowLeft":
                    if (expanded === "true") toggle();
                    else rows.slice(0, index).reverse().find(row =>
                        Number(row.ariaLevel) < Number(item.ariaLevel))?.focus();
                    break;
                default: return move(event, rows, false);
            }
            event.preventDefault();
        });
    } else if (behavior === "tabs") {
        const list = root.querySelector(":scope > [role=tablist]");
        listen(list, "keydown", event => move(event, [...list.querySelectorAll(":scope > button:enabled")], true));
    } else if (behavior === "tooltip") {
        const tip = root.querySelector('[role="tooltip"]');
        const place = () => {
            if (!tip.getClientRects().length) return;
            tip.style.translate = "";
            const bounds = tip.getBoundingClientRect();
            const offset = Math.max(8 - bounds.left, Math.min(0, document.documentElement.clientWidth - 8 - bounds.right));
            const trigger = root.getBoundingClientRect();
            const above = bounds.bottom > innerHeight && trigger.top > bounds.height;
            tip.style.translate = offset + "px " + (above ? -bounds.height - trigger.height : 0) + "px";
        };
        const show = () => {
            tip.hidden = false;
            place();
        };
        listen(window, "resize", place);
        for (const type of ["pointerenter", "focusin", "click"]) listen(root, type, show);
        listen(document, "keydown", event => {
            if (event.key !== "Escape" || tip.hidden || !root.matches(":hover, :focus-within")) return;
            event.preventDefault();
            event.stopPropagation();
            tip.hidden = true;
        }, true);
    } else if (behavior === "toast") {
        let previous;
        listen(root, "focusin", event => {
            if (!root.contains(event.relatedTarget)) previous = event.relatedTarget;
        });
        listen(root, "keydown", event => {
            if (event.key !== "Escape") return;
            event.preventDefault();
            event.stopPropagation();
            root.querySelector("[data-craft-dismiss]")?.click();
        });
        listen(root, "click", event => {
            if (event.target.closest("[data-craft-dismiss]") && previous?.isConnected) previous.focus();
        });
    } else if (behavior === "accordion") {
        listen(root, "toggle", () => report(root.open));
        controller.setOpen = open => root.open = open;
    } else {
        const trigger = root.querySelector(":scope > button");
        const panel = root.querySelector(":scope > dialog, :scope > [popover]");
        if (behavior === "palette") palette(panel, listen);
        const modal = panel instanceof HTMLDialogElement;
        const menu = behavior === "menu";
        const isOpen = () => modal ? panel.open : panel.matches(":popover-open");
        const items = () => [...panel.querySelectorAll(":scope > [role=menuitem]:enabled")];
        let previous;
        const change = (open, last = false) => {
            if (isOpen() === open) return;
            if (open) {
                previous = document.activeElement;
                if (modal) panel.showModal();
                else panel.showPopover({ source: trigger });
                if (menu) items().at(last ? -1 : 0)?.focus();
                else if (!modal) panel.querySelector("[autofocus], button:enabled, a[href], input:enabled")?.focus();
            } else if (modal) panel.close();
            else panel.hidePopover();
        };
        controller.setOpen = change;
        listen(panel, "toggle", () => {
            const open = isOpen();
            trigger.setAttribute("aria-expanded", String(open));
            if (!open && (document.activeElement === document.body || panel.contains(document.activeElement)))
                (previous?.isConnected && previous !== document.body ? previous : trigger).focus();
            report(open);
        });
        listen(trigger, "click", () => change(!isOpen()));
        listen(panel, "click", event => {
            const action = event.target.closest("[data-craft-dismiss], [role=menuitem]");
            if (action?.closest("dialog, [popover]") !== panel) return;
            change(false);
            trigger.focus();
        });
        if (menu) {
            listen(trigger, "keydown", event => {
                if (!["ArrowDown", "ArrowUp"].includes(event.key)) return;
                event.preventDefault();
                change(true, event.key === "ArrowUp");
            });
            listen(panel, "keydown", event => {
                if (event.key === "Tab") {
                    change(false);
                    trigger.focus();
                } else move(event, items(), false);
            });
        }
    }
    root.dataset.craftReady = "true";
    return controller;
}
