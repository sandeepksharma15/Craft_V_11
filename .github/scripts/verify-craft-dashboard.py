"""Verify dashboard charts and numeric input in a published Craft.CSS.Showcase with Python Playwright and optional axe-core."""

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

    visit("dashboard")
    expect(page.locator(".craft-kpi").first).to_contain_text("189")
    chart = page.locator(".craft-chart").first
    expect(chart.locator("polygon")).to_have_count(1)
    click("Line")
    expect(chart.locator("polygon")).to_have_count(0)
    click("Bar")
    expect(chart.locator("rect")).to_have_count(7)
    chart.get_by_role("button").first.press("Enter")
    expect(page.get_by_text("Mon · $400.00")).to_be_visible()
    page.get_by_label("Reporting period").select_option("previous")
    expect(page.get_by_text("Mon · $325.00")).to_be_visible()
    expect(page.get_by_role("meter")).to_have_attribute("aria-valuetext", "55%")
    chart.get_by_text("View data").click()
    expect(chart.get_by_role("row")).to_have_count(7)
    click("Collapse Daily bookings")
    expect(chart).to_be_hidden()
    click("Expand Daily bookings")
    expect(chart).to_be_visible()
    amount = page.get_by_label("Weekly budget in USD")
    expect(amount).to_have_css("text-align", "right")
    amount.select_text()
    amount.press_sequentially("12345")
    expect(amount).to_have_value("123.45")
    amount.press("Backspace")
    expect(amount).to_have_value("12.34")
    amount.press_sequentially("56")
    expect(amount).to_have_value("1,234.56")
    click("Apply budget")
    expect(page.get_by_text("Budget $1,234.56")).to_be_visible()
    amount.select_text()
    amount.press("0")
    click("Apply budget")
    expect(page.locator(".craft-error")).to_contain_text("Enter a budget")
    expect(page.get_by_text("Budget $1,234.56")).to_be_visible()
    page.get_by_text("More numeric masks").click()
    units = page.get_by_label("Whole units")
    units.press_sequentially("1234")
    expect(units).to_have_value("1,234")
    distance = page.get_by_label("Distance in km")
    distance.press_sequentially("-1234")
    expect(distance).to_have_value("-1.234")
    standard = page.get_by_label("Standard decimal entry")
    standard.fill("1024.5")
    standard.press("Tab")
    expect(standard).to_have_value("1,024.50")
    audit(page, axe, "dashboard masks and validation")
    page.set_viewport_size({"width": 360, "height": 800})
    visit("dashboard")
    grid = page.locator(".craft-widget-grid")
    assert grid.evaluate("node => getComputedStyle(node).gridTemplateColumns.split(' ').length") == 1
    click("Dark theme")
    page.locator("[data-craft-theme=dark]").wait_for()
    audit(page, axe, "dashboard dark")
    assert not errors, errors
    print("Dashboard interaction checks passed")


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
