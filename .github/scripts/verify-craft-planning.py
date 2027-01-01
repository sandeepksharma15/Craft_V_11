"""Verify planning components in a published Craft.CSS.Showcase with Python Playwright and optional axe-core."""

import argparse
import os
import re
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

    visit("planning")
    handle = page.get_by_role("separator")
    handle.press("ArrowRight")
    expect(handle).to_have_attribute("aria-valuenow", "56")
    handle.press("Home")
    expect(handle).to_have_attribute("aria-valuenow", "40")
    box = handle.bounding_box()
    page.mouse.move(box["x"] + 10, box["y"] + 40)
    page.mouse.down()
    page.mouse.move(box["x"] + 350, box["y"] + 40, steps=6)
    page.mouse.up()
    expect(handle).to_have_attribute("aria-valuenow", "60")
    click("Reset panel size")
    expect(handle).to_have_attribute("aria-valuenow", "55")
    day = page.locator(".craft-calendar td button")
    day.nth(14).press("ArrowRight")
    expect(day.nth(15)).to_be_focused()
    # Focus may stay on day 16 while the server is still switching months.
    month = page.locator(".craft-calendar__nav strong")
    original = month.inner_text()
    start = page.get_by_label("Start date")
    prefix = start.input_value()[:-2]
    day.nth(15).press("PageDown")
    expect(month).not_to_have_text(original)
    expect(day.nth(15)).to_be_focused()
    day.nth(15).press("PageUp")
    expect(month).to_have_text(original)
    expect(day.nth(15)).to_be_focused()
    day.nth(15).press("Enter")
    expect(day.nth(15)).to_have_attribute("aria-pressed", "true")
    title = page.get_by_label("Event title")
    end = page.get_by_label("End date")
    expect(start).to_have_value(prefix + "16")
    title.fill("Clear debris")
    end.fill(prefix + "15")
    click("Save event")
    expect(page.locator(".craft-error")).to_contain_text("End date must")
    end.fill(prefix + "19")
    click("Save event")
    expect(page.get_by_text("Dates overlap with Survey north ridge")).to_be_visible()
    end.fill(prefix + "17")
    click("Save event")
    expect(page.get_by_text("Saved Clear debris.")).to_be_visible()
    expect(day.nth(16)).to_have_accessible_name(re.compile("Clear debris"))
    click("Clear debris")
    expect(title).to_have_value("Clear debris")
    title.fill("Check maps")
    click("Save event")
    expect(page.get_by_text("Saved Check maps.")).to_be_visible()
    move = page.get_by_label("Move Check maps")
    move.select_option("active")
    expect(page.get_by_text("Check maps moved to In progress.")).to_be_visible()
    expect(move).to_be_focused()
    expect(page.get_by_label("Move Prepare campsite").locator("option[value=active]")).to_be_disabled()
    card = page.locator(".craft-drag-item").filter(has_text="Check maps")
    target = page.locator(".craft-drop-zone").filter(has=page.locator("section[aria-label=Complete]"))
    card.drag_to(target)
    expect(target.get_by_label("Move Check maps")).to_have_value("done")
    click("Check maps")
    click("Delete")
    click("Confirm deletion")
    expect(move).to_have_count(0)
    expect(page.get_by_text("Removed Check maps.")).to_be_visible()
    audit(page, axe, "updated schedule")
    page.set_viewport_size({"width": 360, "height": 800})
    visit("planning")
    expect(handle).to_be_hidden()
    page.get_by_label("Move Prepare campsite").select_option("done")
    expect(page.get_by_text("Prepare campsite moved to Complete.")).to_be_visible()
    click("Dark theme")
    page.locator("[data-craft-theme=dark]").wait_for()
    audit(page, axe, "planning dark")
    assert not errors, errors
    print("Planning interaction checks passed")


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
