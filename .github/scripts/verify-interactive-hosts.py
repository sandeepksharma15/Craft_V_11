"""Exercise the actual published Catalog in both native Blazor render modes."""

import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
import time
from urllib.parse import urlparse

from playwright.sync_api import expect, sync_playwright


def verify(origin, password):
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch()
        # Only the ephemeral loopback verification certificate is untrusted.
        context = browser.new_context(ignore_https_errors=True)
        control = context.new_page()

        def sign_in():
            control.goto(origin + "/browser/sign-in")
            control.locator("#username").fill("catalog-demo")
            control.locator("#password").fill(password)
            control.get_by_role("button", name="Sign in", exact=True).click()
            expect(control.get_by_role("link", name="Interactive Server")).to_be_visible()

        def open_interactive(mode):
            link = "Interactive Server" if mode == "Server" else "Interactive WebAssembly"
            address = control.get_by_role("link", name=link).get_attribute("href")
            page = context.new_page()
            page.goto(origin + address)
            expect(page.locator("main > h1")).to_have_text("Interactive catalog", timeout=90_000)
            expect(page.locator('main > p[data-testid="render-location"]')).to_have_text(mode, timeout=90_000)
            expect(page.locator('main > p[role="status"]')).to_have_text("Access refreshed.", timeout=90_000)
            expect(page.get_by_text("Native reader role available")).to_be_visible()
            with page.expect_response(lambda response: response.url == origin + "/browser/api/main/approve"
                                      and response.request.method == "POST") as approval:
                page.get_by_role("button", name="Approve product").click()
            assert approval.value.status == 204, f"{mode} approval returned {approval.value.status}"
            expect(page.locator('main > p[role="status"]')).to_have_text("Approval accepted.")
            # Exercise actual modifier behavior, DOM references, native form validation and flow keys.
            raw = page.get_by_label("Raw name", exact=True)
            raw.fill("Craft")
            expect(page.get_by_test_id("raw-value")).to_have_text("Craft")
            page.get_by_role("button", name="Focus raw name").click()
            expect(raw).to_be_focused()
            page.get_by_role("button", name="Validate name").click()
            expect(page.get_by_text("The Name field is required.")).to_be_visible()
            validated = page.get_by_label("Validated name", exact=True)
            validated.fill("Catalogue")
            validated.press("Tab")
            expect(page.get_by_text("The Name field is required.")).to_have_count(0)
            page.get_by_role("button", name="Validate name").click()
            expect(page.get_by_test_id("validated-value")).to_have_text("Catalogue")
            original_url = page.url
            page.get_by_role("button", name="Prevent form submission").click()
            expect(page.get_by_test_id("submit-clicks")).to_have_text("1")
            expect(page.get_by_test_id("parent-clicks")).to_have_text("0")
            expect(page).to_have_url(original_url)
            alpha = page.get_by_label("Alpha", exact=True)
            alpha.fill("Retained")
            page.get_by_role("button", name="Reverse items").click()
            expect(page.get_by_test_id("keyed-items").locator("label")).to_have_text(["Beta", "Alpha"])
            expect(alpha).to_have_value("Retained")
            expect(page.get_by_test_id("numeric-range").locator("span")).to_have_text(["0", "1", "2"])
            expect(page.get_by_test_id("if-branch")).to_have_text("Initial")
            expect(page.get_by_test_id("switch-branch")).to_have_text("First")
            page.get_by_role("button", name="Next case").click()
            expect(page.get_by_test_id("if-branch")).to_have_count(0)
            expect(page.get_by_test_id("unless-branch")).to_have_text("Advanced")
            expect(page.get_by_test_id("switch-branch")).to_have_text("Second")
            page.get_by_role("button", name="Next case").click()
            expect(page.get_by_test_id("switch-branch")).to_have_text("Default")
            print(f"{mode}: semantic HTML, native events, focus, validation, keyed flow and protected API passed", flush=True)
            demo = page.get_by_role("region", name="Optional component example")
            table = demo.get_by_test_id("demo-table")
            cards = demo.get_by_test_id("demo-cards")
            expect(table.locator("tbody td")).to_have_text(["Alpha", "Beta"])
            expect(cards.get_by_text("Alpha", exact=True)).to_be_visible()
            table.get_by_role("button", name="Next").click()
            expect(table.locator("tbody td")).to_have_text(["Gamma"])
            expect(table.get_by_role("button", name="Next")).to_be_disabled()
            demo.get_by_role("button", name="Filter Alpha").click()
            expect(table.locator("tbody td")).to_have_text(["Alpha"])
            expect(cards.get_by_text("Beta", exact=True)).to_have_count(0)
            demo.get_by_role("button", name="Sort descending").click()
            expect(table.locator("tbody td")).to_have_text(["Gamma", "Beta"])
            demo.get_by_role("button", name="Reset query").click()
            expect(table.locator("tbody td")).to_have_text(["Alpha", "Beta"])
            demo.get_by_role("button", name="Save", exact=True).click()
            expect(demo.get_by_text("The Name field is required.")).to_be_visible()
            product = demo.get_by_label("Product name")
            product.fill("Delta")
            product.press("Tab")
            expect(demo.get_by_text("The Name field is required.")).to_have_count(0)
            demo.get_by_role("button", name="Save", exact=True).click()
            expect(demo.get_by_test_id("demo-saved")).to_have_text("Delta")
            table.get_by_role("button", name="Next").click()
            expect(table.locator("tbody td")).to_have_text(["Gamma", "Delta"])
            print(f"{mode}: optional components, typed query filtering/sorting/paging and validated create passed", flush=True)
            return page

        def exercise_application(mode):
            link = "Interactive Server" if mode == "Server" else "Interactive WebAssembly"
            address = control.get_by_role("link", name=link).get_attribute("href")
            page = context.new_page()
            page.goto(origin + address + "/products")
            expect(page.get_by_role("region", name="Products", exact=True)).to_be_visible(timeout=90_000)
            expect(page.locator('main > p[data-testid="render-location"]')).to_have_text(mode)
            products = page.get_by_role("region", name="Products", exact=True)
            name = "Real " + mode
            products.get_by_role("button", name="New product").click()
            products.get_by_label("Name", exact=True).fill(name)
            products.get_by_label("Category", exact=True).fill("Verification")
            price = products.get_by_label("Price (cents)")
            price.fill("1200")
            price.press("Tab")
            with page.expect_response(lambda response: response.url == origin + "/browser/api/main/products"
                                      and response.request.method == "POST") as created:
                products.get_by_role("button", name="Save", exact=True).click()
            assert created.value.status == 201, f"{mode} product create returned {created.value.status}"
            expect(products.get_by_test_id("products-message")).to_have_text("Saved " + name + ".")
            products.get_by_role("button", name="Open " + name).click()
            expect(products.get_by_label("Name", exact=True)).to_have_value(name)
            changed = products.get_by_label("Name", exact=True)
            changed.fill(name + " updated")
            changed.press("Tab")
            products.get_by_role("button", name="Save", exact=True).click()
            expect(products.get_by_test_id("products-message")).to_have_text("Saved " + name + " updated.")
            products.get_by_role("button", name="Open " + name + " updated").click()
            products.get_by_role("button", name="Delete product").click()
            products.get_by_role("button", name="Confirm product deletion").click()
            expect(products.get_by_test_id("products-message")).to_have_text("Product deleted.")
            print(f"{mode}: real product CRUD and original-version writes passed", flush=True)

            page.get_by_role("link", name="Administration").click()
            admin = page.get_by_role("region", name="Tenant administration")
            expect(admin.get_by_role("button", name="catalog-tenant-member", exact=True)).to_be_visible(timeout=90_000)
            expect(admin.get_by_role("button", name="catalog-demo-other", exact=True)).to_have_count(0)
            admin.get_by_role("button", name="New role").click()
            role_name = "Verification " + mode
            admin.get_by_label("Role code (without tenant. prefix)").fill("verify-" + mode.lower())
            role = admin.get_by_label("Role name")
            role.fill(role_name)
            role.press("Tab")
            admin.get_by_role("checkbox", name="Read", exact=True).check()
            admin.get_by_role("button", name="Save role").click()
            expect(admin.get_by_test_id("administration-message")).to_have_text("Role saved.")
            admin.get_by_role("button", name="catalog-tenant-member", exact=True).click()
            admin.get_by_role("button", name="Assign " + role_name, exact=True).click()
            expect(admin.get_by_test_id("administration-message")).to_have_text("Assignment updated.")
            admin.get_by_role("button", name="Revoke " + role_name, exact=True).click()
            expect(admin.get_by_role("button", name="Assign " + role_name, exact=True)).to_be_visible()
            admin.get_by_role("button", name="Deactivate " + role_name, exact=True).click()
            admin.get_by_role("button", name="Confirm deactivation").click()
            expect(admin.get_by_test_id("administration-message")).to_have_text("Role deactivated.")
            print(f"{mode}: delegated role creation, assignment, revocation and deactivation passed", flush=True)

            page.get_by_role("link", name="Files", exact=True).click()
            files = page.get_by_role("region", name="Tenant files")
            expect(files).to_be_visible(timeout=90_000)
            contents = ("Verified " + mode).encode()
            files.get_by_label("Choose file").set_input_files({"name": "verification.txt", "mimeType": "text/plain", "buffer": contents})
            files.get_by_role("button", name="Upload file").click()
            expect(files.get_by_test_id("file-message")).to_have_text("Uploaded verification.txt.")
            with page.expect_download() as transfer:
                files.get_by_role("button", name="Download file").click()
            assert transfer.value.suggested_filename == "verification.txt"
            assert transfer.value.path().read_bytes() == contents
            print(f"{mode}: scoped binary upload and byte-exact download passed", flush=True)

            page.get_by_role("link", name="Inbox", exact=True).click()
            inbox = page.get_by_role("region", name="Notification inbox")
            expect(inbox.get_by_text("Browser verification notice.", exact=True)).to_be_visible(timeout=90_000)
            title = inbox.locator("article h3").inner_text()
            inbox.get_by_role("button", name="Mark read").click()
            expect(inbox.get_by_role("button", name="Mark read")).to_have_count(0)
            with page.expect_response(lambda response: "/browser/api/main/notifications/" in response.url
                                      and response.request.method == "DELETE") as dismissed:
                inbox.get_by_role("button", name="Dismiss notification").click()
            assert dismissed.value.status == 204
            expect(inbox.get_by_role("heading", name=title, exact=True)).to_have_count(0)
            expect(inbox.get_by_test_id("unread-notices")).to_have_text("1 unread" if mode == "Server" else "0 unread")
            print(f"{mode}: persisted inbox read and dismiss passed", flush=True)
            page.close()

        sign_in()
        server = open_interactive("Server")
        wasm = open_interactive("WebAssembly")
        control.goto(origin + "/browser/sign-in")
        control.get_by_role("button", name="Sign out current session").click()
        sign_in()
        for page in (server, wasm):
            page.get_by_role("button", name="Refresh access").click()
            expect(page.locator('main > p[role="status"]')).to_have_text("Session changed or expired. Sign in again.")
            expect(page.get_by_role("button", name="Approve product")).to_have_count(0)
        print("Both modes reject a superseded browser ticket, including same-account relogin", flush=True)
        server.close()
        wasm.close()
        exercise_application("Server")
        exercise_application("WebAssembly")

        viewer = browser.new_context(ignore_https_errors=True)
        page = viewer.new_page()
        page.goto(origin + "/browser/sign-in")
        page.locator("#username").fill("catalog-tenant-member")
        page.locator("#password").fill(password)
        page.get_by_role("button", name="Sign in", exact=True).click()
        expect(page.get_by_role("link", name="Interactive Server")).to_be_visible()
        page.get_by_role("link", name="Interactive Server").click()
        expect(page.get_by_role("link", name="Products")).to_be_visible(timeout=90_000)
        expect(page.get_by_role("link", name="Administration")).to_have_count(0)
        page.get_by_role("link", name="Products").click()
        expect(page.get_by_role("region", name="Products", exact=True)).to_be_visible(timeout=90_000)
        expect(page.get_by_role("button", name="New product")).to_have_count(0)
        viewer.close()
        print("Read-only account has no administration navigation or product write controls", flush=True)

        fresh = open_interactive("WebAssembly")
        fresh.get_by_role("button", name="Sign out", exact=True).click()
        expect(fresh).to_have_url(origin + "/browser/sign-in")
        expect(fresh.get_by_role("button", name="Sign out current session")).to_have_count(0)
        print("Interactive sign-out clears the native cookie", flush=True)
        browser.close()


def main():
    dll = Path(sys.argv[1]).resolve()
    framework = dll.parent / "wwwroot" / "_framework"
    assert framework.is_dir(), "Missing published WebAssembly assets"
    forbidden = ("Microsoft.EntityFrameworkCore", "Craft.IdentityEF", "Craft.Permissions.IdentityEF", "Craft.Data.")
    assert not any(file.name.startswith(forbidden) for file in framework.rglob("*")), "Backend assembly in browser assets"
    password = "Aa1!" + secrets.token_urlsafe(24)
    with tempfile.TemporaryFile(mode="w+b") as log:
        child = subprocess.Popen(
            ["dotnet", str(dll), "--verify-interactive-browser"],
            cwd=dll.parent, env={**os.environ, "CRAFT_CATALOG_BROWSER_TEST_PASSWORD": password},
            stdout=log, stderr=subprocess.STDOUT,
        )
        try:
            deadline = time.monotonic() + 90
            while time.monotonic() < deadline:
                log.seek(0)
                lines = log.read().decode(errors="replace").splitlines()
                origins = [line.split("=", 1)[1].rstrip("/") for line in lines
                           if line.startswith("CATALOG_BROWSER_ORIGIN=")]
                if origins:
                    origin = origins[-1]
                    parsed = urlparse(origin)
                    assert parsed.scheme == "https" and parsed.hostname == "127.0.0.1" and parsed.port
                    verify(origin, password)
                    return
                if child.poll() is not None:
                    raise RuntimeError("Catalog exited before starting")
                time.sleep(0.25)
            raise RuntimeError("Catalog failed to start")
        except Exception:
            log.seek(0)
            print(log.read().decode(errors="replace").replace(password, "[redacted]"), file=sys.stderr)
            raise
        finally:
            child.terminate()
            try:
                child.wait(timeout=10)
            except subprocess.TimeoutExpired:
                child.kill()
                child.wait()


if __name__ == "__main__":
    main()
