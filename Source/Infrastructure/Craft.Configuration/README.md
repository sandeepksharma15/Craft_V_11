# Craft.Configuration (P2.1)

Optional, host-independent configuration integration using native .NET configuration and options.
No custom configuration service, provider stack, dependency on ASP.NET Core, storage, or
application-wide registration is required.

## Consumer setup

```csharp
using Craft.Configuration;

builder.Services.AddCraftOptions<MailOptions>(builder.Configuration, "Mail")
    .Validate(options => options.Port != 25, "Mail port 25 is not permitted.");
```

```csharp
public sealed class MailOptions
{
    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; }
}
```

Inject IOptions<MailOptions>, IOptionsSnapshot<MailOptions> or IOptionsMonitor<MailOptions>
as appropriate. The registration returns the real OptionsBuilder<T> for further native
validation/configuration. It requires a present section, uses strict binding by default
(unknown keys and failed conversions are errors), validates data annotations and invokes
ValidateOnStart. For nested objects or collections, use the framework's
ValidateObjectMembers and ValidateEnumeratedItems attributes; custom validation can also use
IValidateOptions<T> or builder.Validate. A host may deliberately relax binding with
configureBinder: options => options.ErrorOnUnknownConfiguration = false.

For multiple independently configured instances, supply a name:

```csharp
builder.Services.AddCraftOptions<MailOptions>(builder.Configuration, "Mail:Primary", "primary");
builder.Services.AddCraftOptions<MailOptions>(builder.Configuration, "Mail:Backup", "backup");
```

Use IOptionsMonitor<MailOptions>.Get("primary") or the scoped IOptionsSnapshot<T>.Get(name).
IOptions<T>.Value uses only the default name. Avoid registering the same option type/name
twice unless intentionally composing native configurations.

## Providers, reload and secrets

Use Host.CreateApplicationBuilder or WebApplication.CreateBuilder with the standard host
configuration stack. JSON, environment JSON, development user secrets, environment variables
and command-line arguments are native providers; the host decides provider order (later
providers override earlier values). Add a real external secret/configuration provider when
the application needs one. Craft does not change provider precedence or perform cloud I/O.

Configure reload in the providers and consume IOptionsMonitor<T> or a fresh scope when
appropriate. An invalid reload is rejected by native options and may throw from reload
callbacks and subsequent reads; this library does not silently retain a last-known-good
value. IOptions<T> and existing snapshots retain already materialized values; immutable
security credentials and signing-key changes need an application-owned rotation/restart
policy. ValidateOnStart runs on actual host startup, not merely BuildServiceProvider.

Store secrets outside source control and appsettings files: use development user secrets for
local work and an appropriately protected production secret store/identity. Never dump
IConfiguration, option objects, connection strings, raw binding exceptions or secret values
to logs. Validation messages must not interpolate secrets; native/custom provider and binder
exceptions are not guaranteed to be sanitized. No secrets are written or logged by Craft.
Secret management, protection at rest, rotation, and provider outages remain host concerns.

## V10 migration choices

| V10 | V11 |
| --- | --- |
| IConfigurationService.Get/GetSection/Exists | Native IConfiguration and typed IOptions<T>; no duplicate wrapper. |
| IConfigurationService.Set/Reload/GetAllKeys | Provider-owned behavior; no general write-through or secret enumeration API. Native provider reload. |
| EnvironmentConfiguration/ConfigureEnvironment | Standard host configuration, explicit provider ordering and host environment. |
| ConfigurationValidator | Native typed validation with startup checks; no attempt to enumerate IOptionsMonitor<object>. |
| JsonConfigurationProvider | Native JSON configuration provider. |
| AzureKeyVaultProvider/AwsSecretsProvider | V10 placeholders intentionally not ported; use real official/application-selected providers. |
| ENC:/KeySafe and custom configuration decryption | Not ported; migrate secrets separately using protected stores. No silent plaintext fallback or configured-IV encryption. |
| DataProtectionEncryptor | If the application needs protected data, use framework Data Protection with explicit key management, separate from configuration. |

This preserves useful configuration workflows, not the V10 binary API. Legacy encrypted
values require a separate reviewed migration; do not pass them to V11 as usable secrets.
Native AOT/source-generated binding and validation and external cloud-provider integration
need verification in an actual consuming host and are not claimed here.

The Catalog binds its RepositoryOptions using AddCraftOptions before normal repository
registration. The xUnit v3 tests start real generic hosts to verify provider precedence,
named options, annotation/custom validation, unknown keys, failed conversion, monitoring,
required section removal and nested validation without echoing the test credential.
