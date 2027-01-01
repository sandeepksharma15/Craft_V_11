using Application;
using Contracts;
using CraftModules.Asset;
using CraftModules.PurchaseOrder;
using Infrastructure;
using Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

static void Check(bool condition)
{
    if (!condition)
        throw new InvalidOperationException("Record integration check failed.");
}

foreach (string engine in new[] { "SqlServer", "PostgreSQL" })
{
    var scriptOptions = new DbContextOptionsBuilder<RecordsDb>();
    RecordsDb.Configure(scriptOptions, engine, "Server=localhost;Database=Records");
    await using var preview = new RecordsDb(scriptOptions.Options);
    Check(preview.GetService<IMigrator>().GenerateScript().Contains("CREATE TABLE"));
}

string provider = Environment.GetEnvironmentVariable("TEST_PROVIDER") ?? "Sqlite";
string connection = Environment.GetEnvironmentVariable("TEST_CONNECTION") ?? "Data Source=:memory:";
var options = new DbContextOptionsBuilder<RecordsDb>();
RecordsDb.Configure(options, provider, connection);
await using var db = new RecordsDb(options.Options);
await db.Database.OpenConnectionAsync();
await db.Database.MigrateAsync();
await db.Database.MigrateAsync();

var service = new AssetService(new AssetRepository(db));
var owner = new Owner("tenant:west", Guid.NewGuid().ToString());
var draft = new AssetDraft { Name = " Desk ", Category = "Office", UnitPrice = 2.111m };
Check((await service.SaveAsync(owner, 0, 0, draft, default)).Status == Outcome.Invalid);
draft.UnitPrice = 2.11m;
AssetDto row = (await service.SaveAsync(owner, 0, 0, draft, default)).Item!;
Check(row.Name == "Desk" && row.Revision == 1);
foreach (Owner other in new[] { owner with { Scope = "tenant:east" }, owner with { Account = "other" } })
{
    Check((await service.ListAsync(other, new(), default)).Total == 0);
    Check((await service.SaveAsync(other, row.Id, 1, null, default)).Status == Outcome.Missing);
}

db.ChangeTracker.Clear();
RecordPage<AssetDto> page = await service.ListAsync(owner, new(Search: "ofF", Sort: "Name"), default);
Check(page.Items.Single() == row);
// Load the same revision in two independent units of work.
var otherOptions = new DbContextOptionsBuilder<RecordsDb>();
if (provider == "Sqlite")
    otherOptions.UseSqlite(db.Database.GetDbConnection());
else
    RecordsDb.Configure(otherOptions, provider, connection);

await using var concurrent = new RecordsDb(otherOptions.Options);
var competitor = new AssetRepository(concurrent);
BusinessRecord stale = (await competitor.FindAsync(owner, row.Id, default))!;
draft.Active = true;
Check((await service.SaveAsync(owner, row.Id, 1, draft, default)).Status == Outcome.Saved);
stale.Change("Concurrent edit", "Office", 2.11m, true);
Check(!await competitor.CommitAsync(stale, false, default));
Check((await service.SaveAsync(owner, row.Id, 1, null, default)).Status == Outcome.Conflict);
Check((await service.SaveAsync(owner, row.Id, 2, null, default)).Status == Outcome.Saved);
Check((await service.ListAsync(owner, new(), default)).Total == 0);
Console.WriteLine($"{provider} records verified.");

var orders = new PurchaseOrderService(new PurchaseOrderRepository(db));
var lines = new OrderLineService(new OrderLineRepository(db));
var order = new PurchaseOrderDraft { Reference = "PO-202", Vendor = "Workshop" };
PurchaseOrderDto saved = (await orders.SaveAsync(owner, 0, 0, order, default)).Item!;
Owner parent = owner with { ParentId = saved.Id };
var line = new OrderLineDraft { Item = "Clamp", Quantity = 2, Price = 30000m };
Check((await lines.SaveAsync(parent, 0, 0, line, default)).Status == Outcome.Invalid);
line.Price = 12.50m;
Check((await lines.SaveAsync(parent with { Account = "other" }, 0, 0, line, default)).Status == Outcome.Missing);
OrderLineDto item = (await lines.SaveAsync(parent, 0, 0, line, default)).Item!;
db.ChangeTracker.Clear();
Check((await lines.ListAsync(parent, new(Search: "clamp"), default)).Items.Single() == item);
Check((await lines.ListAsync(parent with { Scope = "tenant:east" }, new(), default)).Total == 0);
Check((await orders.SaveAsync(owner, saved.Id, 1, null, default)).Status == Outcome.Conflict);
Check((await lines.SaveAsync(parent, item.Id, 1, null, default)).Status == Outcome.Saved);
Check((await orders.SaveAsync(owner, saved.Id, 1, null, default)).Status == Outcome.Saved);
Console.WriteLine($"{provider} purchasing verified.");
