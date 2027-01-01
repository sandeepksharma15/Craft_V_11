"""Exercise the installed nine-project starter, its protected API and the generated client."""

import base64
import html
from http.client import HTTPConnection
import json
import os
import re
import secrets
import subprocess
import time

from check_host import get, running, verify_docs


def exercise_api(port, private, key):
    def encode(value):
        return base64.urlsafe_b64encode(value).rstrip(b"=")

    def request(method, expected, permission, data=None, suffix="", scope="application", user="one", module="asset"):
        header = encode(b'{"alg":"RS256","typ":"at+jwt"}')
        payload = encode(json.dumps(dict(iss="craft-ui", aud="craft-catalog", sub=user, scope=scope,
                                         permission=permission, exp=int(time.time()) + 60)).encode())
        message = header + b"." + payload
        signature = subprocess.check_output(["openssl", "dgst", "-sha256", "-sign", str(key)], input=message)
        headers = {"Authorization": "Bearer " + (message + b"." + encode(signature)).decode(),
                   "Content-Type": "application/json"}
        client = HTTPConnection("127.0.0.1", port, timeout=15)
        try:
            client.request(method, "/api/modules/" + module + suffix, json.dumps(data) if data else None, headers)
            response = client.getresponse()
            body = response.read()
            assert response.status == expected, (method, expected, response.status, body[:300])
            if expected >= 400:
                assert "application/problem+json" in response.getheader("Content-Type", "")
            return json.loads(body) if body else None
        finally:
            client.close()

    key.write_bytes(private)
    try:
        get(port, "/health/ready", 200)
        get(port, "/api/modules/asset", 401)
        request("GET", 403, "asset.read", scope="tenant:wrong")
        request("GET", 403, "supplier.read")
        request("GET", 400, "asset.read", suffix="?size=101")
        draft = dict(name="Drill", category="Tools", unitPrice=25, active=True)
        request("POST", 403, "asset.read", draft)
        assert "Name" in request("POST", 400, "asset.write", dict(draft, name=" "))["errors"]
        row = request("POST", 200, "asset.write", draft)
        path = f"/{row['id']}?revision=1"
        assert request("GET", 200, "asset.read", suffix="?search=drill")["items"] == [row]
        assert request("GET", 200, "supplier.read", module="supplier")["total"] == 0
        assert request("GET", 200, "asset.read", user="two")["total"] == 0
        request("DELETE", 404, "asset.write", suffix=path, user="two")
        request("PUT", 200, "asset.write", dict(draft, name="Saw"), path)
        request("DELETE", 409, "asset.write", suffix=path)
        request("DELETE", 204, "asset.write", suffix=path[:-1] + "2")
        order = dict(reference="PO-100", vendor="Workshop")
        master = request("POST", 200, "purchaseorder.write", order, module="purchaseorder")
        path = f"/{master['id']}/details"
        line = dict(item="Wrench", quantity=2, price=12.5)

        def lines(method, status, permission="purchaseorder.write", data=None, suffix="", user="one"):
            return request(method, status, permission, data, path + suffix, user=user, module="purchaseorder")

        lines("POST", 403, "purchaseorder.read", line)
        lines("POST", 404, data=line, user="two")
        assert "Quantity" in lines("POST", 400, data=dict(line, quantity=5000))["errors"]
        saved = lines("POST", 200, data=line)
        assert lines("GET", 200, "purchaseorder.read", user="two")["total"] == 0
        assert lines("GET", 200, "purchaseorder.read", suffix="?search=wrench&sort=Quantity")["items"] == [saved]
        item = f"/{saved['id']}?revision=1"
        lines("PUT", 200, data=dict(line, quantity=3), suffix=item)
        lines("DELETE", 409, suffix=item)
        parent = f"/{master['id']}?revision=1"
        request("DELETE", 409, "purchaseorder.write", suffix=parent, module="purchaseorder")
        lines("DELETE", 204, suffix=item[:-1] + "2")
        request("DELETE", 204, "purchaseorder.write", suffix=parent, module="purchaseorder")
    finally:
        key.unlink()


def exercise_browser(port, ui):
    from playwright.sync_api import sync_playwright

    origin = f"http://127.0.0.1:{port}"
    with sync_playwright() as engine:
        browser = engine.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        page = browser.new_page()
        page.set_default_timeout(20000)
        email, password = "member@example.com", secrets.token_hex(16) + "Zz9!"
        for action in ("Register", "Login"):
            page.goto(origin + "/Account/" + action)
            page.locator('[name="Input.Email"]').fill(email)
            page.locator('[name="Input.Password"]').fill(password)
            if action == "Register":
                page.locator('[name="Input.ConfirmPassword"]').fill(password)
            page.locator("main button[type=submit]").first.click()
            if action == "Register":
                page.get_by_text("Check your email", exact=False).first.wait_for()
                message, = (ui / "App_Data/mail").glob("*.html")
                url = html.unescape(re.search(r'href="([^"]+)"', message.read_text())[1])
                assert url.startswith(origin + "/Account/ConfirmEmail?")
                page.goto(url)
            else:
                page.locator('a[href="workspace"]').first.wait_for()

        page.goto(origin + "/workspace?view=supplier")
        page.locator(".workbench[data-ready=true]").wait_for()
        page.get_by_role("button", name="New Supplier", exact=True).click()
        page.get_by_role("textbox", name="Name", exact=True).fill("Northwind")
        page.get_by_role("textbox", name="Category", exact=True).fill("Tools")
        page.get_by_role("button", name="Save", exact=True).click()
        page.get_by_role("button", name="View Northwind").wait_for()
        page.reload()
        page.get_by_role("button", name="View Northwind").wait_for()
        page.goto(origin + "/workspace?view=purchaseorder")
        page.locator(".workbench[data-ready=true]").wait_for()

        def click(label):
            page.get_by_role("button", name=label, exact=True).click()

        click("New PurchaseOrder")
        page.get_by_role("textbox", name="Reference", exact=True).fill("PO-123")
        page.get_by_role("textbox", name="Vendor", exact=True).fill("Workshop")
        click("Save")
        page.get_by_role("textbox", name="Find in PurchaseOrder records").fill("PO-123")
        page.get_by_role("list", name="Find in PurchaseOrder records").get_by_role("button").click()
        click("New OrderLine")
        page.get_by_role("textbox", name="Item", exact=True).fill("Milling bit")
        page.locator("input").and_(page.get_by_label("Quantity", exact=True)).filter(visible=True).fill("2")
        page.locator("input").and_(page.get_by_label("Price", exact=True)).filter(visible=True).fill("30000")
        click("Save")
        page.get_by_text("Line total cannot exceed 50,000.", exact=False).first.wait_for()
        page.locator("input").and_(page.get_by_label("Price", exact=True)).filter(visible=True).fill("25")
        click("Save")
        click("Edit Milling bit")
        page.get_by_role("textbox", name="Item", exact=True).fill("New milling bit")
        click("Save")
        page.get_by_role("button", name="View New milling bit").wait_for()
        page.reload()
        page.locator(".workbench[data-ready=true]").wait_for()
        click("View PO-123")
        click("View New milling bit")
        page.get_by_role("heading", name="OrderLine details").wait_for()
        browser.close()


def verify_enterprise(home, dotnet, env, generate):
    root = home / "Trail.Enterprise"
    dotnet("new", "craft-enterprise", "-o", str(root))
    generate(root)
    dotnet("build", str(root), "-c", "Release", "--no-restore")
    tests = ["dotnet", "run", "--project", str(root / "Tests"), "-c", "Release", "--no-build"]
    subprocess.run(tests, env=env, check=True)
    for provider in ("SqlServer", "PostgreSQL"):
        if connection := env.get("CRAFT_RECORDS_" + provider.upper()):
            subprocess.run(tests, env=dict(env, TEST_PROVIDER=provider, TEST_CONNECTION=connection), check=True)

    api, ui = [root / project / "bin/Release/net11.0/publish" for project in ("Api", "UI")]
    for project in ("Api", "UI"):
        dotnet("publish", str(root / project), "-c", "Release", "--no-build")
    private = subprocess.check_output(["openssl", "genpkey", "-algorithm", "RSA",
                                       "-pkeyopt", "rsa_keygen_bits:2048"], stderr=subprocess.DEVNULL)
    public = subprocess.check_output(["openssl", "pkey", "-pubout", "-outform", "DER"], input=private)
    settings = dict(env, ASPNETCORE_ENVIRONMENT="Development", DOTNET_ENVIRONMENT="Development")
    database = dict(Records__Provider="Sqlite", ConnectionStrings__Records=f"Data Source={home / 'records.db'}")
    subprocess.run(["dotnet", "Api.dll", "--migrate"], env=dict(env, **database), cwd=api, check=True)
    with running(api / "Api.dll", dict(settings, **database, Catalog__PublicKey=base64.b64encode(public).decode())) as port:
        exercise_api(port, private, home / "development.pem")
        settings["Catalog__SigningKey"] = b"".join(private.splitlines()[1:-1]).decode()
        settings["Services__api__http__0"] = f"http://127.0.0.1:{port}"
        with running(ui / "UI.dll", settings) as ui_port:
            verify_docs(ui_port)
            if env.get("CRAFT_SHELL_BROWSER"):
                exercise_browser(ui_port, ui)
    print("Enterprise verified", flush=True)
