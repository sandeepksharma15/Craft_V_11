"""Exercise timed scheduling on the published Craft.CSS showcase."""

import argparse
import os
from pathlib import Path
from runpy import run_path

from playwright.sync_api import expect, sync_playwright

audit = run_path(str(Path(__file__).with_name("verify-craft-grid.py")))["audit"]


def verify(page, origin, axe):
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.goto(origin.rstrip("/") + "/scheduler")
    page.locator("[data-ready=true]").wait_for()
    root = page.locator(".craft-scheduler")
    days = root.locator("section")
    status = root.get_by_role("status")
    view = root.get_by_role("combobox", name="View")
    expect(days).to_have_count(7)
    expect(root.get_by_text("Holiday")).to_be_visible()
    expect(page.locator(".craft-gantt__row")).to_have_count(4)
    audit(page, axe, "week")
    first = days.first
    first.get_by_text("11:00", exact=True).click()
    root.get_by_label("Booking title").fill("Patrol")
    root.get_by_label("Repeat").select_option("Daily")
    root.get_by_label("Occurrences").fill("5")
    save = root.get_by_text("Save booking")
    save.click()
    expect(status).to_contain_text("holiday")
    root.get_by_label("Occurrences").fill("2")
    save.click()
    expect(root.get_by_text("Patrol", exact=True)).to_have_count(2)
    card = first.locator(".craft-scheduler__booking").filter(has_text="Patrol").last
    card.locator("strong").drag_to(first.get_by_text("09:00 Busy"))
    expect(status).to_contain_text("overlaps")
    first.evaluate("el => el.scrollIntoView()")
    page.mouse.move(0, 0)
    card.locator("strong").drag_to(first.get_by_text("13:00", exact=True))
    expect(card).to_contain_text("13:00–14:00")
    page.mouse.move(0, 0)
    card.get_by_text("End ↔").drag_to(first.get_by_text("15:00", exact=True))
    expect(card).to_contain_text("13:00–15:00")
    card.locator("strong").click()
    root.get_by_label("End time").fill("")
    save.click()
    expect(status).to_contain_text("Enter a date")
    root.get_by_label("End time").fill("14:30")
    save.click()
    expect(card).to_contain_text("13:00–14:30")
    view.select_option("Month")
    expect(days.first.locator("button").first).to_contain_text(" 1 ")
    view.select_option("Day")
    expect(days).to_have_count(1)
    root.get_by_role("combobox", name="Resource").select_option("east")
    expect(root).to_contain_text("America/New_York")
    expect(root).to_contain_text("Safety briefing")
    page.set_viewport_size({"width": 360, "height": 800})
    page.get_by_text("Dark theme", exact=True).click()
    page.locator("[data-craft-theme=dark]").wait_for()
    root.get_by_text("New booking").click()
    expect(root.get_by_label("Booking title")).to_be_focused()
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    audit(page, axe, "mobile editor")
    assert not errors, errors
    print("Scheduler interaction checks passed")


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
