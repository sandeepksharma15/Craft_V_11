"""Run against a published Craft.CSS.Showcase with Python Playwright and optional axe-core."""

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

    visit("enterprise")
    click("Edit walk")
    page.get_by_label("Route name").fill("Discard me")
    click("Cancel")
    expect(page.get_by_text("Changes discarded.")).to_be_visible()
    expect(page.get_by_text("Discard me")).to_have_count(0)
    click("+ New walk")
    click("Review")
    expect(page.locator(".craft-error").first).to_be_visible()
    audit(page, axe, "validation")
    page.get_by_label("Route name").fill("Maple Hill")
    page.locator("form").get_by_label("Guide", exact=True).fill("Kai")
    click("Review")
    click("Save walk")
    expect(page.get_by_text("Saved Maple Hill.")).to_be_visible()
    click("Edit walk")
    click("Delete")
    click("Back")
    click("Delete")
    click("Confirm deletion")
    expect(page.get_by_text("Walk removed.")).to_be_visible()
    click("Dark theme")
    page.locator("[data-craft-theme=dark]").wait_for()
    audit(page, axe, "dark")
    page.set_viewport_size({"width": 360, "height": 800})
    visit("enterprise")
    click("North Ridge")
    expect(page.locator(".craft-master-detail__detail")).to_be_focused()
    visit("forms")
    click("Check registration")
    expect(page.locator(".craft-error")).to_have_text("Enter your name.")
    page.get_by_label("Full name").fill("Kai")
    click("Check registration")
    expect(page.get_by_text("Registration valid.")).to_be_visible()
    visit("navigation")
    page.get_by_role("tab", name="Overview").press("ArrowRight")
    expect(page.get_by_text("Bring waterproof shoes.")).to_be_visible()
    click("Safety briefing")
    click("Meeting point")
    expect(page.get_by_text("North gate")).to_be_visible()
    page.keyboard.press("Escape")
    expect(page.get_by_text("North gate")).to_be_hidden()
    expect(page.locator("dialog[open]")).to_be_visible()
    page.keyboard.press("Escape")
    expect(page.get_by_role("button", name="Safety briefing")).to_be_focused()
    visit("blazor")
    click("Save walk")
    expect(page.get_by_role("status")).to_have_text("Cedar Valley")
    visit("studio.html")
    page.get_by_text("Right to left").click()
    page.locator("[dir=rtl]").wait_for()
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    audit(page, axe, "RTL")
    assert not errors, errors
    print("Enterprise interaction checks passed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origin")
    parser.add_argument("--axe")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        try:
            page = browser.new_page(viewport={"width": 1280, "height": 840})
            page.set_default_timeout(6000)
            verify(page, args.origin, args.axe)
        finally:
            browser.close()
