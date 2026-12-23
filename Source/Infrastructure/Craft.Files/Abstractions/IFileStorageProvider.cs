using Craft.Core.Results;

namespace Craft.Files;

/// <summary>Trusted storage adapter. Never expose this low-level contract directly to external callers.</summary>
public interface IFileStorageProvider
{
    /// <summary>Enforce the actual byte limit, compute size/hash and publish content and metadata together without replacing existing files.
    /// Failed or cancelled writes must not publish a partial file. Do not dispose the source stream.</summary>
    Task<Result<FileMetadata>> WriteAsync(FileStorageKey key, Stream content, string fileName, string uploadType,
        long maximumBytes, CancellationToken cancellationToken = default);

    Task<FileMetadata?> GetMetadataAsync(FileStorageKey key, CancellationToken cancellationToken = default);

    Task<FileDownload?> OpenReadAsync(FileStorageKey key, CancellationToken cancellationToken = default);

    /// <summary>Remove the file and its metadata. Return false if absent; propagate infrastructure failures.</summary>
    Task<bool> DeleteAsync(FileStorageKey key, CancellationToken cancellationToken = default);
}
