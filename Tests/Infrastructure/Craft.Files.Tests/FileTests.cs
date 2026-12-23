using System.Security.Cryptography;
using Craft.Core.Abstractions;
using Craft.Core.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Craft.Files.Tests;

public sealed class FileTests : IDisposable
{
    #region Fields

    private readonly string _root = Path.Combine(Path.GetTempPath(), "craft-files-" + Guid.NewGuid().ToString("N"));
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    #endregion

    #region Methods

    [Fact]
    public async Task Upload_NonSeekableStream_PersistsMetadataAndContentAcrossProviders()
    {
        byte[] bytes = [1, 2, 3, 4];
        Guid id;
        using (ServiceProvider services = CreateServices())
        using (IServiceScope scope = services.CreateScope())
        {
            IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
            using NonSeekableStream input = new(bytes);
            FileMetadata metadata = (await files.UploadAsync(input, "Document.TXT", "documents", Token)).Value;
            id = metadata.Id;

            Assert.NotEqual(Guid.Empty, id);
            Assert.Equal("Document.TXT", metadata.FileName);
            Assert.Equal("documents", metadata.UploadType);
            Assert.Equal(bytes.Length, metadata.SizeInBytes);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), metadata.Sha256);
            Assert.True(input.CanRead);
            Assert.Single(Directory.EnumerateDirectories(Path.Combine(_root, "global")));
        }

        using ServiceProvider restarted = CreateServices();
        using IServiceScope next = restarted.CreateScope();
        IFileService reader = next.ServiceProvider.GetRequiredService<IFileService>();
        FileMetadata stored = (await reader.GetMetadataAsync(id, Token)).Value;
        await using (FileDownload download = (await reader.OpenReadAsync(id, Token)).Value)
        {
            Assert.Equal(stored, download.Metadata);
            using MemoryStream output = new();
            await download.Content.CopyToAsync(output, Token);
            Assert.Equal(bytes, output.ToArray());
        }

        Assert.True((await reader.DeleteAsync(id, Token)).IsSuccess);
        Assert.Equal(ErrorKind.NotFound, (await reader.OpenReadAsync(id, Token)).Errors.Single().Kind);
        Assert.Equal(ErrorKind.NotFound, (await reader.GetMetadataAsync(id, Token)).Errors.Single().Kind);
        Assert.Equal(ErrorKind.NotFound, (await reader.DeleteAsync(id, Token)).Errors.Single().Kind);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_root, "global")));
    }

    [Fact]
    public async Task Upload_SameNameConcurrentWritesNeverReplace()
    {
        using ServiceProvider services = CreateServices();
        using IServiceScope scope = services.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        using MemoryStream first = new([1]);
        using MemoryStream second = new([2]);
        Result<FileMetadata>[] results = await Task.WhenAll(files.UploadAsync(first, "a.txt", "documents", Token),
            files.UploadAsync(second, "a.txt", "documents", Token));

        Assert.NotEqual(results[0].Value.Id, results[1].Value.Id);
        for (int index = 0; index < results.Length; index++)
        {
            await using FileDownload download = (await files.OpenReadAsync(results[index].Value.Id, Token)).Value;
            Assert.Equal(index + 1, download.Content.ReadByte());
        }
    }

    [Fact]
    public async Task Upload_ReadsFromCurrentPositionAndEnforcesActualLimit()
    {
        using ServiceProvider services = CreateServices(maximumBytes: 4);
        using IServiceScope scope = services.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();

        using MemoryStream remaining = new([9, 9, 1, 2, 3, 4]);
        remaining.Position = 2;
        Assert.Equal(4L, (await files.UploadAsync(remaining, "a.txt", "documents", Token)).Value.SizeInBytes);

        using NonSeekableStream tooLarge = new([1, 2, 3, 4, 5, 6, 7]);
        Result<FileMetadata> rejected = await files.UploadAsync(tooLarge, "a.txt", "documents", Token);
        Assert.Equal("files.size", rejected.Errors.Single().Code);
        Assert.Equal(5, tooLarge.BytesRead);

        using MemoryStream empty = new([]);
        Assert.Equal("files.empty", (await files.UploadAsync(empty, "a.txt", "documents", Token)).Errors.Single().Code);
        Assert.Single(Directory.EnumerateFileSystemEntries(Path.Combine(_root, "global")));
    }

    [Fact]
    public async Task Upload_LargeGeneratedStreamUsesBoundedReads()
    {
        const int size = 3 * 1024 * 1024 + 17;
        using ServiceProvider services = CreateServices(maximumBytes: size);
        using IServiceScope scope = services.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        using GeneratedStream input = new(size);

        FileMetadata metadata = (await files.UploadAsync(input, "large.txt", "documents", Token)).Value;
        Assert.Equal(size, metadata.SizeInBytes);
        Assert.InRange(input.LargestRead, 1, 64 * 1024);
        await using FileDownload download = (await files.OpenReadAsync(metadata.Id, Token)).Value;
        Assert.Equal(size, download.Content.Length);
        Assert.Equal(metadata.Sha256, Convert.ToHexString(await SHA256.HashDataAsync(download.Content, Token)));
    }

    [Theory]
    [InlineData("../a.txt")]
    [InlineData("..\\a.txt")]
    [InlineData("/a.txt")]
    [InlineData("C:\\a.txt")]
    [InlineData("a.txt:alternate")]
    [InlineData("a.txt ")]
    [InlineData("a.txt.")]
    [InlineData("a\r\n.txt")]
    [InlineData("a\u202E.txt")]
    [InlineData("a.exe")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task Upload_UnsafeNameOrExtension_RejectedBeforeStorage(string name)
    {
        using ServiceProvider services = CreateServices();
        using IServiceScope scope = services.CreateScope();
        using MemoryStream input = new([1]);
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();

        Result<FileMetadata> outcome = await files.UploadAsync(input, name, "documents", Token);

        Assert.Equal("files.file_name", outcome.Errors.Single().Code);
        Assert.Equal(0, input.Position);
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task Upload_UnknownTypeAndInvalidUnicodeOrLength_FailsClosed()
    {
        using ServiceProvider services = CreateServices();
        using IServiceScope scope = services.CreateScope();
        using MemoryStream input = new([1]);
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();

        Assert.Equal("files.upload_type", (await files.UploadAsync(input, "a.txt", "missing", Token)).Errors.Single().Code);
        Assert.Equal("files.upload_type", (await files.UploadAsync(input, "a.txt", "../documents", Token)).Errors.Single().Code);
        Assert.Equal("files.file_name", (await files.UploadAsync(input, "\uD800.txt", "documents", Token)).Errors.Single().Code);
        Assert.Equal("files.file_name", (await files.UploadAsync(input, new string('अ', 100) + ".txt", "documents", Token)).Errors.Single().Code);
        Assert.Equal("files.file_name", (await files.UploadAsync(input, new string('a', 256) + ".txt", "documents", Token)).Errors.Single().Code);
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task Upload_FailedOrCancelledStreamLeavesNoPublishedOrStagedObject()
    {
        using ServiceProvider services = CreateServices();
        using IServiceScope scope = services.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        using InterruptingStream broken = new(() => throw new IOException("Failed source stream."));
        using CancellationTokenSource cancelled = new();

        await Assert.ThrowsAsync<IOException>(() => files.UploadAsync(broken, "a.txt", "documents", Token));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_root, "global")));

        using InterruptingStream interrupted = new(cancelled.Cancel);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.UploadAsync(interrupted, "a.txt", "documents", cancelled.Token));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_root, "global")));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.UploadAsync(interrupted, "a.txt", "documents", cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.OpenReadAsync(Guid.NewGuid(), cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.GetMetadataAsync(Guid.NewGuid(), cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => files.DeleteAsync(Guid.NewGuid(), cancelled.Token));
    }

    [Fact]
    public async Task TenantFiles_CurrentTrustedTenantOnlyAndNoGlobalFallback()
    {
        using ServiceProvider services = CreateTenantServices<long>();
        using IServiceScope first = services.CreateScope();
        Tenant<long> main = first.ServiceProvider.GetRequiredService<Tenant<long>>();
        main.Id = 1;
        IFileService files = first.ServiceProvider.GetRequiredService<IFileService>();
        using MemoryStream input = new([1]);
        Guid id = (await files.UploadAsync(input, "a.txt", "documents", Token)).Value.Id;

        using IServiceScope second = services.CreateScope();
        Tenant<long> other = second.ServiceProvider.GetRequiredService<Tenant<long>>();
        other.Id = 2;
        IFileService isolated = second.ServiceProvider.GetRequiredService<IFileService>();

        Assert.Equal(ErrorKind.NotFound, (await isolated.GetMetadataAsync(id, Token)).Errors.Single().Kind);
        Assert.Equal(ErrorKind.NotFound, (await isolated.OpenReadAsync(id, Token)).Errors.Single().Kind);
        Assert.Equal(ErrorKind.NotFound, (await isolated.DeleteAsync(id, Token)).Errors.Single().Kind);
        Assert.True((await files.GetMetadataAsync(id, Token)).IsSuccess);
        Assert.False(Directory.Exists(Path.Combine(_root, "global")));

        other.IsAvailable = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => isolated.OpenReadAsync(id, Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => isolated.UploadAsync(input, "a.txt", "documents", Token));
        other.IsAvailable = true;
        other.Id = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => isolated.DeleteAsync(id, Token));

        using ServiceProvider global = CreateServices();
        using IServiceScope globalScope = global.CreateScope();
        Assert.True((await globalScope.ServiceProvider.GetRequiredService<IFileService>().GetMetadataAsync(id, Token)).IsFailure);
    }

    [Fact]
    public async Task TenantFiles_StringAndGuidPartitionsAreTypedAndNoRawTenantPathIsUsed()
    {
        using ServiceProvider strings = CreateTenantServices<string>();
        using IServiceScope scope = strings.CreateScope();
        Tenant<string> tenant = scope.ServiceProvider.GetRequiredService<Tenant<string>>();
        tenant.Id = "../other";
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        using MemoryStream input = new([1]);
        Guid id = (await files.UploadAsync(input, "a.txt", "documents", Token)).Value.Id;
        Assert.StartsWith("tenant-", Path.GetFileName(Assert.Single(Directory.EnumerateDirectories(_root))));

        tenant.Id = " ";
        await Assert.ThrowsAsync<InvalidOperationException>(() => files.GetMetadataAsync(id, Token));

        using ServiceProvider guids = CreateTenantServices<Guid>();
        using IServiceScope guidScope = guids.CreateScope();
        Tenant<Guid> guid = guidScope.ServiceProvider.GetRequiredService<Tenant<Guid>>();
        guid.Id = Guid.Empty;
        IFileService guidFiles = guidScope.ServiceProvider.GetRequiredService<IFileService>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => guidFiles.GetMetadataAsync(id, Token));

        guid.Id = Guid.NewGuid();
        Assert.True((await guidFiles.GetMetadataAsync(id, Token)).IsFailure);
    }

    [Fact]
    public async Task OpenRead_MissingIdAndCorruptedStorage_ReturnsNotFoundOrThrows()
    {
        using ServiceProvider services = CreateServices();
        using IServiceScope scope = services.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        Assert.True((await files.GetMetadataAsync(Guid.Empty, Token)).IsFailure);
        Assert.True((await files.OpenReadAsync(Guid.Empty, Token)).IsFailure);
        Assert.True((await files.DeleteAsync(Guid.Empty, Token)).IsFailure);

        using MemoryStream input = new([1]);
        Guid id = (await files.UploadAsync(input, "a.txt", "documents", Token)).Value.Id;
        string directory = Path.Combine(_root, "global", id.ToString("N"));
        await File.WriteAllBytesAsync(Path.Combine(directory, "content"), [1, 2], Token);
        await Assert.ThrowsAsync<InvalidDataException>(() => files.OpenReadAsync(id, Token));

        await File.WriteAllTextAsync(Path.Combine(directory, "metadata.json"), "null", Token);
        await Assert.ThrowsAsync<InvalidDataException>(() => files.GetMetadataAsync(id, Token));

        await File.WriteAllTextAsync(Path.Combine(directory, "metadata.json"), new string('a', 8193), Token);
        await Assert.ThrowsAsync<InvalidDataException>(() => files.GetMetadataAsync(id, Token));
    }

    [Fact]
    public async Task Storage_RejectsNonDirectoryPartitionAndMissingContent()
    {
        Directory.CreateDirectory(_root);
        string partition = Path.Combine(_root, "global");
        await File.WriteAllTextAsync(partition, "not a directory", Token);
        using ServiceProvider services = CreateServices();
        using IServiceScope scope = services.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        using MemoryStream input = new([1]);

        await Assert.ThrowsAsync<IOException>(() => files.UploadAsync(input, "a.txt", "documents", Token));
        File.Delete(partition);
        Guid id = (await files.UploadAsync(input, "a.txt", "documents", Token)).Value.Id;
        string content = Path.Combine(partition, id.ToString("N"), "content");
        File.Delete(content);
        await Assert.ThrowsAsync<IOException>(() => files.OpenReadAsync(id, Token));
        await Assert.ThrowsAsync<IOException>(() => files.DeleteAsync(id, Token));
    }

    [Fact]
    public async Task Upload_DisposedInputFailsBeforeStorage()
    {
        using ServiceProvider services = CreateServices();
        using IServiceScope scope = services.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        MemoryStream input = new();
        input.Dispose();

        await Assert.ThrowsAsync<ArgumentException>(() => files.UploadAsync(input, "a.txt", "documents", Token));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task Storage_RejectsLinkedDirectoriesAndFileLeavesOnUnix()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows requires additional privileges.");

        string outside = _root + "-outside";
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(_root);
        try
        {
            string partition = Path.Combine(_root, "global");
            Directory.CreateSymbolicLink(partition, outside);
            using ServiceProvider services = CreateServices();
            using IServiceScope scope = services.CreateScope();
            IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
            using MemoryStream input = new([1]);
            await Assert.ThrowsAsync<IOException>(() => files.UploadAsync(input, "a.txt", "documents", Token));
            await Assert.ThrowsAsync<IOException>(() => files.OpenReadAsync(Guid.NewGuid(), Token));
            Assert.Empty(Directory.EnumerateFileSystemEntries(outside));

            Directory.Delete(partition);
            Guid id = (await files.UploadAsync(input, "a.txt", "documents", Token)).Value.Id;
            string content = Path.Combine(partition, id.ToString("N"), "content");
            string unrelated = Path.Combine(outside, "unrelated");
            await File.WriteAllBytesAsync(unrelated, [9], Token);
            File.Delete(content);
            File.CreateSymbolicLink(content, unrelated);
            await Assert.ThrowsAsync<IOException>(() => files.OpenReadAsync(id, Token));
            await Assert.ThrowsAsync<IOException>(() => files.DeleteAsync(id, Token));
            Assert.Equal(new byte[] { 9 }, await File.ReadAllBytesAsync(unrelated, Token));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task Registration_ValidatesPolicyAtStartupAndRejectsAmbiguousOrUnsafeConfiguration()
    {
        using IHost host = new HostBuilder().ConfigureServices(services => services.AddCraftLocalFiles(_root, _ => { })).Build();
        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Token));

        ServiceCollection services = new();
        Assert.Throws<ArgumentException>(() => services.AddCraftLocalFiles("relative", Configure));
        Assert.Throws<ArgumentException>(() => services.AddCraftLocalFiles(Path.GetPathRoot(_root)!, Configure));
        Assert.Throws<NotSupportedException>(() => services.AddCraftTenantLocalFiles<double>(_root, Configure));
        services.AddCraftLocalFiles(_root, Configure);
        Assert.Throws<InvalidOperationException>(() => services.AddCraftLocalFiles(_root, Configure));
    }

    [Theory]
    [InlineData("documents", 0, ".txt")]
    [InlineData("documents", -1, ".txt")]
    [InlineData("documents", long.MaxValue, ".txt")]
    [InlineData("documents", 10, ".*")]
    [InlineData("documents", 10, "txt")]
    [InlineData("../documents", 10, ".txt")]
    public void Registration_RejectsInvalidUploadPolicies(string name, long max, string extension)
    {
        ServiceCollection services = new();
        services.AddCraftLocalFiles(_root, options => options.UploadTypes.Add(name,
            new() { MaximumBytes = max, AllowedExtensions = [extension] }));
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        Assert.Throws<OptionsValidationException>(() => scope.ServiceProvider.GetRequiredService<IFileService>());
    }

    private ServiceProvider CreateServices(long maximumBytes = 1024)
    {
        ServiceCollection services = new();
        services.AddCraftLocalFiles(_root, options => options.UploadTypes.Add("documents",
            new() { MaximumBytes = maximumBytes, AllowedExtensions = [".txt"] }));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private ServiceProvider CreateTenantServices<TKey>() where TKey : notnull
    {
        ServiceCollection services = new();
        services.AddScoped<Tenant<TKey>>();
        services.AddScoped<ICurrentTenant<TKey>>(provider => provider.GetRequiredService<Tenant<TKey>>());
        services.AddCraftTenantLocalFiles<TKey>(_root, Configure);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static void Configure(FileUploadOptions options)
        => options.UploadTypes.Add("documents", new() { AllowedExtensions = [".txt"] });

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    #endregion

    #region Nested Types

    private sealed class Tenant<TKey> : ICurrentTenant<TKey> where TKey : notnull
    {
        public TKey Id { get; set; } = default!;
        public string? Identifier => null;
        public bool IsAvailable { get; set; } = true;

        public bool TryGetId(out TKey id)
        {
            id = Id;
            return IsAvailable;
        }
    }

    private class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public int BytesRead { get; private set; }
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int count = await base.ReadAsync(buffer, cancellationToken);
            BytesRead += count;
            return count;
        }
    }

    private sealed class GeneratedStream(int length) : Stream
    {
        private int _remaining = length;
        public int LargestRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LargestRead = Math.Max(LargestRead, buffer.Length);
            int read = Math.Min(buffer.Length, _remaining);
            buffer.Span[..read].Fill(42);
            _remaining -= read;
            return ValueTask.FromResult(read);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class InterruptingStream(Action interrupt) : NonSeekableStream([1, 2, 3])
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (BytesRead > 0)
                interrupt();

            return base.ReadAsync(buffer, cancellationToken);
        }
    }

    #endregion
}
