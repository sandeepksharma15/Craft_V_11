export function tokens() {
    const sheet = Array.from(document.styleSheets).find(item =>
        item.href && new URL(item.href).pathname.endsWith("/Craft.CSS/craft.css"));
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
    if (sheet) visit(sheet.cssRules);
    return result;
}
