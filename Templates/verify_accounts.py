"""Exercise the published Identity hosts with disposable accounts and real cookies."""

from contextlib import ExitStack
import base64
import hmac
import html
import time
from http.cookiejar import CookieJar
import re
import secrets
import subprocess
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import build_opener, HTTPCookieProcessor

from check_host import get, running


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def exercise(port, root, aspire):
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

    for path in ("/workspace", "/Account/Manage", "/Account/Manage/Sessions"):
        headers, _ = get(port, path, 302)
        require("/Account/Login" in headers["Location"], f"Unprotected route {path}")
    get(port, "/_content/Craft.CSS/craft.css", 200)
    get(port, "/health/live", 200)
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


def verify_accounts(home, dotnet, env, aspire):
    name = "Trail.Suite" if aspire else "Trail.Accounts"
    project = home / name
    dotnet("new", "craft-aspire" if aspire else "craft-identity", "-n", name, "-o", str(project))
    require((project / ".gitignore").is_file() and not list(project.rglob("*.db")), "Unsafe template files")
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
            port = hosts.enter_context(running(api / "Api.dll", settings))
            settings["Services__api__http__0"] = f"http://127.0.0.1:{port}"
        exercise(hosts.enter_context(running(app, settings)), root, aspire)

    production = dict(settings, ASPNETCORE_ENVIRONMENT="Production", DOTNET_ENVIRONMENT="Production")
    production["ConnectionStrings__Accounts"] = f"Data Source={root / 'production.db'}"
    subprocess.run(["dotnet", app.name, "--migrate"], env=production, cwd=root, check=True, timeout=45)
    require((root / "production.db").is_file(), "Migration command did not create the database")
    result = subprocess.run(["dotnet", app.name], env=production, cwd=root, capture_output=True,
                            text=True, timeout=25)
    require(result.returncode and "Invalid SMTP" in result.stdout + result.stderr,
            "Production started without SMTP")
    print(f"{name} verified", flush=True)
