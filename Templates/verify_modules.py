"""Exercise the installed tool, its generated files and the authenticated module API."""

import json
import os
from pathlib import Path
import subprocess
from urllib.error import HTTPError
from urllib.request import Request
from zipfile import ZipFile
import xml.etree.ElementTree as ET


def install(kit, version, home, env):
    tools = home / "tools"
    subprocess.run(["dotnet", "tool", "install", "Craft.Cli", "--tool-path", str(tools),
                    "--source", str(kit / "Tools"), "--version", version],
                   cwd=home, env=dict(env, NUGET_PACKAGES=str(home / "tool-cache")), check=True)

    def generate(project):
        def invoke(name, *args, ok=True):
            command = tools / ("craft.exe" if os.name == "nt" else "craft")
            result = subprocess.run([command, "generate", "module", name, *args], cwd=project, env=env,
                                    capture_output=True, text=True, timeout=30)
            if (result.returncode == 0) != ok:
                raise RuntimeError(f"Unexpected generator result for {name}: {result.stderr}")

        ui = project / "UI" if (project / "UI/UI.csproj").exists() else project
        inventory = ui / "Modules/Inventory"
        invoke("Inventory", "--inventory", "--dry-run")
        assert not inventory.exists()
        invoke("Inventory", "--inventory")
        extension = inventory / "User.cs"
        extension.write_text("// local extension")
        invoke("Inventory", "--inventory", "--regenerate")
        assert extension.read_text() == "// local extension"
        extension.unlink()
        if not (ui / "Administration").exists():
            sample = Path(__file__).resolve().parents[1] / "Samples/Craft.CSS.Showcase/Modules/Inventory"
            assert {file.name: file.read_text() for file in inventory.iterdir()} == {
                file.name: file.read_text() for file in sample.iterdir()}

        if project.name == "Trail.Dashboard":
            schema = project / "support.json"
            schema.write_text('[{"Name":"Ticket","Fields":[{"Name":"Code","Target":"Missing"}]}]')
            invoke("Support", "--schema", str(schema), ok=False)
            schema.write_text('[{"Name":"Ticket","Fields":[{"Name":"Code","Unique":true}]}]')
            invoke("Support", "--schema", str(schema))
            custom = project / "templates"
            custom.mkdir()
            original = (kit / "Tools/Templates/Module.tpl").read_text()
            (custom / "Module.tpl").write_text("// custom __Entity__\n" + original)
            invoke("Support", "--schema", str(schema), "--regenerate", "--templates", str(custom))
            module = ui / "Modules/Support/SupportModule.cs"
            generated = module.read_text()
            assert generated.startswith("// custom Support")
            module.write_text("// manual change")
            invoke("Support", "--schema", str(schema), "--regenerate", ok=False)
            assert module.read_text() == "// manual change"
            module.write_text(generated)

        product = ui / "Modules/Product"
        invoke("../Escape", ok=False)
        invoke("Orders", ok=False)
        invoke("Product", "--dry-run")
        assert not product.exists()
        invoke("Product")
        files = {path.name: path.read_bytes() for path in product.iterdir()}
        invoke("Product", ok=False)
        assert files == {path.name: path.read_bytes() for path in product.iterdir()}
        if (ui / "Administration").exists():
            assert "ProductApi.cs" in files and "CreateProduct.cs" in files
        else:
            reference = Path(__file__).resolve().parents[1] / "Samples/Craft.CSS.Showcase/Modules/Product"
            assert set(files) == {path.name for path in reference.iterdir()}
            for path in reference.iterdir():
                assert path.read_text() == (product / path.name).read_text(), f"Stale showcase file {path}"

        if ui != project or project.name == "Trail.Dashboard":
            with ZipFile(kit / "Tools/Craft.Entity.zip") as archive:
                item = ET.fromstring(archive.read("CraftEntity.vstemplate"))
                assert item.attrib["Type"] == "Item" and "Craft.ico" in archive.namelist()
                source = archive.read("Entity.cs").decode().replace("$safeitemname$", "Asset")
                source = source.replace("$rootnamespace$", "Business").replace("UnitPrice", "Cost")
                source = source.replace("public bool Active", "public int Quantity")
                source = source.replace("public long Revision", "[Display(AutoGenerateField = true)]\n    public DateOnly Purchased { get; set; }\n    public long Revision")
                source = source.replace("public long Id", "public string PrivateNote { get; set; } = \"\";\n    public long Id")
            entity = (project / "Domain" if ui != project else ui) / "Asset.cs"
            entity.write_text(source.replace("int Quantity", "object Quantity"))
            invoke("Asset", "--entity", str(entity), ok=False)
            assert not (ui / "Modules/Asset").exists()
            entity.write_text(source)
            invoke("Asset", "--entity", str(entity))
            contracts = (ui / "Modules/Asset/AssetContracts.cs").read_text()
            assert "PrivateNote" not in contracts and "decimal Cost" in contracts and "int Quantity" in contracts

    return generate


def api(browser, origin, method, path="", body=None, expected=200, csrf=True, module="product"):
    url = origin + "/api/modules/" + module
    headers = {"Content-Type": "application/json"}
    if method != "GET" and csrf:
        with browser.open(url + "/token", timeout=15) as response:
            headers["RequestVerificationToken"] = json.load(response)
    data = json.dumps(body).encode() if body is not None else None
    try:
        response = browser.open(Request(url + path, data, headers, method=method), timeout=20)
    except HTTPError as error:
        response = error
    with response:
        assert response.status == expected, f"{method} {path}: expected {expected}, got {response.status}"
        if expected == 200:
            return json.load(response)


def exercise_api(browser, origin):
    product = dict(name="Pump", category="Parts", unitPrice=15.75, active=True)
    api(browser, origin, "POST", body=product, csrf=False, expected=400)
    api(browser, origin, "POST", body=dict(product, unitPrice=-0.01), expected=400)
    api(browser, origin, "POST", body=product, expected=204)
    api(browser, origin, "POST", body=dict(product, name="Bolt"), expected=204)
    api(browser, origin, "GET", "?sort=Unknown", expected=400)
    api(browser, origin, "GET", "?size=101", expected=400)
    result = api(browser, origin, "GET", "?sort=Name&size=1&page=2&field=Category&filter=part")
    assert result["totalCount"] == 2 and result["items"][0]["name"] == "Pump"
    path = "/" + str(result["items"][0]["id"])
    assert api(browser, origin, "GET", path)["unitPrice"] == 15.75
    api(browser, origin, "PUT", path + "?revision=1", dict(product, name="Spare"), 204)
    api(browser, origin, "PUT", path + "?revision=1", product, 409)
    assert api(browser, origin, "GET", "?search=SPARE")["totalCount"] == 1
    api(browser, origin, "DELETE", path + "?revision=1", expected=409)
    api(browser, origin, "DELETE", path + "?revision=2", expected=204)
    api(browser, origin, "GET", path, expected=404)


def exercise_inventory(browser, origin):
    def change(table, values=None, row=None, action="save", expected=200, csrf=True):
        data = dict(table=table, action=action, values=values,
                    id=row["id"] if row else "00000000-0000-0000-0000-000000000000",
                    revision=row["revision"] if row else 0)
        return api(browser, origin, "POST", body=data, expected=expected, csrf=csrf, module="inventory")

    change("Category", {"Name": "Parts"}, csrf=False, expected=400)
    category = change("Category", {"Name": "Parts"})
    assert category["createdBy"] and category["revision"] == 1
    change("Category", {"Name": " parts "}, expected=400)
    north = change("Supplier", {"Name": "North"})
    south = change("Supplier", {"Name": "South"})
    warehouse = change("Warehouse", {"Name": "Main"})
    fields = dict(Sku="A1", Name="Bolt", Category=category["id"], Suppliers=north["id"] + "," + south["id"])
    change("Product", dict(fields, Category=south["id"]), expected=400)
    change("Product", dict(fields, Suppliers=north["id"] + "," + north["id"]), expected=400)
    product = change("Product", fields)
    change("Category", row=category, action="archive", expected=400)
    change("Supplier", row=south, action="archive", expected=400)
    receipt = dict(Reference="IN1", Product=product["id"], Warehouse=warehouse["id"], Quantity="5")
    change("StockTransaction", dict(receipt, Quantity="0"), expected=400)
    incoming = change("StockTransaction", receipt)
    change("StockTransaction", dict(receipt, Reference="OUT1", Quantity="-6"), expected=400)
    outgoing = change("StockTransaction", dict(receipt, Reference="OUT1", Quantity="-3"))
    change("StockTransaction", row=incoming, action="archive", expected=400)
    change("StockTransaction", dict(receipt, Quantity="2"), incoming, expected=400)
    archived = change("StockTransaction", row=outgoing, action="archive")
    assert archived["deleted"] and archived["revision"] == 2
    change("StockTransaction", row=outgoing, action="restore", expected=409)
    restored = change("StockTransaction", row=archived, action="restore")
    assert restored["deleted"] is None and restored["revision"] == 3
