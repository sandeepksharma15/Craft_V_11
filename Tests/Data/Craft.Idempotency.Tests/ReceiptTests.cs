using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Craft.Idempotency.Tests;

public sealed class ReceiptTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Clock _clock = new();
    private readonly OperationKey _key = new("tenant:a", "actor", "orders", Guid.NewGuid());
    private readonly TimeSpan _ttl = TimeSpan.FromHours(1);
    private TestDb _db = default!;
    private IdempotencyStore _store = default!;
    private CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(Token);
        _db = new TestDb(_connection);
        await _db.Database.EnsureCreatedAsync(Token);
        _store = new IdempotencyStore(_db, _clock);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private Task<ReceiptResult> WriteAsync(OperationKey key, string value = "order")
        => _store.ExecuteAsync(key, System.Text.Encoding.UTF8.GetBytes(value), _ttl, async token =>
        {
            var row = new Row();
            _db.Add(row);
            await _db.SaveChangesAsync(token);
            return row.Id.ToString();
        }, Token);

    [Fact]
    public async Task RetryReplaysReferenceAndRejectsDifferentPayload()
    {
        ReceiptResult first = await WriteAsync(_key);
        Assert.Equal(ReceiptStatus.Committed, first.Status);
        Assert.Equal(new ReceiptResult(ReceiptStatus.Replayed, first.Reference), await WriteAsync(_key));
        Assert.Equal(new ReceiptResult(ReceiptStatus.Conflict), await WriteAsync(_key, "changed"));
        Assert.Equal(1, await _db.Rows.CountAsync(Token));
    }

    [Fact]
    public async Task TenantActorAndOperationAreIndependent()
    {
        await WriteAsync(_key);
        await WriteAsync(_key with { Scope = "tenant:b" });
        await WriteAsync(_key with { Actor = "other" });
        await WriteAsync(_key with { Operation = "lines" });
        Assert.Equal(4, await _db.Rows.CountAsync(Token));
    }

    [Fact]
    public async Task RejectionAndFailureRollBackEvenAfterSavingBusinessData()
    {
        async Task<string?> Reject(CancellationToken token)
        {
            _db.Add(new Row());
            await _db.SaveChangesAsync(token);
            return null;
        }

        Assert.Equal(ReceiptStatus.Rejected, (await _store.ExecuteAsync(_key, default, _ttl, Reject, Token)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.ExecuteAsync(_key, default, _ttl, async token =>
        {
            await Reject(token);
            throw new InvalidOperationException();
        }, Token));
        Assert.Equal(0, await _db.Rows.CountAsync(Token));
        Assert.Equal(ReceiptStatus.Committed, (await WriteAsync(_key)).Status);
    }

    [Fact]
    public async Task ExpiryPermitsReuseAndCleanupIsBounded()
    {
        await WriteAsync(_key);
        await WriteAsync(_key with { Actor = "two" });
        await WriteAsync(_key with { Actor = "three" });
        Assert.Equal(0, await _store.PurgeExpiredAsync(token: Token));
        _clock.Now += _ttl;
        Assert.Equal(ReceiptStatus.Committed, (await WriteAsync(_key, "another")).Status);
        Assert.Equal(1, await _store.PurgeExpiredAsync(1, Token));
        Assert.Equal(1, await _store.PurgeExpiredAsync(token: Token));
        Assert.Equal(ReceiptStatus.Replayed, (await WriteAsync(_key, "another")).Status);
    }

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class TestDb(SqliteConnection connection) : DbContext
    {
        public DbSet<Row> Rows => Set<Row>();
        protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(connection);
        protected override void OnModelCreating(ModelBuilder model) => model.AddOperationReceipts();
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
