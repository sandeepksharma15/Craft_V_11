using Craft.Idempotency;
using CraftDesk;
using System.Net;
using System.Net.Http.Json;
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

// An insert between COUNT and SELECT can make the count too small.
Check(RecordPage<int>.FromWindow([1], 0, new()).Total == 1);
Check(RecordPage<int>.FromWindow([1, 2], 20, new(Page: 2)).Total == 22);
Check(RecordPage<int>.FromWindow([], 2, new(Page: 4)).Total == 2);
Check(RecordPage<int>.FromWindow([1], 30, new()).Total == 30);

static Task<WriteResult> Response(HttpStatusCode code)
    => WriteResult.SendAsync(() => Task.FromResult(new HttpResponseMessage(code)
    {
        Content = JsonContent.Create(new { errors = new Dictionary<string, string[]> { ["Quantity"] = ["Too large."] } })
    }), default);

Check((await Response(HttpStatusCode.OK)).Error is null);
Check((await Response(HttpStatusCode.BadRequest)).Error == "Quantity — Too large.");
Check((await Response(HttpStatusCode.Forbidden)).Error!.Contains("permission"));
Check((await Response(HttpStatusCode.NotFound)).Error!.Contains("no longer available"));
Check((await Response(HttpStatusCode.Conflict)).Error!.Contains("changed"));
Check((await Response(HttpStatusCode.BadGateway)).Uncertain);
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
int sends = 0;
var store = new IdempotencyStore(db, TimeProvider.System);
var key = new OperationKey(owner.Scope, owner.Account, "asset.create", draft.RequestKey);
var retention = TimeSpan.FromHours(1);
async Task<string?> Save(CancellationToken token)
{
    sends++;
    var result = await service.SaveAsync(owner, 0, 0, draft, token);
    Check(result.Status == Outcome.Saved);
    return result.Item!.Id.ToString();
}
WriteResult lost = await WriteResult.SendAsync(async () =>
{
    Check((await store.ExecuteAsync(key, "desk"u8.ToArray(), retention, Save)).Status == ReceiptStatus.Committed);
    throw new TaskCanceledException();
}, default);
Check(lost.Uncertain);
Check((await store.ExecuteAsync(key, "desk"u8.ToArray(), retention, Save)).Status == ReceiptStatus.Replayed);
Check((await store.ExecuteAsync(key, "changed"u8.ToArray(), retention, Save)).Status == ReceiptStatus.Conflict);
Check(sends == 1 && await store.PurgeExpiredAsync() == 0);

if (provider != "Sqlite")
{
    var competing = owner with { Account = Guid.NewGuid().ToString() };
    async Task<ReceiptResult> AttemptAsync()
    {
        await using var context = new RecordsDb(options.Options);
        var receipts = new IdempotencyStore(context, TimeProvider.System);
        return await receipts.ExecuteAsync(key with { Actor = competing.Account }, "desk"u8.ToArray(), retention, async ct =>
        {
            var assets = new AssetService(new AssetRepository(context));
            var saved = await assets.SaveAsync(competing, 0, 0, draft, ct);
            await Task.Delay(100, ct);
            return saved.Item!.Id.ToString();
        });
    }
    var attempts = await Task.WhenAll(AttemptAsync(), AttemptAsync());
    Check(attempts.Count(x => x.Status == ReceiptStatus.Committed) == 1 &&
          attempts.Count(x => x.Status == ReceiptStatus.Replayed) == 1 &&
          attempts[0].Reference == attempts[1].Reference);
    Check((await service.ListAsync(competing, new(), default)).Total == 1);
}

AssetDto row = (await service.ListAsync(owner, new(), default)).Items.Single();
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
