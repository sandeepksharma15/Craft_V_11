"""Apply the showcase layout recipes to empty SDK apps and verify the published home pages."""

import os
from pathlib import Path
import subprocess
import tempfile

from check_host import get, running

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "Samples/Craft.CSS.Showcase/Layouts"
LIBRARY = ROOT / "Source/UI/Craft.Blazor.CSS/Craft.Blazor.CSS.csproj"


def verify(kind):
    with tempfile.TemporaryDirectory() as temp:
        app = Path(temp) / "MyDesk"

        def dotnet(*args):
            subprocess.run(["dotnet", *args], check=True, cwd=temp)

        dotnet("new", "blazor", "--empty", "--interactivity", "Server", "--all-interactive",
               "-n", "MyDesk", "-o", str(app), "--no-restore")
        dotnet("add", str(app / "MyDesk.csproj"), "reference", str(LIBRARY))
        components = app / "Components"
        root = components / "App.razor"
        page = root.read_text(encoding="utf-8-sig")
        index = page.index('<link rel="stylesheet"')
        link = '<link rel="stylesheet" href="_content/Craft.CSS/craft.css" />'
        root.write_text(page[:index] + link + "\n    " + page[index:], encoding="utf-8")
        with (app / "wwwroot/app.css").open("a") as css:
            css.write("\nbody { margin: 0; }\n")
        layout = components / "Layout/MainLayout.razor"
        previous = layout.read_text(encoding="utf-8-sig")
        error = previous[previous.index('<div id="blazor-error-ui"'):]
        layout.write_text((SOURCE / f"{kind}.razor").read_text(encoding="utf-8") + "\n" + error, encoding="utf-8")
        home = '@page "/"\n<PageTitle>Briefing</PageTitle>\n' + (SOURCE / "Briefing.razor").read_text(encoding="utf-8")
        (components / "Pages/Home.razor").write_text(home, encoding="utf-8")

        published = Path(temp) / "publish"
        dotnet("publish", str(app), "-c", "Release", "-o", str(published))
        env = dict(os.environ, DOTNET_ENVIRONMENT="Development", ASPNETCORE_ENVIRONMENT="Development")
        with running(published / "MyDesk.dll", env) as port:
            _, body = get(port, "/", 200)
            if "Departure checklist" not in body or "Fieldwork /" not in body or 'href="_content/Craft.CSS/craft.css"' not in body:
                raise RuntimeError(f"Missing page content or CSS in {kind}")
            get(port, "/_content/Craft.CSS/craft.css", 200)
        print(kind, "verified", flush=True)


if __name__ == "__main__":
    for name in ("Workbench", "Review", "Reader"):
        verify(name)
