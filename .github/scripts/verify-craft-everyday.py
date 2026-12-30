"""Exercise everyday input, interaction and form workflows against a published showcase."""

import argparse
import os
from pathlib import Path
from runpy import run_path

from playwright.sync_api import expect, sync_playwright

audit = run_path(str(Path(__file__).with_name("verify-craft-grid.py")))["audit"]


def verify(page, origin, axe):
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.goto(origin.rstrip("/") + "/everyday")
    page.locator("[data-ready=true]").wait_for()

    def field(name):
        return page.get_by_label(name, exact=True)

    def button(name):
        return page.get_by_role("button", name=name, exact=True)

    audit(page, axe, "everyday")
    page.keyboard.press("Alt+/")
    search = field("Search trails")
    expect(search).to_be_focused()
    search.fill("rid")
    search.fill("summit")
    results = page.get_by_role("region", name="Trail results")
    expect(results.locator("p")).to_have_count(1)
    expect(results).to_contain_text("Summit trail")
    search.press("Escape")
    expect(results.locator("p")).to_have_count(6)
    button("Refresh trails").click()
    expect(button("Refreshing…")).to_be_disabled()
    expect(page.locator(".craft-skeleton")).to_be_visible()
    expect(button("Refresh trails")).to_be_enabled()
    page.get_by_text("Bike", exact=True).click()
    expect(field("Bike")).to_be_checked()
    tag = field("Route tags")
    tag.fill("Lake")
    tag.press("Enter")
    expect(button("Remove Lake")).to_be_visible()
    tag.fill("lake")
    button("Add tag").click()
    expect(page.get_by_text("This tag already exists.")).to_be_visible()
    button("Remove Lake").click()
    field("Departure").select_option("12:30")
    field("Distance in kilometres").press("ArrowRight")
    expect(field("Distance in kilometres")).to_have_value("14")
    field("Budget minimum").press("End")
    expect(field("Budget minimum")).to_have_value("150")
    field("Budget maximum").press("ArrowRight")
    expect(field("Budget maximum")).to_have_value("155")
    field("Trail rating").press("ArrowRight")
    expect(field("Trail rating")).to_have_attribute("aria-valuetext", "4 of 5")
    button("Choose #e89721").click()
    expect(field("Red")).to_have_value("232")
    field("Blue").fill("255")
    field("Blue").press("Tab")
    expect(field("Map marker hex")).to_have_value("#e897ff")
    button("Read more").click()
    button("Show less").click()
    button("Guide details").focus()
    expect(page.get_by_role("tooltip")).to_be_visible()
    page.keyboard.press("Escape")
    expect(page.get_by_role("tooltip")).to_be_hidden()
    field("Trip name").click()
    expect(page.get_by_role("textbox", name="Trip name")).to_be_focused()
    field("Trip name").fill("High pass")
    field("Trip name").press("Enter")
    expect(field("Trip name")).to_contain_text("High pass")
    page.context.grant_permissions(["clipboard-read", "clipboard-write"])
    button("Copy name").click()
    expect(page.get_by_text("Copied", exact=True)).to_be_visible()
    assert page.evaluate("navigator.clipboard.readText()") == "High pass"
    button("List actions").click()
    page.get_by_role("menuitem", name="Remove list").click()
    expect(field("Packing list")).to_have_value("")
    button("Undo").click()
    expect(field("Packing list")).to_have_value("Water, map, first aid kit")
    field("Sample password").fill("Example-input-32")
    button("Show password").click()
    expect(field("Sample password")).to_have_attribute("type", "text")
    button("Hide password").click()
    field("Verification code").fill("01 23-456")
    expect(field("Verification code")).to_have_value("012345")
    expect(page.get_by_text("Code complete")).to_be_visible()
    button("Save contact").click()
    name = page.get_by_role("textbox", name="Contact name")
    expect(name).to_be_focused()
    expect(page.locator(".craft-form-feedback li")).to_have_count(2)
    name.fill("Sam")
    expect(page.get_by_text("Unsaved changes", exact=True)).to_be_visible()
    with page.expect_event("dialog") as dialog:
        page.evaluate("setTimeout(() => location.reload(), 50)")
    assert dialog.value.type == "beforeunload"
    dialog.value.dismiss()
    expect(name).to_have_value("Sam")
    page.get_by_role("textbox", name="Contact email").fill("sam@example.org")
    button("Save contact").click()
    expect(page.get_by_text("Contact saved for this session.")).to_be_visible()
    page.set_viewport_size({"width": 360, "height": 800})
    button("Dark theme").click()
    page.locator("[data-craft-theme=dark]").wait_for()
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    audit(page, axe, "everyday mobile dark")
    page.get_by_role("link", name="Back to top").click()
    expect(page).to_have_url(origin.rstrip("/") + "/everyday#trail-top")
    expect(page.locator("#trail-top")).to_be_in_viewport()
    assert not errors, errors
    print("Everyday interaction checks passed")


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
