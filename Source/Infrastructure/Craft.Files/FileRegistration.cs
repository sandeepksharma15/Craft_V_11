using Craft.Files;

namespace Microsoft.Extensions.DependencyInjection;

public static class FileRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftLocalFiles(string storageRoot, Action<FileUploadOptions> configure)
            => services.AddCraftLocalFilesCore(storageRoot, configure).AddScoped<IFilePartition, GlobalFilePartition>();

        public IServiceCollection AddCraftTenantLocalFiles<TKey>(string storageRoot, Action<FileUploadOptions> configure)
            where TKey : notnull
        {
            TenantFilePartition<TKey>.EnsureSupported();
            return services.AddCraftLocalFilesCore(storageRoot, configure)
                .AddScoped<IFilePartition, TenantFilePartition<TKey>>();
        }

        public IServiceCollection AddCraftTenantLocalFiles(string storageRoot, Action<FileUploadOptions> configure)
            => services.AddCraftTenantLocalFiles<KeyType>(storageRoot, configure);

        public IServiceCollection AddCraftFiles<TProvider>(Action<FileUploadOptions> configure)
            where TProvider : class, IFileStorageProvider
            => Register(services, configure).AddScoped<IFileStorageProvider, TProvider>()
                .AddScoped<IFilePartition, GlobalFilePartition>();

        public IServiceCollection AddCraftTenantFiles<TKey, TProvider>(Action<FileUploadOptions> configure)
            where TKey : notnull where TProvider : class, IFileStorageProvider
        {
            TenantFilePartition<TKey>.EnsureSupported();
            return Register(services, configure).AddScoped<IFileStorageProvider, TProvider>()
                .AddScoped<IFilePartition, TenantFilePartition<TKey>>();
        }

        public IServiceCollection AddCraftTenantFiles<TProvider>(Action<FileUploadOptions> configure)
            where TProvider : class, IFileStorageProvider
            => services.AddCraftTenantFiles<KeyType, TProvider>(configure);

        private IServiceCollection AddCraftLocalFilesCore(string storageRoot, Action<FileUploadOptions> configure)
        {
            LocalFileStorageProvider provider = new(storageRoot);
            return Register(services, configure).AddSingleton<IFileStorageProvider>(provider);
        }
    }

    private static IServiceCollection Register(IServiceCollection services, Action<FileUploadOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IFileService)
            || descriptor.ServiceType == typeof(IFileStorageProvider)))
            throw new InvalidOperationException("Register exactly one Craft file service and storage provider.");

        services.AddOptions<FileUploadOptions>()
            .Configure(configure)
            .Validate(FileUploadOptions.IsValid, "Configure at least one named file upload policy with explicit extensions and a positive byte limit.")
            .ValidateOnStart();

        return services.AddScoped<IFileService, FileService>();
    }
}
