# Craft.Files

Optional .NET 11 file storage with no UI, ASP.NET, EF, cloud SDK or other infrastructure dependencies.
Reference this package and inject `IFileService`. The only Craft dependency is Craft.Core.

## Setup

Configure a dedicated absolute storage directory outside the web root with an explicit upload-type
allowlist. For tenant-owned storage, replace `AddCraftLocalFiles` with `AddCraftTenantLocalFiles`.
The host must establish a trusted `ICurrentTenant<KeyType>` (or use the generic overload for another
key type) before accessing the service.

```csharp
builder.Services.AddCraftLocalFiles(storageRoot, options =>
{
    options.UploadTypes["documents"] = new()
    {
        MaximumBytes = 10 * 1024 * 1024,
        AllowedExtensions = [".pdf", ".txt"]
    };
});
```

Use native options configuration or bind your host configuration in the registration action.
At least one named upload type is required. Names are exact and case-sensitive by default; extensions
are case-insensitive and must be explicit (no wildcard). Each type defaults to 10 MiB, configurable up
to 1 TiB. Empty files, unsafe names, unknown types and oversized streams produce validation failures.
Configuration is validated at startup and on first service resolution. One storage provider and one
scope mode (global or tenant) per service collection are intentionally supported; do not register
both or fall back from tenant storage to global storage.

```csharp
Result<FileMetadata> uploaded = await files.UploadAsync(content, "report.pdf", "documents", cancellationToken);
if (uploaded.IsSuccess)
{
    Guid id = uploaded.Value.Id;
    // Persist the opaque ID in your application record.
}
```

Persist that opaque ID in your application's record (not a filesystem location). Metadata includes
the original display name, upload type, actual byte count, SHA-256 checksum and UTC upload time.
Duplicate names do not overwrite previous uploads. The original input stream is read from its
current position, is never rewound or disposed, and may be non-seekable.

```csharp
Result<FileDownload> result = await files.OpenReadAsync(id, cancellationToken);
if (result.IsSuccess)
{
    await using FileDownload download = result.Value;
    await download.Content.CopyToAsync(destination, cancellationToken);
}
```

`GetMetadataAsync` retrieves metadata; `DeleteAsync` removes the object and metadata. Missing and
cross-tenant IDs return the same NotFound result. Cancellation and unexpected I/O failures propagate
to the host. Do not assume a timed-out/failed response proves that no operation committed (for example,
after a successful rename but before the caller received the result).

## Local storage

The provider uses a bounded 64 KiB streaming buffer, computes SHA-256 incrementally and enforces the
actual byte count, independently of declared length. Each file is written under a new opaque GUID
with a separate metadata file. The original name is never used in a storage path. Content and metadata
are staged under the same private partition, then published by a same-directory rename on a local
filesystem. Rejected, interrupted and cancelled uploads clean their temporary directory on ordinary
failure paths. Delete first removes the object from the live namespace by rename, then removes its
directory. Disk failures and process crashes can leave staged uploads or deleted objects; plan a
privileged maintenance/retention procedure. This is not a distributed transaction, filesystem fsync
guarantee, database transaction, or automatic crash-recovery system.

Tenant file keys use the trusted typed int, long, Guid or string ID (never a route/header/customer
identifier directly), hashed into an opaque directory. A missing or default tenant fails closed.
Partition hashes are not encryption or authorization. Resolve an immutable tenant in a short-lived
DI scope. The application owns tenant membership, resource/record ownership and permission checks;
knowing a file ID is not authorization. A partition is shared by its tenant's authorized service
callers; user-level or per-resource authorization belongs to the host. Use separate storage roots
for separate apps/environments.

Pre-provision the dedicated private directory with narrowly scoped OS permissions; created Unix
directories are owner-only, while Windows inherits its parent ACL. Never put the directory below
static-file roots or permit untrusted processes/users to write, link or replace any part of the tree.
Existing symlinks/reparse points in directories and object files are rejected. Portable pathname
checks do not defend against a hostile local filesystem actor racing the process, hard links or
host misconfiguration. The intended backend is a trusted local filesystem, not arbitrary network
shares. Test retention, quotas, backup/restore, free disk space, ACLs and crash semantics on the
actual deployment filesystem. A read already opened may finish while deletion takes place; concurrent
deletion with an open handle may also be refused by the filesystem.

## HTTP and content safety

Use server-side authentication/authorization before calling any of the four operations (including
metadata and delete). The [Catalog](../../../Samples/Craft.Catalog/README.md) demonstrates an
authenticated, tenant-scoped raw-stream endpoint with shared Result errors. Use native file/stream
results with response-owned stream disposal, attachment disposition, `application/octet-stream`,
`Cache-Control: no-store` and `X-Content-Type-Options: nosniff`. Bound request size at every proxy
and server, and apply request timeouts, concurrency/rate limits and aggregate storage quotas.
The configured upload extensions are a naming policy, **not content detection** or malware
validation. Do not render, execute, parse or distribute untrusted uploads without the appropriate
content signature/type validation and quarantine/scanner policy for your application.
No content type is inferred from an untrusted header or file extension.

There is no generated bearer download URL/token (an opaque ID is not a token), anonymous
file-serving, public path conversion, thumbnail generation, virus-scan success claim, or automatic
Blazor buffering. The V10 upload type and hash metadata concepts are retained; V10 file paths and
process-local token secrets are intentionally not compatible. Existing V10 data needs an
application-specific authorized migration. Direct multipart/form upload, browser components,
range/resumable upload/download and signed URLs are future host/provider capabilities, not implied
by the base stream API.

## Custom storage

Implement `IFileStorageProvider`, then register it with
`services.AddCraftFiles<MyProvider>(configure)` or
`services.AddCraftTenantFiles<TKey, MyProvider>(configure)` (default-key overload available).
The scoped adapter is trusted, receives only generated `FileStorageKey` and the validated policy, and
must enforce the actual byte limit, compute truthful metadata, avoid replacement, atomically make
complete content/metadata visible, clean cancellation/failed writes, isolate partitions, and return
missing results without exposing physical paths. It must provide its own provider-specific consistency
and security tests; a registration extension is not verification of Azure/S3 compatibility.
No provider dependencies are required by the base package.

## Verification

```sh
dotnet test --project Tests/Infrastructure/Craft.Files.Tests/Craft.Files.Tests.csproj -c Release
dotnet test --project Tests/Samples/Craft.Catalog.Tests/Craft.Catalog.Tests.csproj -c Release
```

The local provider tests cover real storage, persistence across providers, non-seekable and
multi-MiB inputs, length bounds, duplicate names, deletion, cancellation, invalid configuration,
tenant isolation and link rejection on Unix. The Catalog uses a unique temporary storage directory
per in-process TestServer session, cleaned at disposal. Its test credentials are not deployable.
