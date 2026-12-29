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

export function attach(root, behavior, receiver) {
    const lifetime = new AbortController();
    const listen = (node, type, handler, capture = false) =>
        node.addEventListener(type, handler, { signal: lifetime.signal, capture });
    const report = open => {
        if (root.isConnected && !lifetime.signal.aborted) receiver.invokeMethodAsync("NotifyOpenAsync", open);
    };
    const controller = { dispose: () => lifetime.abort() };

    if (behavior === "tree") {
        listen(root, "focusin", event => {
            for (const item of root.children) item.tabIndex = item === event.target ? 0 : -1;
        });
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
