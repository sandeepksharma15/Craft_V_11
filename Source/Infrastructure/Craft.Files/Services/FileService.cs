using Craft.Core.Results;
using Microsoft.Extensions.Options;

namespace Craft.Files;

internal sealed class FileService(IFileStorageProvider provider, IFilePartition partition,
    IOptions<FileUploadOptions> options) : IFileService
{
    private readonly FileUploadOptions _options = options.Value;

    public async Task<Result<FileMetadata>> UploadAsync(Stream content, string fileName, string uploadType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        cancellationToken.ThrowIfCancellationRequested();
        string scope = partition.GetPartition();

        if (!content.CanRead)
            throw new ArgumentException("The upload stream must be readable.", nameof(content));

        if (!FileNames.IsUploadType(uploadType) || !_options.UploadTypes.TryGetValue(uploadType, out UploadTypeOptions? policy))
            return Result<FileMetadata>.Failure(new Error("files.upload_type", "Unknown upload type.", ErrorKind.Validation, "uploadType"));

        if (!FileNames.IsName(fileName) || !policy.AllowedExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase))
            return Result<FileMetadata>.Failure(new Error("files.file_name", "The file name or extension is not allowed.", ErrorKind.Validation, "fileName"));

        FileStorageKey key = new(scope, Guid.NewGuid());
        Result<FileMetadata> result = await provider.WriteAsync(key, content, fileName, uploadType, policy.MaximumBytes, cancellationToken);
        EnsureUnchanged(scope);
        return result;
    }

    public async Task<Result<FileMetadata>> GetMetadataAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string scope = partition.GetPartition();
        FileMetadata? metadata = id == Guid.Empty ? null : await provider.GetMetadataAsync(new(scope, id), cancellationToken);
        EnsureUnchanged(scope);

        return metadata is null ? Result<FileMetadata>.Failure(Missing()) : Result<FileMetadata>.Success(metadata);
    }

    public async Task<Result<FileDownload>> OpenReadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string scope = partition.GetPartition();
        FileDownload? download = id == Guid.Empty ? null : await provider.OpenReadAsync(new(scope, id), cancellationToken);
        try
        {
            EnsureUnchanged(scope);
            return download is null ? Result<FileDownload>.Failure(Missing()) : Result<FileDownload>.Success(download);
        }
        catch
        {
            if (download is not null)
                await download.DisposeAsync();
            throw;
        }
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string scope = partition.GetPartition();
        bool deleted = id != Guid.Empty && await provider.DeleteAsync(new(scope, id), cancellationToken);
        EnsureUnchanged(scope);

        return deleted ? Result.Success() : Result.Failure(Missing());
    }

    private void EnsureUnchanged(string scope)
    {
        if (partition.GetPartition() != scope)
            throw new InvalidOperationException("The trusted file partition changed during the operation.");
    }

    private static Error Missing() => new("files.not_found", "File not found.", ErrorKind.NotFound);
}
