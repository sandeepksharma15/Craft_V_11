using System.Security.Claims;
using Craft.Authentication;
using Craft.Identity.Models;
using Craft.Identity.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Craft.IdentityEF.Security;

internal sealed class EfRefreshSessionStore<TContext, TUser, TRole, TUserKey, TTenantKey>(
    IDbContextFactory<TContext> factory, TimeProvider clock) : IRefreshSessionStore<TUserKey>, ITokenPrincipalValidator
    where TContext : CraftSecurityDbContext<TUser, TRole, TUserKey, TTenantKey>
    where TUser : CraftUser<TUserKey>
    where TRole : CraftRole<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>, IParsable<TUserKey>
    where TTenantKey : notnull
{
    #region Methods

    public async Task CreateAsync(RefreshSession<TUserKey> session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        DateTimeOffset now = clock.GetUtcNow();

        if (session.Id == Guid.Empty || session.FamilyId == Guid.Empty || !SecurityIdentity.IsValidKey(session.UserId)
            || !SecurityIdentity.IsHash(session.TokenHash) || session.ExpiresAt <= now
            || session.ConsumedAt is not null || session.RevokedAt is not null
            || string.IsNullOrWhiteSpace(session.SecurityStamp) || session.SecurityStamp.Length > 256)
            throw new ArgumentException("A new, unexpired session and verified account stamp are required.", nameof(session));

        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        if (!await IsAccountValidAsync(context, session.UserId, session.SecurityStamp, now, cancellationToken))
            throw new InvalidOperationException("Account is not eligible for a session.");

        context.Set<RefreshFamily<TUserKey>>().Add(new()
        {
            Id = session.FamilyId,
            UserId = session.UserId,
            SecurityStamp = session.SecurityStamp,
            ExpiresAtUtcTicks = session.ExpiresAt.UtcTicks
        });
        context.Set<RefreshTokenEntry>().Add(new()
        {
            Id = session.Id,
            FamilyId = session.FamilyId,
            TokenHash = session.TokenHash
        });

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<RefreshRotationResult<TUserKey>> RotateAsync(string presentedHash, string replacementHash,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (!SecurityIdentity.IsHash(presentedHash) || !SecurityIdentity.IsHash(replacementHash)
            || string.Equals(presentedHash, replacementHash, StringComparison.Ordinal))
            return Failure(RefreshRotationStatus.Invalid);

        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        RefreshTokenEntry? candidate = await context.Set<RefreshTokenEntry>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TokenHash == presentedHash, cancellationToken);
        if (candidate is null || !string.Equals(candidate.TokenHash, presentedHash, StringComparison.Ordinal))
            return Failure(RefreshRotationStatus.Invalid);

        // All rotations and revocations serialize on the family row, including competing tokens.
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        int locked = await context.Set<RefreshFamily<TUserKey>>().Where(row => row.Id == candidate.FamilyId)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Version, row => row.Version + 1), cancellationToken);
        if (locked != 1)
            return Failure(RefreshRotationStatus.Invalid);

        RefreshFamily<TUserKey> family = await context.Set<RefreshFamily<TUserKey>>()
            .SingleAsync(row => row.Id == candidate.FamilyId, cancellationToken);
        RefreshTokenEntry? entry = await context.Set<RefreshTokenEntry>()
            .SingleOrDefaultAsync(row => row.Id == candidate.Id, cancellationToken);

        if (entry is null || family.RevokedAtUtcTicks is not null)
            return Failure(RefreshRotationStatus.Revoked);

        // A request waiting for the family lock must not rotate after expiry.
        now = Max(now, clock.GetUtcNow());
        if (family.ExpiresAtUtcTicks <= now.UtcTicks)
            return Failure(RefreshRotationStatus.Expired);

        if (entry.ConsumedAtUtcTicks is not null)
        {
            family.RevokedAtUtcTicks = now.UtcTicks;
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Failure(RefreshRotationStatus.Reused);
        }

        if (!await IsAccountValidAsync(context, family.UserId, family.SecurityStamp, now, cancellationToken))
        {
            family.RevokedAtUtcTicks = now.UtcTicks;
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Failure(RefreshRotationStatus.Revoked);
        }

        entry.ConsumedAtUtcTicks = now.UtcTicks;
        context.Set<RefreshTokenEntry>().Add(new()
        {
            Id = Guid.NewGuid(),
            FamilyId = family.Id,
            TokenHash = replacementHash
        });

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(RefreshRotationStatus.Rotated, family.UserId)
        {
            FamilyId = family.Id,
            ExpiresAt = new DateTimeOffset(family.ExpiresAtUtcTicks, TimeSpan.Zero)
        };
    }

    public async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (familyId == Guid.Empty)
            throw new ArgumentException("A session family identifier is required.", nameof(familyId));

        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        await context.Set<RefreshFamily<TUserKey>>()
            .Where(row => row.Id == familyId && row.RevokedAtUtcTicks == null)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RevokedAtUtcTicks, now.UtcTicks), cancellationToken);
    }

    public async Task<bool> ValidateAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (!SecurityIdentity.TryGetFamily(principal, out Guid familyId)
            || !SecurityIdentity.TryGetUserId(principal, out TUserKey userId))
            return false;

        DateTimeOffset now = clock.GetUtcNow();
        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        RefreshFamily<TUserKey>? family = await context.Set<RefreshFamily<TUserKey>>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == familyId, cancellationToken);

        return family is not null && family.RevokedAtUtcTicks is null && family.ExpiresAtUtcTicks > now.UtcTicks
            && EqualityComparer<TUserKey>.Default.Equals(family.UserId, userId)
            && await IsAccountValidAsync(context, userId, family.SecurityStamp, now, cancellationToken);
    }

    private static async Task<bool> IsAccountValidAsync(TContext context, TUserKey id, string stamp, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        TUser? user = await context.Users.AsNoTracking().SingleOrDefaultAsync(row => row.Id.Equals(id), cancellationToken);

        return SecurityIdentity.IsActive(user, now) && EqualityComparer<TUserKey>.Default.Equals(user!.Id, id)
            && string.Equals(user.SecurityStamp, stamp, StringComparison.Ordinal);
    }

    private static RefreshRotationResult<TUserKey> Failure(RefreshRotationStatus status) => new(status, default);

    private static DateTimeOffset Max(DateTimeOffset left, DateTimeOffset right) => left > right ? left : right;

    #endregion
}
