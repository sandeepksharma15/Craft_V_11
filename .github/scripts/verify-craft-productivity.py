"""Verify productivity controls in a published Craft.CSS.Showcase with Python Playwright and optional axe-core."""

import argparse
import os
from pathlib import Path
from runpy import run_path

from playwright.sync_api import expect, sync_playwright

audit = run_path(str(Path(__file__).with_name("verify-craft-grid.py")))["audit"]


def verify(page, origin, axe):
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))

    def visit(path):
        page.goto(origin.rstrip("/") + "/" + path)
        page.locator("[data-ready=true]").wait_for()
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), path
        audit(page, axe, path)

    def click(label):
        page.get_by_role("button", name=label, exact=True).click()

    visit("productivity")
    click("Check briefing")
    expect(page.locator(".validation-errors")).to_contain_text("Choose at least one guide.")
    code = page.get_by_label("Trip code")
    code.fill("bad")
    code.press("Tab")
    expect(page.locator(".craft-error").first).to_contain_text("must match")
    code.fill("AL1024")
    code.press("Tab")
    expect(code).to_have_value("AL-1024")
    page.get_by_label("Departure").fill("2027-04-05T09:30")
    search = page.get_by_label("Search Guides")
    search.fill("maya")
    page.get_by_label("Maya Rao").check()
    search.fill("alex")
    page.get_by_label("Alex Chen").check()
    expect(page.get_by_text("2 selected", exact=True)).to_be_visible()
    search.press("Alt+p")
    expect(page.get_by_text("Briefing preview", exact=True)).to_have_count(0)
    click("Check briefing")
    expect(page.get_by_text("Briefing valid.")).to_be_visible()
    expect(page.get_by_text("Maya Rao, Alex Chen")).to_be_visible()
    notes = page.get_by_role("textbox", name="Briefing notes")
    notes.fill("x" * 30000)
    expect(page.get_by_text("The formatted note is too large.", exact=False)).to_be_visible()
    expect(notes).to_have_text("Meet at the north gate.")
    notes.fill("North gate")
    notes.press("Control+a")
    click("Bold")
    preview = page.locator(".craft-rich-text:not([contenteditable])")
    expect(preview.locator(".craft-run--bold")).to_have_text("North gate")
    click("Italic")
    expect(preview.locator(".craft-run--bold.craft-run--italic")).to_have_text("North gate")
    click("Clear formatting")
    expect(preview.locator(".craft-run--bold")).to_have_count(0)
    page.get_by_role("button", name="Toggle preview").focus()
    page.keyboard.press("Control+k")
    dialog = page.get_by_role("dialog")
    expect(dialog).to_be_visible()
    command = page.get_by_label("Search commands")
    expect(command).to_be_focused()
    command.fill("unknown")
    expect(dialog.get_by_role("status")).to_be_visible()
    command.fill("water")
    command.press("ArrowDown")
    expect(dialog.get_by_role("button", name="Add safety reminder")).to_be_focused()
    page.keyboard.press("Enter")
    expect(dialog).to_be_hidden()
    expect(preview).to_contain_text("Bring water")
    page.keyboard.press("Alt+p")
    expect(preview).to_have_count(0)
    click("Commands")
    expect(command).to_have_value("")
    audit(page, axe, "command palette")
    page.keyboard.press("Escape")
    expect(page.get_by_role("button", name="Commands")).to_be_focused()
    upload = page.get_by_label("Test attachment")
    upload.set_input_files({"name": "large.txt", "mimeType": "text/plain", "buffer": b"a" * 2097153})
    expect(page.get_by_text("Choose one file up to 2097152 bytes.")).to_be_visible()
    upload.set_input_files({"name": "map.txt", "mimeType": "text/plain", "buffer": b"trail" * 25000})
    click("Upload")
    expect(page.get_by_text("Uploaded map.txt (125000 bytes).")).to_be_visible()
    click("Clear selection")
    expect(page.get_by_text("0 selected", exact=True)).to_be_visible()
    page.set_viewport_size({"width": 360, "height": 800})
    visit("productivity")
    click("Dark theme")
    page.locator("[data-craft-theme=dark]").wait_for()
    audit(page, axe, "productivity dark")
    assert not errors, errors
    print("Productivity interaction checks passed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origin")
    parser.add_argument("--axe")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        try:
            page = browser.new_page(viewport={"width": 1280, "height": 840})
            page.set_default_timeout(15000)
            verify(page, args.origin, args.axe)
        finally:
            browser.close()
