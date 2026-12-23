using System.Security.Cryptography;
using System.Text.Json;
using Craft.Core.Results;

namespace Craft.Files;

internal sealed class LocalFileStorageProvider : IFileStorageProvider
{
    #region Fields

    private const string ContentName = "content";
    private const string MetadataName = "metadata.json";
    private const int BufferSize = 64 * 1024;
    private readonly string _root;

    #endregion

    #region Constructors

    public LocalFileStorageProvider(string storageRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
        if (!Path.IsPathFullyQualified(storageRoot))
            throw new ArgumentException("Use an absolute, private storage directory.", nameof(storageRoot));

        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(storageRoot));
        if (_root == Path.GetPathRoot(_root))
            throw new ArgumentException("Use a dedicated directory, not a filesystem root.", nameof(storageRoot));
    }

    #endregion

    #region Methods

    public async Task<Result<FileMetadata>> WriteAsync(FileStorageKey key, Stream content, string fileName,
        string uploadType, long maximumBytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string partition = Path.Combine(_root, key.Partition);
        EnsureDirectory(partition);
        string destination = FileDirectory(key);
        string staging = Path.Combine(partition, ".upload-" + Guid.NewGuid().ToString("N"));
        CreatePrivateDirectory(staging);
        bool published = false;

        try
        {
            long size = 0;
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[BufferSize];
            await using (FileStream output = new(Path.Combine(staging, ContentName), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                while (true)
                {
                    int count = (int)Math.Min(buffer.Length, maximumBytes - size + 1);
                    int read = await content.ReadAsync(buffer.AsMemory(0, count), cancellationToken);
                    if (read == 0)
                        break;

                    if (read > maximumBytes - size)
                        return Result<FileMetadata>.Failure(new Error("files.size", "The file exceeds the permitted size.", ErrorKind.Validation, "content"));

                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    hash.AppendData(buffer, 0, read);
                    size += read;
                }

                if (size == 0)
                    return Result<FileMetadata>.Failure(new Error("files.empty", "The file is empty.", ErrorKind.Validation, "content"));

                await output.FlushAsync(cancellationToken);
            }

            FileMetadata metadata = new(key.Id, fileName, uploadType, size, Convert.ToHexString(hash.GetHashAndReset()), DateTimeOffset.UtcNow);
            await using (FileStream output = new(Path.Combine(staging, MetadataName), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(output, metadata, cancellationToken: cancellationToken);
                await output.FlushAsync(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            // Publish the complete object via a same-directory rename; never expose a partial upload.
            Directory.Move(staging, destination);
            published = true;
            return Result<FileMetadata>.Success(metadata);
        }
        finally
        {
            if (!published)
                Directory.Delete(staging, recursive: true);
        }
    }

    public async Task<FileMetadata?> GetMetadataAsync(FileStorageKey key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string directory = FileDirectory(key);
        if (!DirectoryAvailable(directory))
            return null;

        try
        {
            return await ReadMetadataAsync(key, directory, cancellationToken);
        }
        catch (IOException) when (!DirectoryAvailable(directory))
        {
            return null;
        }
    }

    public async Task<FileDownload?> OpenReadAsync(FileStorageKey key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string directory = FileDirectory(key);
        if (!DirectoryAvailable(directory))
            return null;

        try
        {
            FileMetadata metadata = await ReadMetadataAsync(key, directory, cancellationToken);
            string path = Path.Combine(directory, ContentName);
            RequireRegularFile(path);

            FileStream content = new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            try
            {
                if (content.Length != metadata.SizeInBytes)
                    throw new InvalidDataException("Stored file content does not match its metadata.");

                cancellationToken.ThrowIfCancellationRequested();
                return new FileDownload(metadata, content);
            }
            catch
            {
                await content.DisposeAsync();
                throw;
            }
        }
        catch (IOException) when (!DirectoryAvailable(directory))
        {
            return null;
        }
    }

    public Task<bool> DeleteAsync(FileStorageKey key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string directory = FileDirectory(key);
        if (!DirectoryAvailable(directory))
            return Task.FromResult(false);

        string staging = Path.Combine(_root, key.Partition, ".delete-" + Guid.NewGuid().ToString("N"));

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            RequireRegularFile(Path.Combine(directory, ContentName));
            RequireRegularFile(Path.Combine(directory, MetadataName));
            Directory.Move(directory, staging);
        }
        catch (IOException) when (!DirectoryAvailable(directory))
        {
            return Task.FromResult(false);
        }

        Directory.Delete(staging, recursive: true);
        return Task.FromResult(true);
    }

    private string FileDirectory(FileStorageKey key)
        => Path.Combine(_root, key.Partition, key.Id.ToString("N"));

    private static async Task<FileMetadata> ReadMetadataAsync(FileStorageKey key, string directory, CancellationToken cancellationToken)
    {
        string path = Path.Combine(directory, MetadataName);
        RequireRegularFile(path);

        await using FileStream input = new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            4096, FileOptions.Asynchronous);
        if (input.Length > 8192)
            throw new InvalidDataException("Stored file metadata is too large.");

        FileMetadata? metadata = await JsonSerializer.DeserializeAsync<FileMetadata>(input, cancellationToken: cancellationToken);
        if (metadata is null || metadata.Id != key.Id || !FileNames.IsName(metadata.FileName)
            || !FileNames.IsUploadType(metadata.UploadType) || metadata.SizeInBytes <= 0
            || metadata.Sha256 is not { Length: 64 } || !metadata.Sha256.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("Invalid stored file metadata.");

        return metadata;
    }

    private static void EnsureDirectory(string path)
    {
        if (DirectoryAvailable(path))
            return;

        CreatePrivateDirectory(path);
        if (!DirectoryAvailable(path))
            throw new IOException("Unable to establish private file storage.");
    }

    private static void CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(path);
        else
            Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static bool DirectoryAvailable(string path)
    {
        // Check existing ancestors as well as the leaf. The host must exclusively control the storage tree.
        bool exists = true;
        for (DirectoryInfo? directory = new(path); directory is not null; directory = directory.Parent)
        {
            FileAttributes? attributes = Attributes(directory.FullName);
            if (attributes is null)
            {
                exists = false;
                continue;
            }

            if ((attributes.Value & FileAttributes.ReparsePoint) != 0 || (attributes.Value & FileAttributes.Directory) == 0)
                throw new IOException("File storage directories must not be links or non-directories.");
        }

        return exists;
    }

    private static void RequireRegularFile(string path)
    {
        FileAttributes? attributes = Attributes(path);
        if (attributes is null || (attributes.Value & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new IOException("Stored file is missing or is not a regular file.");
    }

    private static FileAttributes? Attributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    #endregion
}
