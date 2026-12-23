using Microsoft.EntityFrameworkCore;

namespace Craft.IdentityEF.Security;

public interface ISecurityRetention
{
    /// <summary>Delete one bounded batch of expired families and revocations, never live revocation evidence.</summary>
    Task<SecurityCleanupResult> CleanAsync(int batchSize = 500, CancellationToken cancellationToken = default);
}

internal interface ISecurityOperations
{
    Task RecordAsync(SecurityEventKind kind, Guid? familyId, CancellationToken cancellationToken);
}

internal sealed class SecurityOperations<TContext, TKey>(IDbContextFactory<TContext> factory, TimeProvider clock)
    : ISecurityRetention, ISecurityOperations
    where TContext : DbContext
    where TKey : notnull
{
    public async Task RecordAsync(SecurityEventKind kind, Guid? familyId, CancellationToken cancellationToken)
    {
        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        context.Set<SecurityAuditEvent>().Add(new()
        {
            Id = Guid.NewGuid(),
            OccurredAtUtcTicks = clock.GetUtcNow().UtcTicks,
            Kind = kind,
            FamilyId = familyId
        });
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<SecurityCleanupResult> CleanAsync(int batchSize = 500, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, 1000);

        // Allow for small clock differences between application instances.
        long cutoff = clock.GetUtcNow().AddHours(-1).UtcTicks;
        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        Guid[] families = await context.Set<RefreshFamily<TKey>>().Where(row => row.ExpiresAtUtcTicks <= cutoff)
            .OrderBy(row => row.ExpiresAtUtcTicks).ThenBy(row => row.Id).Select(row => row.Id).Take(batchSize)
            .ToArrayAsync(cancellationToken);
        int expiredFamilies = await context.Set<RefreshFamily<TKey>>()
            .Where(row => row.ExpiresAtUtcTicks <= cutoff && families.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);

        string[] revocations = await context.Set<TokenRevocation>().Where(row => row.RetainUntilUtcTicks <= cutoff)
            .OrderBy(row => row.RetainUntilUtcTicks).ThenBy(row => row.Key).Select(row => row.Key).Take(batchSize)
            .ToArrayAsync(cancellationToken);
        int expiredRevocations = await context.Set<TokenRevocation>()
            .Where(row => row.RetainUntilUtcTicks <= cutoff && revocations.Contains(row.Key)).ExecuteDeleteAsync(cancellationToken);

        return new(expiredFamilies, expiredRevocations);
    }
}
