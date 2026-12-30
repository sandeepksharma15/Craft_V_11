"""Exercise layout previews, source copying and standalone Blazor layout examples."""

import argparse
import os
from pathlib import Path
from runpy import run_path

from playwright.sync_api import expect, sync_playwright

audit = run_path(str(Path(__file__).with_name("verify-craft-grid.py")))["audit"]
source = Path(__file__).resolve().parents[2] / "Samples/Craft.CSS.Showcase/Layouts"


def verify(page, origin, axe):
    page.set_default_timeout(15000)
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.context.grant_permissions(["clipboard-write", "clipboard-read"])
    page.goto(origin.rstrip("/") + "/layouts")
    page.locator("[data-ready=true]").wait_for()
    for name in ("Workbench", "Review", "Reader"):
        page.set_viewport_size({"width": 1440, "height": 920})
        page.get_by_role("button", name=name, exact=True).click()
        frame = page.frame_locator(f'iframe[title="{name} layout preview"]')
        expect(frame.get_by_text("Checks pending")).to_be_visible()
        page.get_by_role("button", name="Copy layout").click()
        expect(page.get_by_text("Copied", exact=True)).to_be_visible()
        copied = page.evaluate("navigator.clipboard.readText()")
        assert copied.replace("\r\n", "\n") == (source / f"{name}.razor").read_text()
        assert page.locator("pre code").nth(4).text_content().endswith((source / "Briefing.razor").read_text())
        frame.get_by_label("Route map saved").check()
        frame.get_by_label("Radio checked").check()
        expect(frame.get_by_text("Ready to depart")).to_be_visible()
        if name == "Workbench":
            frame.get_by_role("button", name="Tools").click()
            expect(frame.get_by_role("navigation")).to_be_hidden()
            frame.get_by_role("button", name="Dark").click()
            expect(frame.get_by_role("button", name="Light")).to_be_visible()
        elif name == "Review":
            frame.get_by_label("Next actions").fill("Inspect bridge")
            frame.get_by_role("separator").press("ArrowRight")
            expect(frame.get_by_role("separator")).to_have_attribute("aria-valuenow", "61")
        else:
            large = frame.get_by_role("button", name="Large text")
            large.click()
            expect(large).to_have_attribute("aria-pressed", "true")
        page.set_viewport_size({"width": 360, "height": 800})
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        assert frame.locator("html").evaluate("root => root.scrollWidth <= root.clientWidth")
        audit(page, axe, name + " guide")
        preview = page.get_by_role("link", name="Open full preview in a new tab")
        with page.expect_popup() as tab:
            preview.click()
        example = tab.value
        expect(example.get_by_text("Checks pending")).to_be_visible()
        audit(example, axe, name + " preview")
        example.close()
    assert not errors, errors
    print("Layout guide checks passed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origin")
    parser.add_argument("--axe")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        verify(browser.new_page(), args.origin, args.axe)
        browser.close()
