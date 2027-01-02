"""Exercise the published Identity hosts with disposable accounts and real cookies."""

from contextlib import ExitStack
import base64
import hmac
import html
import os
import time
from http.cookiejar import CookieJar
from pathlib import Path
import re
import secrets
import subprocess
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import build_opener, HTTPCookieProcessor

from check_host import get, running, verify_docs
from verify_modules import api, exercise_api, exercise_inventory, exercise_sharing


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def exercise(port, root, aspire, app, settings):
    origin = f"http://127.0.0.1:{port}"
    browser = build_opener(HTTPCookieProcessor(CookieJar()))

    def visit(path, data=None):
        with browser.open(origin + path, data, timeout=20) as response:
            return response.read().decode()

    def post(path, handler, **fields):
        page = visit(path if handler else "/Account/Manage")
        token = re.search(r'name="__RequestVerificationToken" value="([^"]+)"', page)[1]
        form = {"__RequestVerificationToken": html.unescape(token)}
        if handler:
            form["_handler"] = handler
        form.update(fields)
        return visit(path, urlencode(form).encode())

    for path in ("/administration", "/workspace", "/Account/Manage", "/Account/Manage/Sessions"):
        headers, _ = get(port, path, 302)
        require("/Account/Login" in headers["Location"], f"Unprotected route {path}")
    get(port, "/_content/Craft.CSS/craft.css", 200)
    get(port, "/health/live", 200)
    verify_docs(port)
    get(port, "/api/modules/product", 401)
    get(port, "/App_Data/accounts.db", 404)

    email = "member@example.com"
    password = secrets.token_hex(16) + "Zz9!"
    credentials = {"Input.Email": email, "Input.Password": password}
    page = post("/Account/Register", "register", **credentials, **{"Input.ConfirmPassword": password})
    require("Check your email" in page and "userId=" not in page, "Registration leaked a link or failed")
    require("Log out" not in post("/Account/Login", "login", **credentials), "Unconfirmed login")
    message, = (root / "App_Data/mail").glob("*.html")
    get(port, "/App_Data/mail/" + message.name, 404)
    url = html.unescape(re.search(r'href="([^"]+)"', message.read_text())[1])
    require(url.startswith(origin + "/Account/ConfirmEmail?"), "Unexpected confirmation URL")
    visit(url.removeprefix(origin))
    require("Log out" in post("/Account/Login", "login", **credentials), "Login failed")
    workspace = visit("/workspace")
    require("Sessions" in workspace and ("Equipment" in workspace) == aspire, "Wrong workspace or API wiring")
    require("Administration" not in workspace and "Access denied" in visit("/administration"),
            "Member was allowed to administer")
    exercise_api(browser, origin)
    fixture = exercise_inventory(browser, origin)
    operator = re.search(r"Account ID <code>([^<]+)", workspace)[1]
    subprocess.run(["dotnet", app.name, "--provision", operator, "administrator"],
                   env=settings, cwd=root, check=True, timeout=30)
    require("Administration" in visit("/") and "Access history" in visit("/administration"),
            "Provisioning did not take effect")

    require("Save settings" in visit("/workspace?view=settings"), "Missing administrator settings")
    if os.getenv("CRAFT_SHELL_BROWSER") == "1":
        for i in range(22):
            for table in ("Category", "Supplier"):
                api(browser, origin, "POST", body=dict(table=table, action="save", values={"Name": f"ZZ{i:02}"},
                    id="00000000-0000-0000-0000-000000000000", revision=0), module="inventory")
        from verify_shell import verify_shell
        verify_shell(origin, email, password, root / "App_Data/accounts.db", operator)
        require("Check exit lights" in visit("/workspace"), "Missing saved order")

    owner = browser
    browser = build_opener(HTTPCookieProcessor(CookieJar()))
    second = {**credentials, "Input.Email": "reviewer@example.com"}
    post("/Account/Register", "register", **second, **{"Input.ConfirmPassword": password})
    invitation, = set((root / "App_Data/mail").glob("*.html")) - {message}
    link = html.unescape(re.search(r'href="([^"]+)"', invitation.read_text())[1])
    visit(link.removeprefix(origin))
    post("/Account/Login", "login", **second)
    target = re.search(r"Account ID <code>([^<]+)", visit("/workspace"))[1]
    settings_page = visit("/workspace?view=settings")
    require(all(label not in settings_page for label in (
        "Save settings", "Feature availability", "Purchase approval", "Document review")),
            "Member saw application settings")
    if os.getenv("CRAFT_SHELL_BROWSER") == "1":
        member = visit("/workspace?view=orders")
        require("Field services" in member and "New work orders are paused" in member, "Shared settings missing")
        require("Check exit lights" not in member and "Check exit lights" not in visit("/workspace?view=inbox"),
                "Another account saw a private order or notification")
        require('data-craft-theme="dark"' not in member, "Appearance crossed accounts")
        require('lang="en-US"' in member, "Workspace language missing on second account")
    require(api(browser, origin, "GET")["totalCount"] == 0, "Generated records crossed accounts")
    require(api(browser, origin, "GET", "?table=Product", module="inventory")["items"] == [], "Inventory crossed accounts")
    exercise_sharing(owner, browser, origin, operator, target, fixture)
    if not aspire and os.getenv("CRAFT_INVENTORY_BENCHMARK"):
        from benchmark_inventory import benchmark
        benchmark(owner, origin, root, operator, int(os.environ["CRAFT_INVENTORY_BENCHMARK"]))
    reviewer = browser
    browser = owner
    admin = "/administration"
    matches = post(admin, "search", Search=second["Input.Email"])
    require(second["Input.Email"] in matches and email not in matches, "Account search failed")
    handler = "assign-" + target
    require("No changes saved" in post(admin, handler, Role="administrator", Revision=0),
            "Privileged role was delegable")
    page = post(admin, handler, Role="auditor", Revision=0)
    require("Access updated" in page and "auditor" in page, "Assignment failed")
    require("No changes saved" in post(admin, handler, Role="suspended", Revision=0),
            "Stale form overwrote the assignment")
    revision = re.search(r'name="Revision" value="(\d+)"', page)[1]
    browser = reviewer
    api(browser, origin, "POST", body={}, expected=403)
    api(browser, origin, "POST", body={}, expected=403, module="inventory")
    audit = visit(admin)
    require("Access history" in audit and "Update access" not in audit and email not in audit,
            "Incorrect auditor permissions")
    browser = owner
    require("Access updated" in post(admin, handler, Role="suspended", Revision=revision), "Suspension failed")
    browser = reviewer
    require("Access denied" in visit(admin) and "access is unavailable" in visit("/workspace"),
            "Suspended account retained access")
    browser = owner
    require("Add a new passkey" in visit("/Account/Manage/Passkeys"), "Passkeys missing")
    try:
        visit("/Account/Manage/Sessions", b"_handler=sessions")
    except HTTPError as error:
        require(error.code == 400, "Unexpected antiforgery failure")
    else:
        raise RuntimeError("Accepted a session change without a token")
    require("have been revoked" in post("/Account/Manage/Sessions", "sessions"), "Session update failed")
    # Use the newly created test account's setup key as a local authenticator.
    setup = "/Account/Manage/EnableAuthenticator"
    key = re.search(r"<kbd>([^<]+)</kbd>", visit(setup))[1].replace(" ", "").upper()
    step = int(time.time() // 30).to_bytes(8, "big")
    digest = hmac.digest(base64.b32decode(key), step, "sha1")
    offset = digest[-1] & 15
    value = int.from_bytes(digest[offset:offset + 4], "big") & 0x7fffffff
    page = post(setup, "send-code", **{"Input.Code": f"{value % 1000000:06d}"})
    codes = re.findall(r'<code class="recovery-code">([^<]+)</code>', page)
    require(len(codes) == 10, "Authenticator setup failed")
    post("/Account/Logout", None, returnUrl="")
    require("Input.TwoFactorCode" in post("/Account/Login", "login", **credentials), "Missing 2FA challenge")
    post("/Account/LoginWithRecoveryCode", "login-with-recovery-code", **{"Input.RecoveryCode": codes[0]})
    require("Sessions" in visit("/workspace"), "Recovery login failed")
    post("/Account/Logout", None, returnUrl="")
    require("Log in" in visit("/workspace") and "Sessions" not in visit("/workspace"), "Logout failed")

    tenant = dict(settings, Tenant="east")
    with running(app, tenant) as other:
        origin = f"http://127.0.0.1:{other}"
        browser = build_opener(HTTPCookieProcessor(CookieJar()))
        post("/Account/Login", "login", **second)
        require("access is unavailable" in visit("/workspace"), "Unassigned tenant allowed access")
        subprocess.run(["dotnet", app.name, "--provision", target, "auditor"],
                       env=tenant, cwd=root, check=True, timeout=30)
        require("Field services" not in visit("/workspace?view=orders"), "Workspace settings crossed scopes")
        history = visit("/administration")
        require("tenant:east" in history and operator not in history and "Access history" in history,
                "Cross-scope audit data")
        if aspire:
            require("catalog is unavailable" in visit("/workspace"), "API accepted a different tenant")

    browser = reviewer
    origin = f"http://127.0.0.1:{port}"
    require("access is unavailable" in visit("/workspace"), "Tenant role escaped its scope")


def verify_upgrade(root, app, settings):
    """Recreate pre-v2 storage on a disposable copy, then upgrade through the real operator command."""
    import sqlite3
    from contextlib import closing

    target = root / "upgrade.db"
    template = Path(__file__).resolve().parents[1] / "Tools/Craft.Cli/Files/RelatedUpgrade.tpl"
    down = template.read_text().split("void Down", 1)[1].split('"""')[1].replace("__Entity__", "Inventory")
    rows = "SELECT Id,Revision,json_remove(Document,'$.SchemaVersion') FROM Module_Inventory ORDER BY Id"
    links = "SELECT * FROM Module_Inventory_Links ORDER BY Source,Field,Target"
    with closing(sqlite3.connect(root / "App_Data/accounts.db")) as source, closing(sqlite3.connect(target)) as copy:
        source.backup(copy)
        expected = copy.execute(rows).fetchall()
        references = copy.execute(links).fetchall()
        assert expected and references
        history = "SELECT * FROM Module_Inventory_History ORDER BY Sequence"
        events = copy.execute(history).fetchall()
        assert events
        backup = root / "restore.db"
        with closing(sqlite3.connect(backup)) as restored:
            copy.backup(restored)
            assert restored.execute("PRAGMA integrity_check").fetchone() == ("ok",)
            assert restored.execute(rows).fetchall() == expected
            assert restored.execute(history).fetchall() == events
            assert restored.execute(links).fetchall() == references

        copy.execute("DROP TABLE Module_Inventory_History")
        copy.execute("DELETE FROM __EFMigrationsHistory WHERE MigrationId='20261231000004_History_Inventory'")
        copy.commit()
        # Interrupt an upgrade after its first DDL statement and verify a clean retry.
        step = template.with_name("RelatedHistory.tpl").read_text().split('"""')[1].replace("__Entity__", "Inventory")
        copy.execute("BEGIN IMMEDIATE")
        copy.execute(step.split(";")[0])
        copy.rollback()
        assert not copy.execute("SELECT 1 FROM sqlite_master WHERE name='Module_Inventory_History'").fetchone()
        copy.executescript(down)
        copy.execute("DELETE FROM __EFMigrationsHistory WHERE MigrationId='20261231000003_Indexed_Inventory'")
        copy.commit()
        assert copy.execute(rows).fetchall() == expected

    environment = dict(settings, ConnectionStrings__Accounts=f"Data Source={target}")
    subprocess.run(["dotnet", app.name, "--migrate"], env=environment, cwd=root, check=True, timeout=60)
    with closing(sqlite3.connect(target)) as copy:
        assert copy.execute(rows).fetchall() == expected
        assert copy.execute(links).fetchall() == references
        assert copy.execute("SELECT COUNT(*) FROM Module_Inventory WHERE json_extract(Document,'$.SchemaVersion')=2").fetchone()[0] == len(expected)
        assert not copy.execute("PRAGMA foreign_key_check").fetchall()
        assert not copy.execute(history).fetchall()
        assert copy.execute("PRAGMA integrity_check").fetchone() == ("ok",)
    subprocess.run(["dotnet", app.name, "--migrate"], env=environment, cwd=root, check=True, timeout=60)


def verify_accounts(home, dotnet, env, aspire, generate):
    name = "Trail.Suite" if aspire else "Trail.Accounts"
    project = home / name
    dotnet("new", "craft-aspire" if aspire else "craft-identity", "-n", name, "-o", str(project))
    require((project / ".gitignore").is_file() and not list(project.rglob("*.db")), "Unsafe template files")
    generate(project)
    dotnet("build", str(project), "-c", "Release")
    root = home / "publish" / name
    ui = project / "UI" if aspire else project
    dotnet("publish", str(ui), "-c", "Release", "-o", str(root))
    require(not list(root.rglob("*.nupkg")), "Unexpected published package feed")
    app = root / ("UI.dll" if aspire else name + ".dll")
    settings = dict(env, ASPNETCORE_ENVIRONMENT="Development", DOTNET_ENVIRONMENT="Development")
    with ExitStack() as hosts:
        if aspire:
            api = home / "publish" / "api"
            dotnet("publish", str(project / "Api"), "-c", "Release", "-o", str(api))
            private = subprocess.check_output(["openssl", "genpkey", "-algorithm", "RSA",
                                               "-pkeyopt", "rsa_keygen_bits:2048"], stderr=subprocess.DEVNULL)
            public = subprocess.check_output(["openssl", "pkey", "-pubout", "-outform", "DER"], input=private)
            api_env = dict(settings, Catalog__PublicKey=base64.b64encode(public).decode())
            settings["Catalog__SigningKey"] = b"".join(private.splitlines()[1:-1]).decode()
            port = hosts.enter_context(running(api / "Api.dll", api_env))
            get(port, "/api/services", 401)
            settings["Services__api__http__0"] = f"http://127.0.0.1:{port}"
        exercise(hosts.enter_context(running(app, settings)), root, aspire, app, settings)

    verify_upgrade(root, app, settings)
    production = dict(settings, ASPNETCORE_ENVIRONMENT="Production", DOTNET_ENVIRONMENT="Production")
    production["ConnectionStrings__Accounts"] = f"Data Source={root / 'production.db'}"
    subprocess.run(["dotnet", app.name, "--migrate"], env=production, cwd=root, check=True, timeout=45)
    require((root / "production.db").is_file(), "Migration command did not create the database")
    result = subprocess.run(["dotnet", app.name], env=production, cwd=root, capture_output=True,
                            text=True, timeout=25)
    require(result.returncode and "Invalid SMTP" in result.stdout + result.stderr,
            "Production started without SMTP")
    print(f"{name} verified", flush=True)
