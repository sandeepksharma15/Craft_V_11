"""Exercise a running Craft.CSS showcase with Playwright and an optional local axe-core script."""

import argparse
import os
from playwright.sync_api import expect, sync_playwright


def audit(page, axe, state):
    if not axe:
        return
    if not page.evaluate("typeof axe !== 'undefined'"):
        page.add_script_tag(path=axe)
    findings = page.evaluate("""async () => {
        const result = await axe.run(document);
        return result.violations.map(rule => [rule.id, rule.nodes.map(node => node.target)]);
    }""")
    assert not findings, (state, findings)
    print(state, "passed axe-core")


def verify(page, origin, axe):
    page.goto(origin.rstrip("/") + "/grid")
    rows = page.locator(".craft-grid-row")
    expect(rows).to_have_count(5)
    expect(page.locator(".craft-data-grid")).to_have_css("container-type", "inline-size")
    expect(page.locator(".options[data-ready=true]")).to_be_attached()
    audit(page, axe, "table")
    rows.first.get_by_text("Details").click()
    expect(page.get_by_text("Administrator · Manage accounts and security")).to_be_visible()
    rows.first.locator("input").check()
    expect(page.get_by_text("1 selected")).to_be_visible()
    page.get_by_text("Next", exact=True).click()
    expect(rows).to_have_count(2)
    search = page.get_by_label("Search Team roles")
    search.fill("Platform")
    search.press("Tab")
    expect(rows).to_have_count(1)
    page.get_by_label("Narrow container").check()
    expect(rows.first).to_have_css("display", "grid")
    expect(rows.first.locator(".craft-grid-table-only")).to_be_hidden()
    expect(rows.first.locator("input")).to_be_checked()
    page.set_viewport_size({"width": 360, "height": 800})
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    audit(page, axe, "cards")
    page.get_by_label("Permissions column").uncheck()
    expect(rows.first.locator(".craft-grid-table-only")).to_have_count(0)
    page.set_viewport_size({"width": 1280, "height": 840})
    page.get_by_label("Narrow container").uncheck()
    rows.first.get_by_text("Edit").click()
    expect(rows.first).to_contain_text("Paused")
    page.get_by_label("Audit log").check()
    expect(rows).to_have_count(25)
    page.locator("select").select_option("100")
    expect(rows).to_have_count(100)
    page.get_by_label("Virtual rows").check()
    page.wait_for_function("() => document.querySelectorAll('.craft-grid-row').length < 100")
    expect(rows.first).to_be_visible()
    page.locator(".craft-grid-scroll").evaluate("node => node.scrollTop = node.scrollHeight")
    expect(rows.last).to_contain_text("Operator 3")
    page.get_by_text("Next", exact=True).click()
    expect(page.get_by_text("101–200 of 480")).to_be_visible()
    print("Grid interaction checks passed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origin")
    parser.add_argument("--axe", help="Local axe.min.js")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        try:
            verify(browser.new_page(viewport={"width": 1280, "height": 840}), args.origin, args.axe)
        finally:
            browser.close()
