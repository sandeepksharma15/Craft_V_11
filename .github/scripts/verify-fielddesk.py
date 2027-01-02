"""Publish to a disposable directory and exercise the three-party maintenance workflow."""

import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
from zipfile import ZipFile

from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Templates"))
from check_host import get, running


def check(page, axe):
    page.add_script_tag(path=axe)
    issues = page.evaluate("async () => (await axe.run()).violations.map(v => [v.id, v.nodes[0].target])")
    assert not issues, issues
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")


def exercise(browser, origin, password, axe):
    def login(name):
        page = browser.new_context(viewport={"width": 1240, "height": 820}).new_page()
        page.goto(origin)
        if name == "maya":
            check(page, axe)
        page.get_by_label("Username").fill(name)
        page.get_by_label("Password").fill(password)
        page.get_by_role("button", name="Sign in").click()
        expect(page.get_by_role("heading", name="Work orders")).to_be_visible()
        return page

    owner = login("maya")
    check(owner, axe)
    owner.get_by_text("New request").click()
    check(owner, axe)
    owner.get_by_label("What needs attention?").fill("Repair the shutter")
    owner.get_by_label("Location").fill("South gate")
    owner.get_by_label("Description").fill("Motor is rattling")
    owner.get_by_label("Dispatcher").select_option(label="alex")
    owner.get_by_text("Submit request").click()
    owner.wait_for_url("**/orders/*")
    url = owner.url

    dispatcher = login("alex")
    dispatcher.goto(url)
    check(dispatcher, axe)
    stale = dispatcher.context.new_page()
    stale.goto(url)
    dispatcher.get_by_label("Technician", exact=True).select_option(label="sam")
    dispatcher.get_by_label("Work note").fill("Inspect the motor")
    dispatcher.get_by_text("Save decision").click()
    expect(dispatcher.get_by_text("Inspect the motor")).to_be_visible()
    stale.get_by_label("Work note").fill("Do not overwrite")
    stale.get_by_text("Save decision").click()
    expect(stale.get_by_role("alert")).to_contain_text("order changed")

    tech = login("sam")
    tech.goto(url)
    tech.get_by_label("Work note").fill("Adjusted the motor")
    tech.get_by_text("Mark resolved").click()
    expect(tech.get_by_text("Adjusted the motor")).to_be_visible()
    owner.reload()
    expect(owner.get_by_text("Adjusted the motor")).to_be_visible()
    expect(owner.locator(".history li")).to_have_count(3)
    check(owner, axe)
    owner.goto(origin + "/?state=Resolved&q=shutter")
    expect(owner.locator(".order")).to_have_count(1)
    with owner.expect_download() as download:
        owner.get_by_text("Export Excel").click()
    with ZipFile(download.value.path()) as book:
        xml = b"".join(book.read(n) for n in book.namelist() if n.endswith(".xml"))
        assert b"Repair the shutter" in xml and b"loading bay" not in xml
    owner.set_viewport_size({"width": 360, "height": 740})
    check(owner, axe)
    owner.get_by_text("Sign out").click()
    owner.wait_for_url("**/login")
    owner.goto(url)
    expect(owner.get_by_label("Username")).to_be_visible()


def verify(axe):
    with tempfile.TemporaryDirectory() as folder:
        host = Path(folder) / "Craft.FieldDesk.dll"
        subprocess.run(["dotnet", "publish", str(ROOT / "Samples/Craft.FieldDesk"), "-c", "Release",
                        "-o", folder], check=True)
        assert not list(host.parent.rglob("*.db"))
        env = dict(os.environ, DOTNET_ENVIRONMENT="Development", ASPNETCORE_ENVIRONMENT="Development",
                   ConnectionStrings__FieldDesk=f"Data Source={host.parent / 'work.db'}")
        password = secrets.token_urlsafe(24) + "Aa9!"
        subprocess.run(["dotnet", host.name, "--seed"], cwd=folder, input=password, text=True, env=env, check=True)
        with running(host, env) as port, sync_playwright() as engine:
            get(port, "/health/ready", 200)
            with engine.chromium.launch(executable_path=env.get("CHROMIUM_PATH")) as browser:
                exercise(browser, f"http://127.0.0.1:{port}", password, axe)
        with running(host, env) as port:
            get(port, "/health/ready", 200)
        print("FieldDesk verified")


if __name__ == "__main__":
    verify(sys.argv[1])
