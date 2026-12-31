"""Exercise native layouts and validation on three engines. Update snapshots only after review."""
import argparse
import os
from pathlib import Path
from runpy import run_path

from PIL import Image, ImageChops, ImageStat
from playwright.sync_api import sync_playwright, expect

audit = run_path(str(Path(__file__).with_name("verify-craft-grid.py")))["audit"]
baselines = Path(__file__).with_name("visual")
output = Path("artifacts/rendering")
parser = argparse.ArgumentParser()
parser.add_argument("origin")
parser.add_argument("--axe", required=True)
parser.add_argument("--update", action="store_true")
parser.add_argument("--engines", nargs="+", default=["chromium", "firefox", "webkit"])
args = parser.parse_args()
output.mkdir(parents=True, exist_ok=True)


def capture(page, target, name):
    path = output / f"{engine}-{name}.png"
    # Local machines and Linux runners resolve system-ui differently.
    style = page.add_style_tag(content="""
        .craft, .craft * { --craft-font-family: "Liberation Sans", "DejaVu Sans", sans-serif !important; }
    """)
    try:
        page.evaluate("document.fonts.ready")
        target.screenshot(path=path, animations="disabled")
    finally:
        style.evaluate("node => node.remove()")
    if engine != "chromium":
        return
    reference = baselines / (name + ".png")
    # Compare coarse colour and structure across machines with different font rasterizers.
    with Image.open(path) as source:
        size = source.size
        current = source.convert("RGB").resize((128, 96), Image.Resampling.BOX)
    if args.update:
        baselines.mkdir(exist_ok=True)
        current.save(reference)
        reference.with_suffix(".txt").write_text(f"{size[0]} {size[1]}\n")
        return
    expected = tuple(map(int, reference.with_suffix(".txt").read_text().split()))
    assert all(abs(x - y) <= max(4, y * .05) for x, y in zip(size, expected)), (name, size, expected)
    with Image.open(reference) as prior:
        difference = ImageChops.difference(current, prior)
    deviation = max(ImageStat.Stat(difference).mean)
    print(engine, name, size, "mean pixel difference", round(deviation, 2), flush=True)
    assert deviation < 6, (name, deviation)


with sync_playwright() as playwright:
    for engine in args.engines:
        print("Checking", engine, flush=True)
        browser = getattr(playwright, engine).launch(
            executable_path=os.getenv("CHROMIUM_PATH") if engine == "chromium" else None)
        page = browser.new_page(viewport={"width": 1280, "height": 900}, reduced_motion="reduce")
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        page.goto(args.origin + "/starters")
        starter = page.locator(".starter[data-ready=true]")
        starter.wait_for()
        page.get_by_role("button", name="Dark theme").click()
        expect(page.get_by_role("button", name="Light theme")).to_be_visible()
        capture(page, starter, "dashboard-dark")
        page.set_viewport_size({"width": 320, "height": 800})
        page.get_by_role("button", name="Focus", exact=True).click()
        expect(starter).to_have_attribute("data-layout", "Focus")
        page.get_by_role("button", name="Create request").click()
        expect(page.get_by_role("textbox", name="Subject")).to_be_focused()
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        capture(page, starter, "focus-narrow")
        page.set_viewport_size({"width": 1280, "height": 900})
        page.goto(args.origin + "/shell")
        shell = page.locator(".workbench[data-ready=true]")
        shell.wait_for()
        page.get_by_role("button", name="العربية").click()
        expect(shell).to_have_attribute("dir", "rtl")
        capture(page, shell, "rtl")
        page.get_by_role("button", name="English").click()
        page.get_by_role("button", name="View work orders").click()
        expect(page.get_by_role("button", name="New work order")).to_be_visible()
        capture(page, shell, "orders")
        page.locator("#wb-nav").get_by_text("Inventory", exact=True).click()
        page.get_by_role("button", name="New Category").click()
        page.get_by_role("button", name="Save", exact=True).press("Enter")
        field = page.get_by_role("textbox", name="Name", exact=True)
        expect(field).to_be_focused()
        expect(field).to_have_accessible_description("Name is required.")
        audit(page, args.axe, engine + " field error")
        assert not errors, errors
        browser.close()
