using Craft.Authentication;
using Microsoft.EntityFrameworkCore;

namespace Craft.IdentityEF.Security;

internal sealed class EfTokenRevocationStore<TContext>(IDbContextFactory<TContext> factory, TimeProvider clock) : ITokenRevocationStore
    where TContext : DbContext
{
    public async Task<bool> IsRevokedAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        long now = clock.GetUtcNow().UtcTicks;
        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);

        return await context.Set<TokenRevocation>().AsNoTracking()
            .AnyAsync(row => row.Key == key && row.RetainUntilUtcTicks > now, cancellationToken);
    }

    public async Task RevokeAsync(string key, DateTimeOffset retainUntil, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        cancellationToken.ThrowIfCancellationRequested();
        if (retainUntil <= clock.GetUtcNow())
            return;

        long deadline = retainUntil.UtcTicks;
        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        if (await ExtendAsync(context, key, deadline, cancellationToken) != 0)
            return;

        context.Set<TokenRevocation>().Add(new() { Key = key, RetainUntilUtcTicks = deadline });
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A competing insertion can win the unique key. Retry only against the existing row,
            // using a fresh context because Craft invalidates contexts after failed saves.
            await using TContext retry = await factory.CreateDbContextAsync(cancellationToken);
            if (await ExtendAsync(retry, key, deadline, cancellationToken) == 0)
                throw;
        }
    }

    private static Task<int> ExtendAsync(TContext context, string key, long deadline, CancellationToken cancellationToken)
        => context.Set<TokenRevocation>().Where(row => row.Key == key)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RetainUntilUtcTicks,
                row => row.RetainUntilUtcTicks < deadline ? deadline : row.RetainUntilUtcTicks), cancellationToken);

    private static void ValidateKey(string key)
    {
        if (!SecurityIdentity.IsHash(key))
            throw new ArgumentException("A SHA-256 revocation key is required.", nameof(key));
    }
}
