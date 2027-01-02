"""Exercise the gallery and optional published dashboard, portal and focus apps."""
import argparse
import os
from pathlib import Path
from runpy import run_path

from playwright.sync_api import expect, sync_playwright

audit = run_path(str(Path(__file__).with_name("verify-craft-grid.py")))["audit"]
layouts = ["Dashboard", "Portal", "Focus"]


def check(page, kind, origin, gallery, axe):
    page.set_viewport_size({"width": 1440, "height": 960})
    page.goto(origin.rstrip("/") + ("/starters" if gallery else "/"))
    page.locator(".starter[data-ready=true]").wait_for()
    page.get_by_role("button", name="Dark theme").click()
    expect(page.get_by_role("button", name="Light theme")).to_be_visible()
    if gallery:
        page.get_by_role("button", name=kind, exact=True).click()
    expect(page.locator(".starter")).to_have_attribute("data-layout", kind)
    nav = page.get_by_role("navigation", name="Workspace")

    def navigate(label):
        nav.get_by_text(label, exact=True).click()

    if kind == "Portal":
        page.get_by_label("Find a request", exact=True).fill("workshop")
        expect(page.get_by_text("Replace a radio")).to_have_count(0)
        expect(page.get_by_text("Plan the spring workshop")).to_be_visible()
    elif kind == "Dashboard":
        expect(page.get_by_text("Team overview")).to_be_visible()
    audit(page, axe, kind + " dark")
    if kind != "Focus":
        navigate("New request")
    page.get_by_role("button", name="Create request").click()
    subject = page.get_by_role("textbox", name="Subject")
    expect(subject).to_be_focused()
    subject.fill("Inspect trail signs")
    page.get_by_role("combobox", name="Team").select_option(label="Facilities")
    page.get_by_role("button", name="Create request").click()
    expect(page.get_by_text("Created request #105.")).to_be_visible()
    navigate("History")
    expect(page.get_by_text("Inspect trail signs").first).to_be_visible()
    page.get_by_role("button", name="Light theme").click()
    page.get_by_role("button", name="Compact").click()
    expect(page.locator(".starter")).to_have_attribute("data-craft-density", "compact")
    page.set_viewport_size({"width": 360, "height": 800})
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    audit(page, axe, kind + " mobile history")
    if not gallery:
        response = page.goto(origin + "/unknown-page")
        assert response.status == 404
        expect(page.get_by_role("heading", name="Page not found")).to_be_visible()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("showcase")
    parser.add_argument("--apps", nargs=3)
    parser.add_argument("--axe")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        page = browser.new_page()
        page.set_default_timeout(8000)
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        for index, kind in enumerate(layouts):
            check(page, kind, args.showcase, True, args.axe)
            if args.apps:
                check(page, kind, args.apps[index].rstrip("/"), False, args.axe)
        page.goto(args.showcase.rstrip("/") + "/shell")
        shell = page.locator(".workbench[data-ready=true]")
        shell.wait_for()
        page.get_by_role("button", name="العربية").click()
        expect(shell).to_have_attribute("dir", "rtl")
        expect(shell).to_have_attribute("lang", "ar-EG")
        audit(page, args.axe, "Arabic workspace")
        page.get_by_role("button", name="English").click()
        expect(shell).to_have_attribute("dir", "ltr")
        page.get_by_role("button", name="View work orders").click()
        expect(page.get_by_role("button", name="New work order")).to_be_visible()
        audit(page, args.axe, "Work order grid")
        page.get_by_role("button", name="Work order report", exact=True).click()
        preview = page.get_by_role("region", name="Report preview")
        expect(preview).to_contain_text("4 records")
        page.get_by_role("combobox", name="Report status").select_option("open")
        expect(preview).to_contain_text("2 records")
        expect(preview).not_to_contain_text("Repair a locker")
        audit(page, args.axe, "Work order report")
        for label, extension, signature in (("PDF", "pdf", b"%PDF"), ("Excel", "xlsx", b"PK"),
                                            ("print layout", "html", b"<!doctype html>")):
            with page.expect_download() as download:
                page.get_by_role("button", name="Download " + label, exact=True).click()
            assert download.value.suggested_filename == "work-orders." + extension
            assert download.value.path().read_bytes().startswith(signature)
        page.get_by_role("button", name="Back to work orders").click()
        page.set_viewport_size({"width": 1280, "height": 850})
        page.locator("#wb-nav").get_by_text("Application settings", exact=True).click()
        demo = page.get_by_role("region", name="Purchase approval")
        for action in ("Delegate to Jo", "Advance to deadline", "Approve as Lee", "Approve as Kim"):
            demo.get_by_role("button", name=action).click()
        expect(demo.get_by_role("status")).to_contain_text("Approved")
        expect(demo).to_contain_text("Deadline reached")
        audit(page, args.axe, "Purchase approval")
        documents = page.get_by_role("region", name="Document review")
        documents.get_by_role("button", name="Submit revised policy").click()
        expect(documents).to_contain_text("Hidden from readers")
        documents.get_by_role("button", name="Approve revision").click()
        expect(documents).to_contain_text("Visible to readers")
        expect(documents).to_contain_text("14 days")
        documents.get_by_label("Preview version").select_option("1")
        expect(documents).to_contain_text("30 days")
        audit(page, args.axe, "Document review")
        page.locator("#wb-nav").get_by_text("Workspace search", exact=True).click()
        search = page.get_by_role("searchbox", name="Search workspace")
        search.fill("trav")
        page.get_by_role("list", name="Suggestions").get_by_text("Travel policy").click()
        expect(page.get_by_text("Submit receipts within 30 days.", exact=True)).to_be_visible()
        search.fill("technology")
        search.press("Enter")
        page.get_by_role("list", name="Search results").get_by_text("Replace the reception scanner").click()
        expect(page.get_by_text("Replace the reception scanner · Technology · Open", exact=True)).to_be_visible()
        audit(page, args.axe, "Workspace search")
        page.get_by_role("button", name="Clear history").click()
        expect(page.get_by_text("Recent searches", exact=True)).to_have_count(0)
        page.goto(args.showcase.rstrip("/") + "/shell")
        shell.wait_for()
        page.get_by_role("button", name="View product", exact=True).click()
        page.get_by_role("button", name="New Product", exact=True).click()
        page.get_by_role("textbox", name="Name", exact=True).fill("Generator sample")
        page.get_by_role("textbox", name="Category", exact=True).fill("Tools")
        audit(page, args.axe, "Generated Product editor")
        page.get_by_role("button", name="Save", exact=True).click()
        page.get_by_role("button", name="View Generator sample").wait_for()
        audit(page, args.axe, "Generated Product list")
        page.goto(args.showcase.rstrip("/") + "/shell")
        shell.wait_for()

        def click(name):
            page.get_by_role("button", name=name, exact=True).click()

        page.set_viewport_size({"width": 1280, "height": 850})
        click("View inventory")
        click("New Category")
        name = page.get_by_role("textbox", name="Name", exact=True)
        name.fill("Pending")
        with page.expect_event("dialog") as prompt:
            page.once("dialog", lambda dialog: dialog.dismiss())
            page.locator("#wb-nav").get_by_text("Product", exact=True).click()
        assert prompt.value.type == "confirm"
        expect(name).to_have_value("Pending")
        page.once("dialog", lambda dialog: dialog.accept())
        page.locator("#wb-nav").get_by_text("Product", exact=True).click()
        page.get_by_role("button", name="New Product", exact=True).wait_for()
        page.locator("#wb-nav").get_by_text("Inventory", exact=True).click()
        for table, label in (("Category", "Parts"), ("Warehouse", "Central"), ("Supplier", "North")):
            click(table)
            click("New " + table)
            page.get_by_role("textbox", name="Name", exact=True).fill(label)
            click("Save")
            page.get_by_role("button", name="Edit " + label).wait_for()
        page.locator("#wb-main").get_by_role("button", name="Product", exact=True).click()
        click("New Product")
        page.get_by_label("Sku", exact=True).fill("SKU-1")
        page.get_by_label("Name", exact=True).fill("Washer")
        page.get_by_role("combobox", name="Category").select_option(label="Parts")
        page.get_by_label("North", exact=True).check()
        audit(page, args.axe, "Inventory lookups")
        click("Save")
        click("StockTransaction")
        for reference, quantity in (("Receipt", "10"), ("Issue", "-3")):
            click("New StockTransaction")
            page.get_by_label("Reference", exact=True).fill(reference)
            page.get_by_role("combobox", name="Product").select_option(label="SKU-1")
            page.get_by_role("combobox", name="Warehouse").select_option(label="Central")
            page.get_by_label("Quantity", exact=True).fill(quantity)
            click("Save")
            page.get_by_role("button", name="Archive " + reference).wait_for()
        page.get_by_text("SKU-1 / Central · 7", exact=True).wait_for()
        click("Activity history")
        page.get_by_text("· None → -3", exact=True).wait_for()
        click("Close activity")
        click("Archive Receipt")
        page.get_by_text("This change would make the balance negative.").wait_for()
        page.set_viewport_size({"width": 360, "height": 800})
        audit(page, args.axe, "Mobile inventory")
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        page.set_viewport_size({"width": 1280, "height": 850})
        click("Category")
        click("Add 45 sample categories")
        click("Next records")
        page.get_by_text("Page 2 · 20 records", exact=True).wait_for()
        page.locator("#wb-main").get_by_role("button", name="Product", exact=True).click()
        click("New Product")
        click("Next Category choices")
        lookup = page.get_by_role("combobox", name="Category", exact=True)
        lookup.select_option(label="Sample 025")
        page.get_by_label("Search Category choices").fill("042")
        click("Find Category")
        expect(lookup.get_by_role("option", name="Sample 042", exact=True)).to_be_attached()
        expect(lookup.locator("option:checked")).to_have_text("Sample 025")
        lookup.select_option(label="Sample 042")
        click("Cancel")
        assert not errors, errors
        print("Starter checks passed")
        browser.close()
