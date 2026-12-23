using Craft.Core.Results;

namespace Craft.Files;

public interface IFileService
{
    /// <summary>Reads from the stream's current position without seeking or disposing the caller's stream.</summary>
    Task<Result<FileMetadata>> UploadAsync(Stream content, string fileName, string uploadType,
        CancellationToken cancellationToken = default);

    Task<Result<FileMetadata>> GetMetadataAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Returns an owned stream on success. IDs are resolved only within the current storage partition.</summary>
    Task<Result<FileDownload>> OpenReadAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
