"""Exercise a running Craft.CSS showcase with Playwright and an optional local axe-core script."""

import argparse
import os
from zipfile import ZipFile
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


def verify_tools(page, rows, axe):
    def button(text):
        return page.get_by_role("button", name=text, exact=True)

    def download(format_name):
        page.get_by_label("File format").select_option(format_name)
        with page.expect_download(timeout=8000) as transfer:
            button("Export " + format_name.upper()).click()
        return transfer.value.path()

    page.get_by_text("View settings").click()
    settings = page.locator(".craft-grid-settings").first
    expect(settings.get_by_label("Role", exact=True)).to_be_disabled()
    settings.get_by_label("Team", exact=True).uncheck()
    expect(page.get_by_label("Filter Team")).to_have_count(0)
    page.get_by_label("Rows per page").select_option("10")
    page.locator("thead button").first.click()
    button("Save view").click()
    expect(page.get_by_text("View saved in this browser.")).to_be_visible()
    page.reload()
    expect(page.locator(".options[data-ready=true]")).to_be_attached()
    expect(page.get_by_label("Filter Team")).to_have_count(0)
    expect(rows).to_have_count(7)
    expect(page.locator("th[aria-sort]")).to_have_attribute("aria-sort", "ascending")
    data = download("Csv").read_text(encoding="utf-8-sig").splitlines()
    assert len(data) == 8 and data[0] == '"Role","Status"', data
    page.get_by_text("View settings").click()
    button("Reset view").click()
    expect(rows).to_have_count(5)
    page.get_by_text("Advanced filters").click()
    editor = page.locator(".craft-grid-settings").last
    editor.get_by_label("Field").select_option("Active")
    editor.get_by_role("combobox", name="Value", exact=True).select_option("False")
    button("Add filter").click()
    expect(rows).to_have_count(1)
    editor.get_by_label("Field").select_option("Team")
    editor.get_by_role("textbox", name="Value", exact=True).fill("Content")
    button("Add filter").click()
    expect(rows).to_have_count(0)
    editor.get_by_label("Match any").check()
    expect(rows).to_have_count(3)
    audit(page, axe, "filter editor")
    button("Clear filters").click()
    expect(rows).to_have_count(5)
    page.get_by_label("Export rows").select_option("Page")
    assert len(download("Csv").read_text(encoding="utf-8-sig").splitlines()) == 6
    rows.first.locator("input").check()
    page.get_by_label("Export rows").select_option("Selected")
    with ZipFile(download("Excel")) as book:
        sheet = book.read("xl/worksheets/sheet1.xml")
        assert b"Administrator" in sheet and b"Auditor" not in sheet and b"Inspect" not in sheet
    pdf = download("Pdf").read_bytes()
    assert pdf.startswith(b"%PDF") and b"%%EOF" in pdf
    print("Saved views, advanced filters, CSV, Excel and PDF passed")
    page.reload()
    expect(page.locator(".options[data-ready=true]")).to_be_attached()


def verify(page, origin, axe):
    page.goto(origin.rstrip("/") + "/grid")
    rows = page.locator(".craft-grid-row")
    expect(rows).to_have_count(5)
    expect(page.locator(".craft-data-grid")).to_have_css("container-type", "inline-size")
    expect(page.locator(".options[data-ready=true]")).to_be_attached()
    audit(page, axe, "table")
    verify_tools(page, rows, axe)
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
    page.get_by_label("Rows per page").select_option("100")
    expect(rows).to_have_count(100)
    page.get_by_label("Virtual rows").check()
    page.wait_for_function("() => document.querySelectorAll('.craft-grid-row').length < 100")
    expect(rows.first).to_be_visible()
    page.locator(".craft-grid-scroll").evaluate("node => node.scrollTop = node.scrollHeight")
    expect(rows.last).to_contain_text("Operator 3")
    page.get_by_text("Next", exact=True).click()
    expect(page.get_by_text("101–200 of 480")).to_be_visible()
    with page.expect_download() as transfer:
        page.get_by_role("button", name="Export CSV").click()
    records = transfer.value.path().read_text(encoding="utf-8-sig").splitlines()
    assert len(records) == 481
    expect(page.get_by_text("101–200 of 480")).to_be_visible()
    page.get_by_text("Advanced filters").click()
    editor = page.locator(".craft-grid-settings").last
    editor.get_by_label("Comparison").select_option("LessThan")
    editor.get_by_label("Value").fill("2026-12-01T04:00")
    page.get_by_role("button", name="Add filter").click()
    expect(page.get_by_text("1–3 of 3")).to_be_visible()
    print("Grid interaction checks passed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origin")
    parser.add_argument("--axe", help="Local axe.min.js")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        try:
            page = browser.new_page(viewport={"width": 1280, "height": 840})
            page.set_default_timeout(8000)
            verify(page, args.origin, args.axe)
        finally:
            browser.close()
