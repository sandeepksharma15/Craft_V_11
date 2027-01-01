"""Exercise the installed tool, its generated files and the authenticated module API."""

import json
import os
from pathlib import Path
import subprocess
from urllib.error import HTTPError
from urllib.request import Request
from zipfile import ZipFile
import xml.etree.ElementTree as ET


def check_schemas(project, invoke):
    schema = project / "support.json"
    table = {"Name": "Ticket", "Fields": [{"Name": "Code", "Unique": True}]}

    def generate(tables, *args, ok=True):
        schema.write_text(json.dumps(tables))
        return invoke("Support", "--schema", str(schema), *args, ok=ok)

    cycle = [{"Name": name, "Fields": [{"Name": "Code"}, {"Name": "Link", "Target": target}]}
             for name, target in (("Buyer", "Vendor"), ("Vendor", "Order"), ("Order", "Buyer"))]
    cycle[1]["Fields"][1]["Many"] = True
    assert "Required lookup cycle" in generate(cycle, ok=False)
    assert "Required lookup cycle" in generate(cycle, "--dry-run", ok=False)
    cycle[0]["Fields"][1]["Required"] = False
    generate(cycle, "--dry-run")
    generate([table])
    folder = project / "Modules/Support"
    manifest = folder / ".craft-files"
    # Exercise the original hash-only format with the schema embedded in Rules.cs.
    manifest.write_text(manifest.read_text().split("\n", 1)[1])

    def snapshot():
        return {file.name: file.read_bytes() for file in folder.iterdir()}

    def rejected(change):
        before = snapshot()
        for options in (["--regenerate"], ["--regenerate", "--dry-run"]):
            assert "Incompatible schema" in generate([change], *options, ok=False)
            assert before == snapshot()

    rejected(dict(table, Name="Issue"))
    generate([table], "--regenerate")
    assert manifest.read_text().startswith("craft-schema-v1 ")
    rejected(dict(table, Fields=[{"Name": "Reference"}]))
    rejected(dict(table, Fields=[{"Name": "Code", "Length": 10}]))
    rejected(dict(table, Fields=table["Fields"] + [{"Name": "Note"}]))
    optional = dict(table, Fields=table["Fields"] + [{"Name": "Note", "Required": False}])
    generate([optional], "--regenerate")
    rejected(table)
    schema.write_text(json.dumps([optional]))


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

            return result.stderr

        ui = project / "UI" if (project / "UI/UI.csproj").exists() else project
        if (project / "Api/RecordApi.cs").exists():
            invoke("Supplier", "--dry-run")
            assert not list(project.glob("*/Modules/Supplier"))
            invoke("Supplier", "--inventory", ok=False)
            invoke("Asset", ok=False)
            invoke("Supplier")
            invoke("SUPPLIER", ok=False)
            assert len(list(project.glob("*/Modules/Supplier/*"))) == 9
            invoke("Supplier", "--regenerate")
            purchasing = project / "Domain/Purchasing"
            options = ["--entity", str(purchasing / "PurchaseOrder.cs"),
                       "--detail", str(purchasing / "OrderLine.cs"), "--regenerate"]
            invoke("PurchaseOrder", *options, "--dry-run")
            extension = project / "Contracts/Purchasing/OrderLineRules.cs"
            original = extension.read_bytes()
            invoke("PurchaseOrder", *options)
            assert extension.read_bytes() == original

            def snapshot():
                return {path: path.read_bytes() for path in project.glob("*/Modules/PurchaseOrder/*")}

            edited = project / "Infrastructure/Modules/PurchaseOrder/OrderLineRepository.cs"
            content = edited.read_bytes()
            edited.write_bytes(content + b"// local changes")
            expected = snapshot()
            invoke("PurchaseOrder", *options, ok=False)
            assert snapshot() == expected
            edited.write_bytes(content)
            model = purchasing / "OrderLine.cs"
            source = model.read_text()
            model.write_text(source.replace("int Quantity", "long Quantity"))
            expected = snapshot()
            invoke("PurchaseOrder", *options, ok=False)
            assert snapshot() == expected
            model.write_text(source.replace("10000)", "9999)"))
            invoke("PurchaseOrder", *options)
            assert "9999)" in (project / "Contracts/Modules/PurchaseOrder/OrderLineContracts.cs").read_text()
            model.write_text(source)
            invoke("PurchaseOrder", *options)
            assert snapshot() == expected

            part = project / "Domain/Part.cs"
            part.write_text((purchasing / "PurchaseOrder.cs").read_text().replace("PurchaseOrder", "Part"))
            assert "already mapped" in invoke("Part", "--entity", str(part), "--detail",
                                              str(purchasing / "OrderLine.cs"), ok=False)
            invoke("Part", "--entity", str(part))
            invoke("Part", "--entity", str(part), "--regenerate")
            return

        inventory = ui / "Modules/Inventory"
        invoke("Inventory", "--inventory", "--dry-run")
        assert not inventory.exists()
        invoke("Inventory", "--inventory")
        if (ui / "Administration").exists():
            # Simulate the previous file set and ensure an unrelated file is never overwritten.
            upgrade = inventory / "UpgradeInventoryV3.cs"
            manifest = inventory / ".craft-files"
            manifest.write_text("".join(line for line in manifest.read_text().splitlines(True)
                                        if not line.endswith(" UpgradeInventoryV3.cs\n")))
            upgrade.write_text("// manual migration")
            invoke("Inventory", "--inventory", "--regenerate", ok=False)
            assert upgrade.read_text() == "// manual migration"
            upgrade.unlink()
            invoke("Inventory", "--inventory", "--regenerate", "--dry-run")
            assert not upgrade.exists()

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
            check_schemas(project, invoke)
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
        assert response.status in (expected if isinstance(expected, tuple) else (expected,)), f"{method} {path}: expected {expected}, got {response.status}"
        expected = response.status
        if expected in (400, 404, 409):
            assert response.headers.get_content_type() == "application/problem+json"
            problem = json.load(response)
            assert problem["status"] == expected and problem["code"].startswith("module.")
            return problem
        if expected == 200:
            return json.load(response)


def exercise_api(browser, origin):
    product = dict(name="Pump", category="Parts", unitPrice=15.75, active=True)
    api(browser, origin, "POST", body=product, csrf=False, expected=400)
    invalid = api(browser, origin, "POST", body=dict(product, unitPrice=-0.01), expected=400)
    assert "UnitPrice" in invalid["errors"]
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
    duplicate = change("Product", fields, expected=400)
    assert duplicate["code"] == "module.duplicate" and duplicate["errors"]["Sku"] == ["Sku is already in use."]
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
    conflict = change("StockTransaction", row=outgoing, action="restore", expected=409)
    assert conflict["code"] == "module.conflict" and conflict["detail"]
    restored = change("StockTransaction", row=archived, action="restore")
    assert restored["deleted"] is None and restored["revision"] == 3
    other = change("Warehouse", {"Name": "Remote"})
    change("StockTransaction", dict(receipt, Warehouse=other["id"]), incoming, expected=400)
    read = lambda path: api(browser, origin, "GET", path, module="inventory")
    api(browser, origin, "GET", "?table=Product&size=101", expected=400, module="inventory")
    api(browser, origin, "GET", "?table=Product&sort=Invalid", expected=400, module="inventory")
    page = read("?table=Warehouse&size=1&descending=true")
    assert page["more"] and page["items"][0]["id"] == other["id"]
    assert read("?table=Warehouse&size=1&page=2&descending=true")["items"][0]["id"] == warehouse["id"]
    assert read("/lookup?table=Supplier&search=NORTH")["items"] == [dict(id=north["id"], label="North")]
    assert read("?table=Product&search=south")["items"][0]["id"] == product["id"]
    assert read("?table=Product&link=Category&parent=" + category["id"])["items"][0]["id"] == product["id"]
    assert read("/balances?table=StockTransaction")["items"][0]["total"] == 2
    from concurrent.futures import ThreadPoolExecutor
    draft = change("Category", {"Name": "ZZZ draft"})
    with ThreadPoolExecutor(max_workers=2) as pool:
        attempts = list(pool.map(lambda name: change("Category", {"Name": name}, draft, expected=(200, 409)),
                                 ["ZZZ left", "ZZZ right"]))
    assert sorted(item.get("code", "saved") for item in attempts) == ["module.conflict", "saved"]
    saved = next(item for item in attempts if "revision" in item)
    change("Category", row=saved, action="archive")
    assert [item["revision"] for item in read("/history")["items"] if item["record"] == draft["id"]] == [3, 2, 1]
    return warehouse, other, receipt, incoming


def exercise_sharing(owner, member, origin, actor, recipient, fixture):
    from concurrent.futures import ThreadPoolExecutor

    warehouse, other, receipt, incoming = fixture
    access = "?table=Warehouse&owner=" + actor

    def grant(permission):
        api(owner, origin, "POST", "/grants", dict(warehouse=warehouse["id"], member=recipient,
            permission=permission), 204, module="inventory")

    def post(reference, depot, expected):
        data = dict(table="StockTransaction", action="save", owner=actor,
                    values=dict(receipt, Warehouse=depot["id"], Reference=reference, Quantity="-2"),
                    id="00000000-0000-0000-0000-000000000000", revision=0)
        return api(member, origin, "POST", body=data, expected=expected, module="inventory")

    api(member, origin, "GET", access, expected=403, module="inventory")
    grants = "/grants?warehouse=" + warehouse["id"]
    grant("read")
    assert api(owner, origin, "GET", grants, module="inventory")["items"][0]["member"] == recipient
    api(member, origin, "GET", grants, expected=400, module="inventory")
    visible = api(member, origin, "GET", access, module="inventory")["items"]
    assert [row["id"] for row in visible] == [warehouse["id"]]
    post("READ", warehouse, 403)
    grant("adjust")
    post("NO", other, 403)
    data = dict(table="StockTransaction", action="archive", owner=actor, id=incoming["id"], revision=1)
    api(member, origin, "POST", body=data, expected=403, module="inventory")
    # Both issues fit individually. Only one may commit against the available two units.
    with ThreadPoolExecutor(max_workers=2) as pool:
        outcomes = list(pool.map(lambda ref: post(ref, warehouse, (200, 400)), ["TAKE1", "TAKE2"]))
    assert sorted(outcome.get("code", "saved") for outcome in outcomes) == ["module.balance", "saved"]
    assert next(row for row in outcomes if "updatedBy" in row)["updatedBy"] == recipient
    assert api(member, origin, "GET", "/balances?table=StockTransaction&owner=" + actor,
               module="inventory")["items"][0]["total"] == 0
    grant("revoke")
    assert not api(owner, origin, "GET", grants, module="inventory")["items"]
    api(member, origin, "GET", access, expected=403, module="inventory")
    post("REVOKED", warehouse, 403)
    events = api(owner, origin, "GET", "/history", module="inventory")["items"]
    assert [item["action"] for item in events[:4]] == ["revoke", "create", "adjust", "read"]
    assert events[1]["actor"] == recipient and events[1]["after"] == "-2"
    assert events[0]["member"] == recipient and events[0]["before"] == "adjust"
    assert not api(member, origin, "GET", "/history", module="inventory")["items"]
