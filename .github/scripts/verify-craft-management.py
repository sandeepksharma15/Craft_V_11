"""Verify grid management in a published Craft.CSS.Showcase with Python Playwright and optional axe-core."""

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

    visit("management")
    rows = page.locator(".craft-grid-scroll").first.locator(".craft-grid-row")
    expect(rows).to_have_count(5)
    click("Edit Headlamps")
    page.get_by_label("Units available").fill("-1")
    click("Save")
    expect(page.locator(".craft-error")).to_be_visible()
    click("Cancel")
    expect(page.locator(".craft-grid-summary")).to_contain_text("40 units")
    click("Edit Headlamps")
    page.get_by_label("Units available").fill("22")
    click("Save")
    expect(page.locator(".craft-grid-summary")).to_contain_text("50 units")
    page.get_by_role("checkbox", name="Select Headlamps").check()
    click("Next")
    page.get_by_role("checkbox", name="Select Rain covers").check()
    click("Mark checked (2)")
    expect(page.get_by_text("Checked 2 supplies.")).to_be_visible()
    click("Previous")
    expect(rows.first).to_contain_text("Checked")
    page.get_by_label("Group by").select_option("Depot")
    groups = page.locator(".craft-grid-group")
    expect(groups).to_have_count(2)
    expect(groups.first).to_contain_text("32 units")
    groups.first.get_by_role("button").click()
    expect(rows).to_have_count(2)
    page.get_by_label("Group by").select_option("")
    page.get_by_text("View settings", exact=True).click()
    click("Move Depot earlier")
    page.get_by_label("Width of Depot").press("End")
    page.get_by_label("Freeze leading columns").select_option("1")
    click("Save view")
    expect(page.get_by_text("View saved in this browser.")).to_be_visible()
    page.reload()
    page.locator("[data-ready=true]").wait_for()
    header = page.locator("th[data-frozen]").first
    expect(header).to_contain_text("Depot")
    assert round(header.bounding_box()["width"]) == 600
    scroll = page.locator(".craft-grid-scroll").first
    scroll.evaluate("node => node.scrollLeft = node.scrollWidth")
    assert abs(header.bounding_box()["x"] - scroll.bounding_box()["x"]) < 2
    audit(page, axe, "saved layout")
    log = page.locator(".craft-grid-scroll").last
    records = log.locator(".craft-grid-row")
    expect(records.first).to_be_visible()
    assert records.count() < 100
    log.evaluate("node => node.scrollTop = node.scrollHeight")
    expect(records.last).to_contain_text("10000")
    assert records.count() < 100
    page.set_viewport_size({"width": 360, "height": 800})
    visit("management")
    expect(rows.first.locator("td[data-frozen]")).to_have_css("position", "static")
    click("Edit Headlamps")
    expect(page.get_by_label("Supply name")).to_be_visible()
    audit(page, axe, "card editor")
    assert not errors, errors
    print("Management interaction checks passed")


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
