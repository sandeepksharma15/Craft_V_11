export async function tokens() {
    const sheet = Array.from(document.styleSheets).find(item =>
        item.href && new URL(item.href).pathname.endsWith("/Craft.CSS/craft.css"));
    if (!sheet || new URL(sheet.href).origin !== location.origin) return {};

    const result = {};
    function visit(rules) {
        for (const rule of rules) {
            if (rule.cssRules) visit(rule.cssRules);
            if (rule.selectorText !== ":root") continue;
            for (const key of rule.style) {
                if (key.startsWith("--craft-")) result[key] = rule.style.getPropertyValue(key).trim();
            }
        }
    }
    visit(sheet.cssRules);

    // The generated advanced list also includes component fallbacks declared inside var().
    const response = await fetch(new URL("craft.config.advanced.css", sheet.href));
    if (response.ok) {
        const advanced = await response.text();
        for (const [, name, value] of advanced.matchAll(/(--craft-[\w-]+): ([^;]+);/g)) {
            result[name] ??= value;
        }
    }
    return result;
}
