using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Security.Cryptography;
using System.Text.Json;

namespace Craft.Idempotency;

public sealed record OperationKey(string Scope, string Actor, string Operation, Guid Key);

public enum ReceiptStatus { Committed, Replayed, Conflict, Rejected }

public sealed record ReceiptResult(ReceiptStatus Status, string? Reference = null);

/// <summary>Use one fresh relational context per operation, shared with the business write.</summary>
public sealed class IdempotencyStore(DbContext db, TimeProvider clock)
{
    /// <summary>Return a stable result reference to commit, or null to roll back without consuming the key.</summary>
    public async Task<ReceiptResult> ExecuteAsync(OperationKey key, ReadOnlyMemory<byte> payload,
        TimeSpan retention, Func<CancellationToken, Task<string?>> write, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(write);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Operation);
        if (key.Key == Guid.Empty)
            throw new ArgumentException("A nonempty key is required.", nameof(key));

        if (retention < TimeSpan.FromSeconds(1) || retention > TimeSpan.FromDays(365))
            throw new ArgumentOutOfRangeException(nameof(retention));

        if (db.Database.CurrentTransaction is not null || System.Transactions.Transaction.Current is not null
            || db.ChangeTracker.Entries().Any())
            throw new InvalidOperationException("Use an empty context without an active transaction.");

        string[] parts = [key.Scope, key.Actor, key.Operation, key.Key.ToString("N")];
        string id = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
        string fingerprint = Convert.ToHexString(SHA256.HashData(payload.Span));
        DbSet<OperationReceipt> receipts = db.Set<OperationReceipt>();
        Task<OperationReceipt?> LookupAsync() => receipts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token);
        ReceiptResult Replay(OperationReceipt row) => row.Fingerprint == fingerprint
            ? new(ReceiptStatus.Replayed, row.Reference) : new(ReceiptStatus.Conflict);

        OperationReceipt? existing = await LookupAsync();
        long now = clock.GetUtcNow().UtcTicks;
        if (existing is not null && existing.ExpiresAt > now)
            return Replay(existing);

        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
        try
        {
            if (existing is not null)
                await receipts.Where(row => row.Id == id && row.ExpiresAt <= now).ExecuteDeleteAsync(token);

            // Claim the unique key before calling application code. Other contexts see only committed receipts.
            var receipt = new OperationReceipt { Id = id, Fingerprint = fingerprint, ExpiresAt = now };
            receipts.Add(receipt);
            try
            {
                await db.SaveChangesAsync(token);
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                OperationReceipt? winner = await LookupAsync();
                if (winner is null || winner.ExpiresAt <= now)
                    throw;

                return Replay(winner);
            }

            string? reference = await write(token);
            if (reference is null)
                return new(ReceiptStatus.Rejected);

            if (string.IsNullOrWhiteSpace(reference) || reference.Length > 256)
                throw new InvalidOperationException("Supply a result reference of 1–256 characters.");

            if (db.Entry(receipt).State != EntityState.Unchanged || db.Database.CurrentTransaction != transaction)
                throw new InvalidOperationException("The callback must preserve the transaction and receipt.");

            receipt.Reference = reference;
            receipt.ExpiresAt = clock.GetUtcNow().Add(retention).UtcTicks;
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return new(ReceiptStatus.Committed, reference);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public Task<int> PurgeExpiredAsync(int limit = 500, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 1000);
        long now = clock.GetUtcNow().UtcTicks;
        IQueryable<OperationReceipt> expired = db.Set<OperationReceipt>().Where(row => row.ExpiresAt <= now);
        IQueryable<string> keys = expired.OrderBy(row => row.ExpiresAt).ThenBy(row => row.Id)
            .Take(limit).Select(row => row.Id);
        return expired.Where(row => keys.Contains(row.Id)).ExecuteDeleteAsync(token);
    }
}
