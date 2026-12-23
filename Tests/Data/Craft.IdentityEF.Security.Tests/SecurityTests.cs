using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using System.Security.Cryptography;
using Craft.Authentication;
using Craft.Identity.Models;
using Craft.Identity.Sessions;
using Craft.MultiTenant;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Craft.IdentityEF.Security.Tests;

public sealed class SecurityTests
{
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Credentials_MfaLockoutAndRetention(string database)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using Database fixture = await Database.CreateAsync(database, token);
        await using AsyncServiceScope scope = fixture.Provider.CreateAsyncScope();
        UserManager<CraftUser<long>> users = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<long>>>();
        ISecurityLifecycle lifecycle = scope.ServiceProvider.GetRequiredService<ISecurityLifecycle>();
        ISecurityRetention retention = fixture.Provider.GetRequiredService<ISecurityRetention>();
        CraftUser<long> first = (await users.FindByNameAsync("first"))!;
        Assert.Null(await lifecycle.SignInAsync(new("", "password"), token));
        Assert.Null(await lifecycle.SignInAsync(new(new string('a', 257), "password"), token));
        Assert.Null(await lifecycle.SignInAsync(new("first", ""), token));
        Assert.Null(await lifecycle.SignInAsync(new("first", new string('a', 1025)), token));
        Assert.Null(await lifecycle.SignInAsync(new("first", "password", new string('1', 9)), token));
        Assert.Null(await lifecycle.SignInAsync(new("first", "password", TenantIdentifier: new string('a', 257)), token));
        Assert.Null(await lifecycle.SignInAsync(new("unknown", "password"), token));
        Assert.Null(await lifecycle.SignInAsync(new("first", "wrong"), token));
        Assert.Equal(1, await users.GetAccessFailedCountAsync(first));

        Assert.True((await users.ResetAuthenticatorKeyAsync(first)).Succeeded);
        Assert.True((await users.SetTwoFactorEnabledAsync(first, true)).Succeeded);
        Assert.Null(await lifecycle.SignInAsync(new("first", "Valid-Test-123!"), token));
        Assert.Null(await lifecycle.SignInAsync(new("first", "Valid-Test-123!", "not-code"), token));

        string code = Totp((await users.GetAuthenticatorKeyAsync(first))!);
        IssuedIdentitySession initial = Assert.IsType<IssuedIdentitySession>(await lifecycle.SignInAsync(
            new("first", "Valid-Test-123!", code, "main"), token));
        Assert.Equal(0, await users.GetAccessFailedCountAsync(first));
        Assert.Null(await lifecycle.SignInAsync(new("first", "Valid-Test-123!", code, "other"), token));
        Assert.Null(await lifecycle.RefreshAsync(new("invalid"), token));

        IssuedIdentitySession next = Assert.IsType<IssuedIdentitySession>(await lifecycle.RefreshAsync(new(initial.RefreshToken, "main"), token));
        JwtTokenService jwt = fixture.Provider.GetRequiredService<JwtTokenService>();
        ClaimsPrincipal principal = (await jwt.ValidateAsync(next.AccessToken, token))!;
        await lifecycle.SignOutAsync(new ClaimsPrincipal(), token);
        await lifecycle.SignOutAsync(principal, token);
        await lifecycle.SignOutAsync(principal, token);
        Assert.Null(await jwt.ValidateAsync(next.AccessToken, token));
        Assert.Null(await lifecycle.RefreshAsync(new(next.RefreshToken), token));

        // Identity lockout after failed attempts prevents a correct password and authenticator code.
        for (int attempt = 0; attempt < users.Options.Lockout.MaxFailedAccessAttempts; attempt++)
            Assert.Null(await lifecycle.SignInAsync(new("first", "wrong"), token));
        Assert.True(await users.IsLockedOutAsync(first));
        Assert.Null(await lifecycle.SignInAsync(new("first", "Valid-Test-123!", code), token));
        Assert.True((await users.SetLockoutEndDateAsync(first, null)).Succeeded);
        first.IsActive = false;
        Assert.True((await users.UpdateAsync(first)).Succeeded);
        Assert.Null(await lifecycle.SignInAsync(new("first", "Valid-Test-123!", code), token));

        ITokenRevocationStore revocations = fixture.Provider.GetRequiredService<ITokenRevocationStore>();
        await revocations.RevokeAsync(RefreshTokenSecret.Hash("soon"), fixture.Clock.Now.AddMinutes(1), token);
        await revocations.RevokeAsync(RefreshTokenSecret.Hash("later"), fixture.Clock.Now.AddDays(10), token);
        Assert.Equal(new(0, 0), await retention.CleanAsync(cancellationToken: token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => retention.CleanAsync(0, token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => retention.CleanAsync(1001, token));

        fixture.Clock.Now += TimeSpan.FromHours(2);
        Assert.Equal(new(0, 1), await retention.CleanAsync(1, token));
        fixture.Clock.Now += TimeSpan.FromDays(7);
        Assert.Equal(new(1, 0), await retention.CleanAsync(1, token));
        Assert.Equal(new(0, 0), await retention.CleanAsync(cancellationToken: token));
        Assert.True(await revocations.IsRevokedAsync(RefreshTokenSecret.Hash("later"), token));
        await using AuthContext context = await fixture.Provider.GetRequiredService<IDbContextFactory<AuthContext>>().CreateDbContextAsync(token);
        SecurityAuditEvent[] events = await context.SecurityEvents.AsNoTracking().ToArrayAsync(token);
        Assert.Single(events, row => row.Kind == SecurityEventKind.SignInSucceeded && row.FamilyId == initial.FamilyId);
        Assert.Single(events, row => row.Kind == SecurityEventKind.RefreshSucceeded && row.FamilyId == initial.FamilyId);
        Assert.Single(events, row => row.Kind == SecurityEventKind.SignedOut && row.FamilyId == initial.FamilyId);
        Assert.All(events.Where(row => row.Kind is SecurityEventKind.SignInDenied or SecurityEventKind.RefreshDenied),
            row => Assert.Null(row.FamilyId));
        Assert.Empty(await context.Database.SqlQueryRaw<string>("SELECT \"TokenHash\" AS \"Value\" FROM \"CraftRefreshTokens\"").ToListAsync(token));
    }

    [Fact]
    public async Task LifecycleEndpoints_RequireBearerAndThrottleAttempts()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using Database fixture = await Database.CreateAsync("Sqlite", token);
        using IHost host = await new HostBuilder().ConfigureWebHost(web => web.UseTestServer()
            .ConfigureServices(services =>
            {
                fixture.Register(services);
                services.AddAuthentication(Craft.Authentication.ServiceCollectionExtensions.Scheme);
                services.AddAuthorization();
                services.AddRouting();
            }).Configure(app =>
            {
                app.UseRouting();
                app.UseRateLimiter();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseEndpoints(routes => routes.MapCraftSecurityEndpoints());
            })).StartAsync(token);
        using HttpClient client = host.GetTestClient();

        using HttpResponseMessage anonymous = await client.PostAsync("/security/sign-out", null, token);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        SecuritySignInRequest credentials = new("first", "Valid-Test-123!", TenantIdentifier: "main");
        Assert.DoesNotContain(credentials.Password, credentials.ToString());
        using HttpResponseMessage response = await client.PostAsJsonAsync("/security/sign-in", credentials, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        IssuedIdentitySession first = (await response.Content.ReadFromJsonAsync<IssuedIdentitySession>(token))!;
        SecurityRefreshRequest refresh = new(first.RefreshToken, "main");
        Assert.DoesNotContain(first.RefreshToken, refresh.ToString());
        using HttpResponseMessage rotated = await client.PostAsJsonAsync("/security/refresh", refresh, token);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        IssuedIdentitySession next = (await rotated.Content.ReadFromJsonAsync<IssuedIdentitySession>(token))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", next.AccessToken);
        using HttpResponseMessage logout = await client.PostAsync("/security/sign-out", null, token);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.True(logout.Headers.CacheControl!.NoStore);
        using HttpResponseMessage replay = await client.PostAsJsonAsync("/security/refresh", refresh, token);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.True(replay.Headers.CacheControl!.NoStore);

        for (int attempt = 0; attempt < 9; attempt++)
        {
            using HttpResponseMessage denied = await client.PostAsJsonAsync("/security/sign-in", new SecuritySignInRequest("unknown", "bad"), token);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }
        using HttpResponseMessage throttled = await client.PostAsJsonAsync("/security/sign-in", credentials, token);
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
    }

    private static string Totp(string base32)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        List<byte> key = [];
        int value = 0, bits = 0;
        foreach (char character in base32)
        {
            value = (value << 5) | alphabet.IndexOf(character);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                key.Add((byte)(value >> bits));
            }
        }
        byte[] counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        byte[] hash = HMACSHA1.HashData(key.ToArray(), counter);
        int offset = hash[^1] & 15;
        return ((BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset)) & int.MaxValue) % 1000000).ToString("D6");
    }

    public static TheoryData<string> Providers()
    {
        TheoryData<string> providers = ["Sqlite"];
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER")))
            providers.Add("SqlServer");

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"))
            || Environment.GetEnvironmentVariable("CRAFT_REQUIRE_POSTGRESQL") == "1")
            providers.Add("PostgreSql");

        return providers;
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task SessionLifecycle_PersistsMembershipRotationReplayAndRevocation(string database)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using Database fixture = await Database.CreateAsync(database, token);
        ServiceProvider provider = fixture.Provider;
        IIdentitySessions<long> sessions = provider.GetRequiredService<IIdentitySessions<long>>();
        JwtTokenService jwt = provider.GetRequiredService<JwtTokenService>();
        IRefreshSessionStore<long> store = provider.GetRequiredService<IRefreshSessionStore<long>>();
        ITenantStore<long> tenants = provider.GetRequiredService<ITenantStore<long>>();
        ITenantAccessPolicy<long> policy = provider.GetRequiredService<ITenantAccessPolicy<long>>();

        TenantInfo<long> main = (await tenants.FindAsync("main", token))!;
        Assert.Null(await tenants.FindAsync("MAIN", token));
        Assert.Null(await tenants.FindAsync("missing", token));
        Assert.False((await tenants.FindAsync("inactive", token))!.IsActive);
        Assert.False(await policy.CanAccessAsync(Principal("2"), main, token));
        Assert.False(await policy.CanAccessAsync(new ClaimsPrincipal(), main, token));
        Assert.True(await policy.CanAccessAsync(Principal("1"), main, token));

        Assert.Null(await sessions.StartAsync(1, fixture.Stamp, "other", token));
        Assert.Null(await sessions.StartAsync(1, fixture.Stamp, "inactive", token));
        Assert.Null(await sessions.StartAsync(1, fixture.Stamp, "expired", token));
        Assert.Null(await sessions.StartAsync(1, fixture.Stamp, "missing", token));
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => sessions.StartAsync(1, "stale", "main", token));

        IssuedIdentitySession first = (await sessions.StartAsync(1, fixture.Stamp, "main", token))!;
        Assert.NotNull(first);
        Assert.DoesNotContain(first.AccessToken, first.ToString());
        Assert.DoesNotContain(first.RefreshToken, first.ToString());
        ClaimsPrincipal principal = (await jwt.ValidateAsync(first.AccessToken, token))!;
        Assert.Equal("main", principal.FindFirst("tenant_id")!.Value);
        Assert.True(await AuthenticateAsync(provider, first.AccessToken, token));
        Assert.Null(await jwt.ValidateAsync(jwt.IssueAccessToken("1"), token));
        Assert.Null(await jwt.ValidateAsync(jwt.IssueAccessToken("2", [new("sid", first.FamilyId.ToString("N"))]), token));

        // Two independent store instances contend for the same opaque secret.
        await using ServiceProvider secondProvider = fixture.CreateProvider();
        IIdentitySessions<long> secondSessions = secondProvider.GetRequiredService<IIdentitySessions<long>>();
        JwtTokenService secondJwt = secondProvider.GetRequiredService<JwtTokenService>();
        Assert.NotNull(await secondJwt.ValidateAsync(first.AccessToken, token));

        IssuedIdentitySession?[] rotations = await Task.WhenAll(
            Task.Run(() => sessions.RotateAsync(first.RefreshToken, "main", token), token),
            Task.Run(() => secondSessions.RotateAsync(first.RefreshToken, "main", token), token));
        IssuedIdentitySession winner = Assert.Single(rotations, result => result is not null)!;
        Assert.Equal(first.FamilyId, winner.FamilyId);
        Assert.Equal(first.RefreshExpiresAt, winner.RefreshExpiresAt);
        Assert.NotEqual(first.RefreshToken, winner.RefreshToken);
        Assert.Null(await secondJwt.ValidateAsync(winner.AccessToken, token));
        Assert.Null(await jwt.ValidateAsync(first.AccessToken, token));
        Assert.Null(await sessions.RotateAsync(winner.RefreshToken, "main", token));

        IssuedIdentitySession next = (await sessions.StartAsync(1, fixture.Stamp, "main", token))!;
        await jwt.RevokeAsync(next.AccessToken, token);
        Assert.Null(await secondJwt.ValidateAsync(next.AccessToken, token));
        IssuedIdentitySession refreshed = (await secondSessions.RotateAsync(next.RefreshToken, "main", token))!;
        Assert.NotNull(await jwt.ValidateAsync(refreshed.AccessToken, token));
        await sessions.RevokeAsync((await jwt.ValidateAsync(refreshed.AccessToken, token))!, token);
        Assert.Null(await secondJwt.ValidateAsync(refreshed.AccessToken, token));
        Assert.Null(await sessions.RotateAsync(refreshed.RefreshToken, "main", token));

        IssuedIdentitySession expired = (await sessions.StartAsync(1, fixture.Stamp, null, token))!;
        fixture.Clock.Now = expired.RefreshExpiresAt;
        Assert.Equal(RefreshRotationStatus.Expired, (await store.RotateAsync(RefreshTokenSecret.Hash(expired.RefreshToken),
            RefreshTokenSecret.Hash(RefreshTokenSecret.Generate()), fixture.Clock.Now, token)).Status);
        Assert.Null(await jwt.ValidateAsync(expired.AccessToken, token));
        Assert.Null(await sessions.RotateAsync("malformed", null, token));
    }

    [Fact]
    public async Task MembershipChangesAndAccountStamp_AreCheckedAgainstCurrentDatabase()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using Database fixture = await Database.CreateAsync("Sqlite", token);
        ServiceProvider provider = fixture.Provider;
        IIdentitySessions<long> sessions = provider.GetRequiredService<IIdentitySessions<long>>();
        JwtTokenService jwt = provider.GetRequiredService<JwtTokenService>();
        ITenantStore<long> tenants = provider.GetRequiredService<ITenantStore<long>>();
        ITenantAccessPolicy<long> membership = provider.GetRequiredService<ITenantAccessPolicy<long>>();
        TenantInfo<long> main = (await tenants.FindAsync("main", token))!;

        IssuedIdentitySession first = (await sessions.StartAsync(1, fixture.Stamp, "main", token))!;
        ClaimsPrincipal principal = (await jwt.ValidateAsync(first.AccessToken, token))!;

        IDbContextFactory<AuthContext> factory = provider.GetRequiredService<IDbContextFactory<AuthContext>>();
        await using (AuthContext context = await factory.CreateDbContextAsync(token))
        {
            var member = await context.Memberships.SingleAsync(row => row.UserId == 1 && row.TenantId == 1, token);
            member.ExpiresAtUtcTicks = fixture.Clock.Now.UtcTicks;
            await context.SaveChangesAsync(token);
        }

        Assert.False(await membership.CanAccessAsync(principal, main, token));
        Assert.Null(await sessions.RotateAsync(first.RefreshToken, "main", token));
        Assert.Null(await jwt.ValidateAsync(first.AccessToken, token));

        IssuedIdentitySession account = (await sessions.StartAsync(1, fixture.Stamp, null, token))!;
        await using (AuthContext context = await factory.CreateDbContextAsync(token))
        {
            var user = await context.Users.SingleAsync(row => row.Id == 1, token);
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            await context.SaveChangesAsync(token);
        }

        Assert.Null(await jwt.ValidateAsync(account.AccessToken, token));
        Assert.Null(await sessions.RotateAsync(account.RefreshToken, null, token));
    }

    [Fact]
    public async Task Store_RejectsInvalidInputAndPreservesAtomicityOnDuplicateReplacement()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using Database fixture = await Database.CreateAsync("Sqlite", token);
        IRefreshSessionStore<long> store = fixture.Provider.GetRequiredService<IRefreshSessionStore<long>>();
        IIdentitySessions<long> sessions = fixture.Provider.GetRequiredService<IIdentitySessions<long>>();
        TimeProvider clock = fixture.Clock;

        await Assert.ThrowsAsync<ArgumentException>(() => store.CreateAsync(new(Guid.Empty, Guid.Empty, 0L, "bad", clock.GetUtcNow()), token));
        await Assert.ThrowsAsync<ArgumentException>(() => store.RevokeFamilyAsync(Guid.Empty, clock.GetUtcNow(), token));
        Assert.Equal(RefreshRotationStatus.Invalid, (await store.RotateAsync("bad", "bad", clock.GetUtcNow(), token)).Status);
        string unknown = RefreshTokenSecret.Hash(RefreshTokenSecret.Generate());
        Assert.Equal(RefreshRotationStatus.Invalid, (await store.RotateAsync(unknown, unknown, clock.GetUtcNow(), token)).Status);
        Assert.Equal(RefreshRotationStatus.Invalid, (await store.RotateAsync(unknown, RefreshTokenSecret.Hash(RefreshTokenSecret.Generate()), clock.GetUtcNow(), token)).Status);

        IssuedIdentitySession first = (await sessions.StartAsync(1, fixture.Stamp, cancellationToken: token))!;
        IssuedIdentitySession second = (await sessions.StartAsync(1, fixture.Stamp, cancellationToken: token))!;
        await Assert.ThrowsAsync<DbUpdateException>(() => store.RotateAsync(RefreshTokenSecret.Hash(first.RefreshToken),
            RefreshTokenSecret.Hash(second.RefreshToken), clock.GetUtcNow(), token));

        Assert.NotNull(await sessions.RotateAsync(first.RefreshToken, cancellationToken: token));
        Assert.NotNull(await sessions.RotateAsync(second.RefreshToken, cancellationToken: token));

        ITokenRevocationStore revocations = fixture.Provider.GetRequiredService<ITokenRevocationStore>();
        string key = RefreshTokenSecret.Hash("revocation-key");
        Assert.False(await revocations.IsRevokedAsync(key, token));
        await Assert.ThrowsAsync<ArgumentException>(() => revocations.IsRevokedAsync("bad", token));
        await revocations.RevokeAsync(key, clock.GetUtcNow().AddMinutes(-1), token);
        Assert.False(await revocations.IsRevokedAsync(key, token));

        await Task.WhenAll(revocations.RevokeAsync(key, clock.GetUtcNow().AddMinutes(5), token),
            revocations.RevokeAsync(key, clock.GetUtcNow().AddMinutes(1), token));
        fixture.Clock.Now += TimeSpan.FromMinutes(2);
        Assert.True(await revocations.IsRevokedAsync(key, token));
        fixture.Clock.Now += TimeSpan.FromMinutes(4);
        Assert.False(await revocations.IsRevokedAsync(key, token));
    }

    [Fact]
    public async Task RegistrationAndSessionGuards_FailClosed()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ServiceCollection registrations = new();
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddCraftIdentitySecurity<DefaultContext>(_ => { }, _ => { }));
        Assert.Throws<ArgumentNullException>(() => registrations.AddCraftIdentitySecurity<DefaultContext>(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => registrations.AddCraftIdentitySecurity<DefaultContext>(_ => { }, null!));
        Assert.Same(registrations, registrations.AddCraftIdentitySecurity<DefaultContext>(
            options => options.UseSqlite("Data Source=:memory:"), _ => { }, options => options.RefreshLifetime = TimeSpan.Zero));
        Assert.Throws<InvalidOperationException>(() => registrations.AddCraftIdentitySecurity<DefaultContext>(_ => { }, _ => { }));
        ServiceCollection existingContext = new();
        existingContext.AddDbContext<DefaultContext>(options => options.UseSqlite("Data Source=:memory:"));
        Assert.Throws<InvalidOperationException>(() => existingContext.AddCraftIdentitySecurity<DefaultContext>(_ => { }, _ => { }));
        ServiceCollection existingAuthentication = new();
        existingAuthentication.AddCraftAuthentication(_ => { });
        Assert.Throws<InvalidOperationException>(() => existingAuthentication.AddCraftIdentitySecurity<DefaultContext>(_ => { }, _ => { }));

        await using (ServiceProvider invalid = registrations.BuildServiceProvider())
            Assert.Throws<OptionsValidationException>(() => invalid.GetRequiredService<IOptions<IdentitySessionOptions>>().Value);

        await using Database fixture = await Database.CreateAsync("Sqlite", token);
        IIdentitySessions<long> sessions = fixture.Provider.GetRequiredService<IIdentitySessions<long>>();
        IRefreshSessionStore<long> store = fixture.Provider.GetRequiredService<IRefreshSessionStore<long>>();
        ITokenPrincipalValidator validator = fixture.Provider.GetRequiredService<ITokenPrincipalValidator>();
        ITenantStore<long> tenants = fixture.Provider.GetRequiredService<ITenantStore<long>>();
        ITenantAccessPolicy<long> policy = fixture.Provider.GetRequiredService<ITenantAccessPolicy<long>>();

        await Assert.ThrowsAsync<ArgumentException>(() => sessions.StartAsync(0L, fixture.Stamp, cancellationToken: token));
        await Assert.ThrowsAsync<ArgumentException>(() => sessions.StartAsync(1L, " ", cancellationToken: token));
        await Assert.ThrowsAsync<ArgumentException>(() => tenants.FindAsync(" ", token).AsTask());
        Assert.Null(await tenants.FindAsync(new string('a', 257), token));
        Assert.Null(await sessions.StartAsync(1, fixture.Stamp, " ", token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => store.CreateAsync(null!, token));

        TenantInfo<long> main = (await tenants.FindAsync("main", token))!;
        Assert.False(await policy.CanAccessAsync(Principal("0"), main, token));
        Assert.False(await policy.CanAccessAsync(Principal("malformed"), main, token));
        Assert.False(await policy.CanAccessAsync(Principal("1"), new TenantInfo<long>(3, "inactive", false), token));

        IssuedIdentitySession issued = (await sessions.StartAsync(1, fixture.Stamp, cancellationToken: token))!;
        Assert.False(await validator.ValidateAsync(new ClaimsPrincipal(), token));
        ClaimsPrincipal bogus = new(new ClaimsIdentity([new Claim("sid", Guid.NewGuid().ToString("N")), new Claim("sub", "1")], "test"));
        Assert.False(await validator.ValidateAsync(bogus, token));
        await sessions.RevokeAsync(bogus, token);
        await Assert.ThrowsAsync<ArgumentNullException>(() => sessions.RevokeAsync(null!, token));

        IDbContextFactory<AuthContext> factory = fixture.Provider.GetRequiredService<IDbContextFactory<AuthContext>>();
        await using (AuthContext context = await factory.CreateDbContextAsync(token))
        {
            List<string> hashes = await context.Database.SqlQueryRaw<string>("SELECT TokenHash AS Value FROM CraftRefreshTokens").ToListAsync(token);
            Assert.Equal(RefreshTokenSecret.Hash(issued.RefreshToken), Assert.Single(hashes));
            CraftUser<long> account = await context.Users.SingleAsync(row => row.Id == 1, token);
            account.IsActive = false;
            await context.SaveChangesAsync(token);
        }

        Assert.Null(await fixture.Provider.GetRequiredService<JwtTokenService>().ValidateAsync(issued.AccessToken, token));
        Assert.False(await policy.CanAccessAsync(Principal("1"), main, token));
        Assert.Null(await sessions.RotateAsync(issued.RefreshToken, cancellationToken: token));
    }

    [Fact]
    public async Task IndependentKeyTypes_UseGuidTenantAndStringAccount()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string path = Path.Combine(Path.GetTempPath(), $"craft-security-{Guid.NewGuid():N}.db");
        ServiceCollection services = new();
        services.AddLogging();
        services.AddCraftIdentitySecurity<StringAccountContext, CraftUser<string>, CraftRole<string>, string, Guid>(
            options => options.UseSqlite($"Data Source={path}"), options =>
            {
                options.Issuer = "generic-test";
                options.Audience = "api";
                options.ActiveKeyId = "test";
                options.SigningKeys = new() { ["test"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
            });

        await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        IDbContextFactory<StringAccountContext> factory = provider.GetRequiredService<IDbContextFactory<StringAccountContext>>();
        try
        {
            await using AsyncServiceScope scope = provider.CreateAsyncScope();
            StringAccountContext context = scope.ServiceProvider.GetRequiredService<StringAccountContext>();
            await context.Database.EnsureCreatedAsync(token);
            CraftUser<string> user = new() { Id = "acct", UserName = "account" };
            UserManager<CraftUser<string>> users = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<string>>>();
            Assert.True((await users.CreateAsync(user)).Succeeded);
            Guid tenantId = Guid.NewGuid();
            context.Tenants.Add(new() { Id = tenantId, Identifier = "guid-tenant" });
            context.Memberships.Add(new() { UserId = user.Id, TenantId = tenantId });
            await context.SaveChangesAsync(token);

            IIdentitySessions<string> sessions = provider.GetRequiredService<IIdentitySessions<string>>();
            IssuedIdentitySession issued = (await sessions.StartAsync(user.Id, user.SecurityStamp!, "guid-tenant", token))!;
            JwtTokenService jwt = provider.GetRequiredService<JwtTokenService>();
            Assert.Equal(user.Id, (await jwt.ValidateAsync(issued.AccessToken, token))!.FindFirst("sub")!.Value);
            Assert.NotNull(await sessions.RotateAsync(issued.RefreshToken, "guid-tenant", token));
        }
        finally
        {
            await using StringAccountContext context = await factory.CreateDbContextAsync(token);
            await context.Database.EnsureDeletedAsync(token);
        }
    }

    public sealed class StringAccountContext(DbContextOptions<StringAccountContext> options)
        : CraftSecurityDbContext<CraftUser<string>, CraftRole<string>, string, Guid>(options);

    public sealed class DefaultContext(DbContextOptions<DefaultContext> options) : CraftSecurityDbContext(options);

    private static async Task<bool> AuthenticateAsync(IServiceProvider provider, string access, CancellationToken token)
    {
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        DefaultHttpContext context = new() { RequestServices = scope.ServiceProvider, RequestAborted = token };
        context.Request.Headers.Authorization = "Bearer " + access;

        return (await context.AuthenticateAsync(Craft.Authentication.ServiceCollectionExtensions.Scheme)).Succeeded;
    }

    private static ClaimsPrincipal Principal(string id) => new(new ClaimsIdentity([new Claim("sub", id)], "test"));

    public sealed class AuthContext(DbContextOptions<AuthContext> options)
        : CraftSecurityDbContext<CraftUser<long>, CraftRole<long>, long, long>(options);

    public sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Database : IAsyncDisposable
    {
        private readonly Action<DbContextOptionsBuilder> _configure;
        private readonly string _signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        private readonly string? _file;

        private Database(string database)
        {
            if (database == "SqlServer")
            {
                Microsoft.Data.SqlClient.SqlConnectionStringBuilder builder = new(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER"));
                Assert.StartsWith("craft_test_", builder.InitialCatalog);
                builder.InitialCatalog = "craft_test_identity_security";
                _configure = options => options.UseSqlServer(builder.ConnectionString);
            }
            else if (database == "PostgreSql")
            {
                Npgsql.NpgsqlConnectionStringBuilder builder = new(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"));
                Assert.Equal("craft_test_identity_security_postgresql", builder.Database);
                _configure = options => options.UseNpgsql(builder.ConnectionString);
            }
            else
            {
                _file = Path.Combine(Path.GetTempPath(), "craft-security-" + Guid.NewGuid().ToString("N") + ".db");
                _configure = options => options.UseSqlite($"Data Source={_file}");
            }

            Provider = CreateProvider();
        }

        public Clock Clock { get; } = new();
        public ServiceProvider Provider { get; }
        public string Stamp { get; private set; } = string.Empty;

        public ServiceProvider CreateProvider()
        {
            ServiceCollection services = new();
            Register(services);
            return services.BuildServiceProvider(validateScopes: true);
        }

        public void Register(IServiceCollection services)
        {
            services.AddLogging();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddCraftIdentitySecurity<AuthContext, CraftUser<long>, CraftRole<long>, long, long>(_configure, options =>
            {
                options.Issuer = "identity-test";
                options.Audience = "api";
                options.ActiveKeyId = "test";
                options.SigningKeys = new() { ["test"] = _signingKey };
            });

        }

        public static async Task<Database> CreateAsync(string database, CancellationToken token)
        {
            Database fixture = new(database);
            try
            {
                await using AsyncServiceScope scope = fixture.Provider.CreateAsyncScope();
                AuthContext context = scope.ServiceProvider.GetRequiredService<AuthContext>();
                await context.Database.EnsureDeletedAsync(token);
                await context.Database.EnsureCreatedAsync(token);
                UserManager<CraftUser<long>> manager = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<long>>>();
                CraftUser<long> first = new() { UserName = "first" };
                CraftUser<long> second = new() { UserName = "second" };
                Assert.True((await manager.CreateAsync(first, "Valid-Test-123!")).Succeeded);
                Assert.True((await manager.CreateAsync(second, "Valid-Test-456!")).Succeeded);
                Assert.True(await manager.CheckPasswordAsync(first, "Valid-Test-123!"));
                Assert.Equal(1L, first.Id);
                Assert.Equal(2L, second.Id);
                fixture.Stamp = first.SecurityStamp!;
                context.Tenants.AddRange(new() { Id = 1, Identifier = "main" }, new() { Id = 2, Identifier = "other" },
                    new() { Id = 3, Identifier = "inactive", IsActive = false }, new() { Id = 4, Identifier = "expired" });
                context.Memberships.AddRange(new() { UserId = 1, TenantId = 1 }, new() { UserId = 2, TenantId = 2 },
                    new() { UserId = 1, TenantId = 3 }, new() { UserId = 1, TenantId = 4, ExpiresAtUtcTicks = fixture.Clock.Now.UtcTicks });
                await context.SaveChangesAsync(token);

                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await using (AuthContext context = await Provider.GetRequiredService<IDbContextFactory<AuthContext>>().CreateDbContextAsync())
                await context.Database.EnsureDeletedAsync();

            await Provider.DisposeAsync();
            if (_file is not null)
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                File.Delete(_file);
            }
        }
    }
}
