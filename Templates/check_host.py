"""Verify generated hosts on loopback with isolated startup settings."""

from contextlib import contextmanager
from http.client import HTTPConnection
from pathlib import Path
import re
import subprocess
import time


@contextmanager
def running(app, env):
    log = app.parent / "startup.log"
    with log.open("w") as output, subprocess.Popen(
        ["dotnet", app.name, "--urls", "http://127.0.0.1:0"], cwd=app.parent,
        env=env, stdout=output, stderr=subprocess.STDOUT
    ) as process:
        try:
            deadline = time.monotonic() + 40
            while process.poll() is None and time.monotonic() < deadline:
                match = re.search(r"Now listening on: http://127.0.0.1:(\d+)", log.read_text())
                if match:
                    yield int(match[1])
                    return
                time.sleep(.1)
            raise RuntimeError(log.read_text())
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()


def get(port, path, status):
    client = HTTPConnection("127.0.0.1", port, timeout=15)
    try:
        client.request("GET", path)
        response = client.getresponse()
        body = response.read().decode()
        if response.status != status:
            raise RuntimeError(f"{path} returned {response.status} instead of {status}")
        return response.headers, body
    finally:
        client.close()


def verify_docs(port):
    for path, title in (("", "Build with Craft"), ("/components", "Component explorer"),
                        ("/design", "Design tokens"), ("/guides", "Application guides"),
                        ("/infrastructure", "Infrastructure"), ("/reference", "API and CLI")):
        _, body = get(port, "/docs" + path, 200)
        if f"<h1>{title}</h1>" not in body:
            raise RuntimeError(f"Missing developer page {path}, headings {re.findall(r'<h1>.*?</h1>', body)}")
    for asset in ("css", "js"):
        get(port, "/craft-docs." + asset, 200)


def verify_host(app: Path, env, full):
    settings = dict(env, Application__Name="Test workspace", Application__Dark="true",
                    Application__Compact="true", DOTNET_ENVIRONMENT="Development",
                    ASPNETCORE_ENVIRONMENT="Development")
    with running(app, settings) as port:
        _, body = get(port, "/", 200)
        for value in ("Test workspace", 'data-craft-theme="dark"', 'data-craft-density="compact"'):
            if value not in body:
                raise RuntimeError(f"Missing configuration override {value}")
        if get(port, "/health/live", 200)[1] != "Healthy":
            raise RuntimeError("Unexpected liveness response")
        verify_docs(port)
        get(port, "/requests", 200)
        if "View work orders" not in get(port, "/shell", 200)[1]:
            raise RuntimeError("Workspace preview missing")
        get(port, "/unknown", 404)

    if not full:
        return

    production = dict(settings, DOTNET_ENVIRONMENT="Production", ASPNETCORE_ENVIRONMENT="Production",
                      Application__HttpsPort="7443")
    with running(app, production) as port:
        headers, _ = get(port, "/requests?test=1", 307)
        if headers["Location"] != "https://127.0.0.1:7443/requests?test=1":
            raise RuntimeError("Incorrect production redirect")

    for key, value in [("Name", " "), ("HttpsPort", "70000"), ("UnknownSetting", "invalid")]:
        result = subprocess.run(["dotnet", app.name, "--urls", "http://127.0.0.1:0"], cwd=app.parent,
                                env={**production, f"Application__{key}": value},
                                text=True, capture_output=True, timeout=30)
        if result.returncode == 0 or key not in result.stdout + result.stderr:
            raise RuntimeError(f"Expected startup rejection of {key}")
