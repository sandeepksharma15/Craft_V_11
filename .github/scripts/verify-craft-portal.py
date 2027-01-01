"""Verify portal navigation, theme download and the Razor a developer copies."""
import argparse
import os
from pathlib import Path
from runpy import run_path
import subprocess
from tempfile import TemporaryDirectory

from playwright.sync_api import expect, sync_playwright

root = Path(__file__).resolve().parents[2]
audit = run_path(str(Path(__file__).with_name("verify-craft-grid.py")))["audit"]
parser = argparse.ArgumentParser()
parser.add_argument("origin")
parser.add_argument("--axe")
args = parser.parse_args()
base = args.origin.rstrip("/") + "/docs"

with TemporaryDirectory() as temp, sync_playwright() as engine:
    browser = engine.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
    page = browser.new_page(permissions=["clipboard-read", "clipboard-write"])
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.set_default_timeout(10000)
    main = page.locator("#cd-main")
    code = main.locator("pre code").first

    def ready():
        page.locator(".cd[data-ready=true]").wait_for(timeout=10000)

    def visit(path):
        page.goto(base + path)
        ready()

    def check(title):
        audit(page, args.axe, title)
        page.set_viewport_size({"width": 360, "height": 800})
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), title
        page.set_viewport_size({"width": 1280, "height": 900})

    visit("")
    check("Developer portal")
    page.get_by_label("Search documentation").fill("OnMouseEnter")
    expect(main.get_by_role("heading", name="Search results")).to_be_visible()
    main.get_by_role("link", name="API and CLI").click()
    ready()
    expect(main.get_by_label("Filter reference")).to_have_value("OnMouseEnter")
    main.get_by_label("Filter reference").fill("CraftButton")
    expect(main.locator("summary").first).to_contain_text("CraftButton")
    main.locator("summary").first.click()
    expect(main.get_by_text("OnMouseEnter", exact=True).first).to_be_visible()
    check("Component parameters")
    main.get_by_role("link", name="Try CraftButton").click()
    ready()
    main.get_by_role("button", name="Save changes").click()
    expect(main.get_by_text("Clicks · 1")).to_be_visible()
    check("Component lab")
    selector = main.get_by_role("combobox", name="Component", exact=True)
    expect(selector.locator("option")).to_have_count(10)
    samples = Path(temp)
    for name in selector.locator("option").all_text_contents():
        selector.select_option(label=name)
        expect(code).to_contain_text("<" + name)
        label = main.get_by_label("Label", exact=True)
        label.fill('Crew "A" <test> @field')
        expect(code).to_contain_text("field")
        (samples / (name + "Demo.razor")).write_text(code.inner_text())
    main.get_by_role("button", name="Copy code").click()
    expect(main.get_by_text("Copied", exact=True)).to_be_visible()
    assert page.evaluate("navigator.clipboard.readText()") == code.inner_text()
    visit("/design")
    expect(main.get_by_text("314 of 314 stylesheet defaults")).to_be_visible()
    main.get_by_role("button", name="Indigo", exact=True).click()
    expect(code).to_contain_text("#384698")
    expect(main.get_by_role("button", name="Send request")).to_have_css("background-color", "rgb(56, 70, 152)")
    main.get_by_label("Filter tokens").fill("--craft-button-radius")
    expect(main.get_by_text("--craft-button-radius", exact=True)).to_be_visible()
    check("Design tokens")
    with page.expect_download() as download:
        main.get_by_role("link", name="Download craft.config.css").click()
    assert download.value.suggested_filename == "craft.config.css"
    assert download.value.path().read_text().strip() == code.inner_text().strip()
    visit("/guides")
    main.get_by_role("combobox", name="Starter", exact=True).select_option(label="Aspire")
    expect(main.get_by_text("dotnet run --project TrailDesk/AppHost", exact=False)).to_be_visible()
    (samples / "Home.razor").write_text(main.locator("pre code").nth(2).inner_text())
    main.get_by_role("combobox", name="Starter", exact=True).select_option(label="Enterprise")
    expect(main.get_by_text("dotnet new craft-enterprise", exact=False)).to_be_visible()
    expect(main.get_by_text("craft generate module Supplier", exact=False)).to_be_visible()
    expect(main.get_by_text("--detail Domain/Purchasing/OrderLine.cs", exact=False)).to_be_visible()
    check("Application guide")
    visit("/infrastructure")
    main.locator("summary").first.click()
    expect(code).to_contain_text("AddCraftRepositories")
    check("Infrastructure recipes")
    visit("/reference?q=--schema")
    main.locator("summary").filter(has_text="--schema").click()
    expect(main.get_by_text("craft generate module Purchasing", exact=False)).to_be_visible()
    assert not errors, errors
    browser.close()

    library = root / "Source/UI/Craft.Blazor.CSS/Craft.Blazor.CSS.csproj"
    (samples / "Examples.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk.Razor">
      <PropertyGroup>
        <TargetFramework>net11.0</TargetFramework>
        <ImplicitUsings>enable</ImplicitUsings>
      </PropertyGroup>
      <ItemGroup>
        <FrameworkReference Include="Microsoft.AspNetCore.App" />
        <ProjectReference Include="{library}" />
      </ItemGroup>
    </Project>""")
    subprocess.run(["dotnet", "build", "-c", "Release", "-warnaserror"], cwd=temp, check=True)
    print("Developer examples compiled")
