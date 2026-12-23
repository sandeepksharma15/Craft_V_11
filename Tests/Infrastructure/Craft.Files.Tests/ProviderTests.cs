using System.Diagnostics.CodeAnalysis;
using Craft.Core.Abstractions;
using Craft.Core.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Files.Tests;

public sealed class ProviderTests
{
    [Fact]
    public async Task Registration_CustomProviderUsesOpaqueKeysAndValidatedPolicy()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ServiceCollection services = new();
        services.AddCraftFiles<RecordingProvider>(Configure);
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        RecordingProvider backend = Assert.IsType<RecordingProvider>(scope.ServiceProvider.GetRequiredService<IFileStorageProvider>());
        using MemoryStream input = new([1]);

        Assert.True((await files.UploadAsync(input, "a.exe", "documents", token)).IsFailure);
        Assert.Null(backend.Key);

        FileMetadata metadata = (await files.UploadAsync(input, "a.txt", "documents", token)).Value;
        Assert.Equal("global", backend.Key!.Partition);
        Assert.Equal(metadata.Id, backend.Key.Id);
        Assert.Equal(20L, backend.MaximumBytes);
        Assert.Equal(token, backend.Token);
        Assert.Equal(metadata, (await files.GetMetadataAsync(metadata.Id, token)).Value);
        await using FileDownload download = (await files.OpenReadAsync(metadata.Id, token)).Value;
        Assert.Equal(metadata, download.Metadata);
        Assert.True((await files.DeleteAsync(metadata.Id, token)).IsSuccess);
    }

    [Fact]
    public async Task TenantProvider_ChangingScopeDisposesDownloadAndDoesNotReturnIt()
    {
        ServiceCollection services = new();
        services.AddScoped<MutableTenant>();
        services.AddScoped<ICurrentTenant<int>>(provider => provider.GetRequiredService<MutableTenant>());
        services.AddCraftTenantFiles<int, RecordingProvider>(Configure);
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        RecordingProvider backend = Assert.IsType<RecordingProvider>(scope.ServiceProvider.GetRequiredService<IFileStorageProvider>());
        MutableTenant tenant = scope.ServiceProvider.GetRequiredService<MutableTenant>();
        using MemoryStream input = new([1]);

        FileMetadata metadata = (await files.UploadAsync(input, "a.txt", "documents", TestContext.Current.CancellationToken)).Value;
        Assert.StartsWith("tenant-", backend.Key!.Partition);
        backend.ChangeScope = () => tenant.Id = 2;

        await Assert.ThrowsAsync<InvalidOperationException>(() => files.OpenReadAsync(metadata.Id, TestContext.Current.CancellationToken));
        Assert.False(backend.DownloadStream!.CanRead);
    }

    [Fact]
    public async Task DefaultKeyRegistration_ResolvesTenantService()
    {
        ServiceCollection services = new();
        services.AddScoped<ICurrentTenant<KeyType>, DefaultTenant>();
        services.AddCraftTenantFiles<RecordingProvider>(Configure);
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        using MemoryStream input = new([1]);

        IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
        Assert.True((await files.UploadAsync(input, "a.txt", "documents", TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task DefaultKeyLocalRegistration_ResolvesTenantService()
    {
        string root = Path.Combine(Path.GetTempPath(), "craft-files-default-" + Guid.NewGuid().ToString("N"));
        try
        {
            ServiceCollection services = new();
            services.AddScoped<ICurrentTenant<KeyType>, DefaultTenant>();
            services.AddCraftTenantLocalFiles(root, Configure);
            using ServiceProvider provider = services.BuildServiceProvider();
            using IServiceScope scope = provider.CreateScope();
            using MemoryStream input = new([1]);

            IFileService files = scope.ServiceProvider.GetRequiredService<IFileService>();
            Assert.True((await files.UploadAsync(input, "a.txt", "documents", TestContext.Current.CancellationToken)).IsSuccess);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static void Configure(FileUploadOptions options)
        => options.UploadTypes.Add("documents", new() { MaximumBytes = 20, AllowedExtensions = [".txt"] });

    private sealed class MutableTenant : ICurrentTenant<int>
    {
        public int Id { get; set; } = 1;
        public bool IsAvailable => true;
        public string? Identifier => null;

        public bool TryGetId(out int id)
        {
            id = Id;
            return true;
        }
    }

    private sealed class DefaultTenant : ICurrentTenant<KeyType>
    {
        private readonly KeyType _id = (KeyType)(typeof(KeyType) == typeof(Guid) ? (object)Guid.NewGuid() : 1L);
        public bool IsAvailable => true;
        public string? Identifier => null;

        public bool TryGetId([MaybeNullWhen(false)] out KeyType id)
        {
            id = _id;
            return true;
        }
    }

    private sealed class RecordingProvider : IFileStorageProvider
    {
        private FileMetadata? _metadata;
        public FileStorageKey? Key { get; private set; }
        public long MaximumBytes { get; private set; }
        public CancellationToken Token { get; private set; }
        public Action? ChangeScope { get; set; }
        public MemoryStream? DownloadStream { get; private set; }

        public Task<Result<FileMetadata>> WriteAsync(FileStorageKey key, Stream content, string fileName, string uploadType,
            long maximumBytes, CancellationToken cancellationToken = default)
        {
            Key = key;
            MaximumBytes = maximumBytes;
            Token = cancellationToken;
            _metadata = new(key.Id, fileName, uploadType, 1, new string('A', 64), DateTimeOffset.UtcNow);
            return Task.FromResult(Result<FileMetadata>.Success(_metadata));
        }

        public Task<FileMetadata?> GetMetadataAsync(FileStorageKey key, CancellationToken cancellationToken = default)
            => Task.FromResult(_metadata);

        public Task<FileDownload?> OpenReadAsync(FileStorageKey key, CancellationToken cancellationToken = default)
        {
            ChangeScope?.Invoke();
            DownloadStream = new([1]);
            return Task.FromResult<FileDownload?>(new(_metadata!, DownloadStream));
        }

        public Task<bool> DeleteAsync(FileStorageKey key, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }
}
