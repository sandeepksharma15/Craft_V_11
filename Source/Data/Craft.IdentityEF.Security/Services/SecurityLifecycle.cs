using System.Security.Claims;
using Craft.Authentication;
using Craft.Identity.Models;
using Microsoft.AspNetCore.Identity;

namespace Craft.IdentityEF.Security;

public interface ISecurityLifecycle
{
    Task<IssuedIdentitySession?> SignInAsync(SecuritySignInRequest request, CancellationToken cancellationToken = default);
    Task<IssuedIdentitySession?> RefreshAsync(SecurityRefreshRequest request, CancellationToken cancellationToken = default);
    /// <summary>Only accept a principal authenticated by the durable bearer scheme.</summary>
    Task SignOutAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
}

internal sealed class SecurityLifecycle<TUser, TKey>(UserManager<TUser> users, SignInManager<TUser> signIn,
    IIdentitySessions<TKey> sessions, ITokenPrincipalValidator validator, ISecurityOperations operations, TimeProvider clock)
    : ISecurityLifecycle
    where TUser : CraftUser<TKey>
    where TKey : notnull, IEquatable<TKey>, IParsable<TKey>
{
    public async Task<IssuedIdentitySession?> SignInAsync(SecuritySignInRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        IssuedIdentitySession? session = await VerifyAsync(request, cancellationToken);
        await operations.RecordAsync(session is null ? SecurityEventKind.SignInDenied : SecurityEventKind.SignInSucceeded,
            session?.FamilyId, cancellationToken);

        return session;
    }

    public async Task<IssuedIdentitySession?> RefreshAsync(SecurityRefreshRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        IssuedIdentitySession? session = await sessions.RotateAsync(request.RefreshToken, request.TenantIdentifier, cancellationToken);
        await operations.RecordAsync(session is null ? SecurityEventKind.RefreshDenied : SecurityEventKind.RefreshSucceeded,
            session?.FamilyId, cancellationToken);

        return session;
    }

    public async Task SignOutAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (!SecurityIdentity.TryGetFamily(principal, out Guid family) || !await validator.ValidateAsync(principal, cancellationToken))
            return;

        await sessions.RevokeAsync(principal, cancellationToken);
        await operations.RecordAsync(SecurityEventKind.SignedOut, family, cancellationToken);
    }

    private async Task<IssuedIdentitySession?> VerifyAsync(SecuritySignInRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || request.UserName.Length > 256
            || string.IsNullOrEmpty(request.Password) || request.Password.Length > 1024
            || request.AuthenticatorCode?.Length > 8 || request.TenantIdentifier?.Length > 256)
            return null;

        TUser? user = await users.FindByNameAsync(request.UserName);
        if (!SecurityIdentity.IsActive(user, clock.GetUtcNow()) || !user!.LockoutEnabled
            || !await signIn.CanSignInAsync(user) || await users.IsLockedOutAsync(user))
            return null;

        if (!await users.CheckPasswordAsync(user, request.Password)
            || (user.TwoFactorEnabled && (string.IsNullOrWhiteSpace(request.AuthenticatorCode)
                || !await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, request.AuthenticatorCode))))
        {
            // Failure to persist the counter must not produce a token.
            await users.AccessFailedAsync(user);
            return null;
        }

        if (!(await users.ResetAccessFailedCountAsync(user)).Succeeded)
            return null;

        try
        {
            return await sessions.StartAsync(user.Id, user.SecurityStamp!, request.TenantIdentifier, cancellationToken);
        }
        catch (SessionAccountIneligibleException)
        {
            return null;
        }
    }
}

internal sealed class SessionAccountIneligibleException() : InvalidOperationException("Account is not eligible for a session.");
