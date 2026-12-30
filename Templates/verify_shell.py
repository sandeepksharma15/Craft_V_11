"""Run against a disposable generated host, after provisioning its test administrator."""

import os
from playwright.sync_api import expect, sync_playwright


def verify_shell(origin, email, password):
    with sync_playwright() as engine:
        browser = engine.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        page = browser.new_page(viewport={"width": 1280, "height": 850})
        page.set_default_timeout(20000)
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))

        def ready():
            page.locator(".workbench[data-ready=true]").wait_for()

        def click(label):
            page.get_by_role("button", name=label, exact=True).click()

        def section(name):
            page.locator("#wb-nav").get_by_text(name, exact=True).click()
            page.get_by_role("heading", name=name, exact=True, level=1).wait_for()

        page.goto(origin + "/Account/Login")
        page.locator('[name="Input.Email"]').fill(email)
        page.locator('[name="Input.Password"]').fill(password)
        page.locator("main button[type=submit]").first.click()
        page.locator('a[href="workspace"]').first.wait_for()
        page.goto(origin + "/workspace")
        ready()
        section("Work orders")
        click("New work order")
        page.get_by_role("textbox", name="Subject").fill("Check safety lights")
        click("Save work order")
        page.get_by_role("button", name="Check safety lights", exact=True).wait_for()
        page.reload()
        ready()
        page.keyboard.press("Control+k")
        search = page.get_by_role("dialog").get_by_role("searchbox")
        search.fill("safety lights")
        search.press("Enter")
        subject = page.get_by_role("textbox", name="Subject")
        expect(subject).to_have_value("Check safety lights")
        subject.fill("Check exit lights")
        click("Save work order")
        page.get_by_role("button", name="Check exit lights", exact=True).wait_for()
        page.get_by_role("button", name="Complete order").first.click()
        page.get_by_role("button", name="Reopen order").first.wait_for()
        click("New work order")
        subject.fill("Temporary inspection")
        click("Save work order")
        temporary = page.get_by_role("button", name="Temporary inspection", exact=True)
        temporary.wait_for()
        grid_search = page.get_by_role("searchbox", name="Search My work orders")
        grid_search.fill("TEMPORARY")
        grid_search.press("Enter")
        saved = page.get_by_role("button", name="Check exit lights", exact=True)
        expect(saved).to_have_count(0)
        temporary.click()
        click("Delete")
        click("Confirm deletion")
        saved.wait_for()
        expect(temporary).to_have_count(0)
        section("Notifications")
        click("Mark all as read")
        page.get_by_text("Inbox (0)", exact=True).wait_for()
        section("Preferences")
        page.get_by_role("switch", name="Dark theme").click()
        expect(page.locator(".workbench")).to_have_attribute("data-craft-theme", "dark")
        page.reload()
        ready()
        expect(page.locator(".workbench")).to_have_attribute("data-craft-theme", "dark")
        section("Application settings")
        page.get_by_role("textbox", name="Workspace name").fill("Field services")
        page.get_by_role("switch", name="Accept new work orders").click()
        click("Save settings")
        page.locator(".wb-bar strong").get_by_text("Field services").wait_for()
        section("Work orders")
        page.get_by_text("New work orders are paused.", exact=False).wait_for()
        page.set_viewport_size({"width": 360, "height": 800})
        expect(page.locator("#wb-nav")).to_be_hidden()
        page.locator(".wb-bar").get_by_role("button", name="Menu").click()
        expect(page.locator("#wb-nav")).to_be_visible()
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        assert not errors, errors
        browser.close()
