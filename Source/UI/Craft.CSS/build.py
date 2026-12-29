"""Assemble the standalone CSS files and check that generated assets are current."""

import argparse
import re
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parent
PUBLIC = ROOT / "wwwroot"
LAYERS = "tokens foundations layouts components patterns utilities configuration".split()
ORDER = "@layer " + ", ".join("craft." + layer for layer in LAYERS) + ";\n\n"


def palette():
    hues = dict(red=25, orange=55, amber=80, yellow=100, lime=125, green=145, emerald=165, teal=185,
                cyan=205, sky=225, blue=255, indigo=275, violet=295, purple=310, pink=345, rose=10)
    stops = [50, *range(100, 1000, 100), 950]
    lines = ["@layer craft.tokens {", "    :root {"]
    for name, hue in hues.items():
        for i, stop in enumerate(stops):
            chroma = min(i + 1, 11 - i) * .025
            lines.append(f"        --craft-{name}-{stop}: oklch({98 - i * 7.5:g}% {chroma:.3f} {hue});")
    for i in range(1, 13):
        lines.append(f"        --craft-space-{i}: calc({i} * var(--craft-space-unit));")
    for size, scale in zip("2xs xs md xl 2xl 3xl 4xl 5xl 6xl".split(), [.6875, .75, 1, 1.25, 1.5, 1.875, 2.25, 3, 3.75]):
        lines.append(f"        --craft-text-{size}: calc(var(--craft-font-size-base) * {scale});")
    return "\n".join(lines + ["    }", "}", ""])


def config(values):
    lines = ["@layer craft.configuration {", "    :root {"]
    lines.extend(f"        /* {name}: {value}; */" for name, value in values.items())
    return "\n".join(lines + ["    }", "}", ""])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--dist", type=Path)
    parser.add_argument("--config", type=Path)
    args = parser.parse_args()
    parts = {layer: "\n".join(path.read_text() for path in sorted((ROOT / "src" / layer).glob("*.css")))
             for layer in LAYERS}
    basic = dict(re.findall(r"(--craft-[\w-]+): ([^;]+);", parts["tokens"]))
    extra = palette()
    advanced = dict(re.findall(r"(--craft-[\w-]+): ([^;]+);", extra))
    parts["tokens"] += extra
    css = ORDER + "\n".join(parts.values()).rstrip() + "\n"
    for match in re.finditer(r"var\((--craft-[\w-]+), ", css):
        name = match[1]
        depth = 1
        for end in range(match.end(), len(css)):
            depth += (css[end] == "(") - (css[end] == ")")
            if not depth:
                break
        if name not in basic and name not in advanced:
            advanced[name] = css[match.end():end]
    files = {"craft.css": css, "craft.config.css": config(basic), "craft.config.advanced.css": config(advanced)}
    for name, text in files.items():
        target = PUBLIC / name
        if args.check:
            if not target.exists() or text != target.read_text():
                raise SystemExit(f"Regenerate {name} with build.py")
        else:
            target.write_text(text)
    if args.dist:
        args.dist.mkdir(parents=True, exist_ok=True)
        files.update({f"craft.{name}.css": ORDER + text for name, text in parts.items() if text})
        if args.config:
            files["craft.custom.css"] = css + args.config.read_text()
        with ZipFile(args.dist / "Craft.CSS.zip", "w", ZIP_DEFLATED) as archive:
            for name, text in files.items():
                archive.writestr(name, text)
    print(f"Verified {len(basic) + len(advanced)} Craft.CSS tokens")


if __name__ == "__main__":
    main()
