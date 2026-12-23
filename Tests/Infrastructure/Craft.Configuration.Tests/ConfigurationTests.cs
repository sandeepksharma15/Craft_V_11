using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Craft.Configuration.Tests;

public sealed class ConfigurationTests
{
    [Fact]
    public async Task NativeProvidersAndNamedOptions_RespectPrecedence()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string prefix = $"CRAFT_TEST_{Guid.NewGuid():N}_";
        string key = prefix + "Mail__Port";
        Environment.SetEnvironmentVariable(key, "465");
        try
        {
            using MemoryStream json = new(Encoding.UTF8.GetBytes("""
                {"Mail":{"Host":"json.host","Port":587},"Secondary":{"Host":"other.host","Port":25}}
                """));
            IConfigurationRoot configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Mail:Host"] = "default.host" })
                .AddJsonStream(json).AddEnvironmentVariables(prefix).Build();

            using IHost host = new HostBuilder().ConfigureServices(services =>
            {
                services.AddCraftOptions<MailOptions>(configuration, "Mail");
                services.AddCraftOptions<MailOptions>(configuration, "Secondary", "secondary");
            }).Build();
            await host.StartAsync(token);
            IOptions<MailOptions> defaults = host.Services.GetRequiredService<IOptions<MailOptions>>();
            IOptionsMonitor<MailOptions> monitor = host.Services.GetRequiredService<IOptionsMonitor<MailOptions>>();
            Assert.Equal("json.host", defaults.Value.Host);
            Assert.Equal(465, defaults.Value.Port);
            Assert.Equal("other.host", monitor.Get("secondary").Host);
            Assert.Equal(25, monitor.Get("secondary").Port);
            await host.StopAsync(token);
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
        }
    }

    [Fact]
    public async Task Validation_FailsAtStartupForAnnotationsAndCustomRules()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        IConfigurationRoot invalid = Config(("Mail:Port", "0"));
        using IHost host = new HostBuilder().ConfigureServices(services =>
            services.AddCraftOptions<MailOptions>(invalid, "Mail")).Build();
        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(token));
        Assert.Contains(error.Failures, failure => failure.Contains(nameof(MailOptions.Host), StringComparison.Ordinal));
        Assert.Contains(error.Failures, failure => failure.Contains(nameof(MailOptions.Port), StringComparison.Ordinal));

        IConfigurationRoot valid = Config(("Mail:Host", "mail.local"), ("Mail:Port", "25"));
        using IHost named = new HostBuilder().ConfigureServices(services =>
            services.AddCraftOptions<MailOptions>(valid, "Mail", "secondary")
                .Validate(options => options.Port != 25, "Insecure mail port is not allowed.")).Build();
        OptionsValidationException namedError = await Assert.ThrowsAsync<OptionsValidationException>(() => named.StartAsync(token));
        Assert.Equal("secondary", namedError.OptionsName);
        Assert.Contains("Insecure mail port is not allowed.", namedError.Failures);
    }

    [Fact]
    public async Task StrictBinding_RejectsUnknownKeysAndConversionErrors()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        IConfigurationRoot unknown = Config(("Mail:Host", "mail.local"), ("Mail:Port", "587"), ("Mail:Typo", "123"));
        using IHost strict = new HostBuilder().ConfigureServices(services =>
            services.AddCraftOptions<MailOptions>(unknown, "Mail")).Build();
        await Assert.ThrowsAsync<InvalidOperationException>(() => strict.StartAsync(token));

        using IHost relaxed = new HostBuilder().ConfigureServices(services =>
            services.AddCraftOptions<MailOptions>(unknown, "Mail", configureBinder: binder => binder.ErrorOnUnknownConfiguration = false)).Build();
        await relaxed.StartAsync(token);
        Assert.Equal(587, relaxed.Services.GetRequiredService<IOptions<MailOptions>>().Value.Port);
        await relaxed.StopAsync(token);

        IConfigurationRoot conversion = Config(("Mail:Host", "mail.local"), ("Mail:Port", "not-a-number"));
        using IHost malformed = new HostBuilder().ConfigureServices(services =>
            services.AddCraftOptions<MailOptions>(conversion, "Mail")).Build();
        await Assert.ThrowsAsync<InvalidOperationException>(() => malformed.StartAsync(token));
    }

    [Fact]
    public async Task Monitor_ValidatesReloadAndKeepsNativeSnapshotSemantics()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        IConfigurationRoot config = Config(("Mail:Host", "mail.local"), ("Mail:Port", "587"));
        using IHost host = new HostBuilder().ConfigureServices(services =>
            services.AddCraftOptions<MailOptions>(config, "Mail")).Build();
        await host.StartAsync(token);
        IOptionsMonitor<MailOptions> monitor = host.Services.GetRequiredService<IOptionsMonitor<MailOptions>>();
        IOptions<MailOptions> defaults = host.Services.GetRequiredService<IOptions<MailOptions>>();
        Assert.Equal(587, defaults.Value.Port);
        using IServiceScope scope = host.Services.CreateScope();
        IOptionsSnapshot<MailOptions> snapshot = scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<MailOptions>>();
        Assert.Equal(587, snapshot.Value.Port);

        config["Mail:Port"] = "465";
        config.Reload();
        Assert.Equal(465, monitor.CurrentValue.Port);
        Assert.Equal(587, defaults.Value.Port);
        Assert.Equal(587, snapshot.Value.Port);
        using IServiceScope nextScope = host.Services.CreateScope();
        Assert.Equal(465, nextScope.ServiceProvider.GetRequiredService<IOptionsSnapshot<MailOptions>>().Value.Port);

        config["Mail:Port"] = "0";
        AggregateException reloadError = Assert.Throws<AggregateException>(config.Reload);
        Assert.Contains(reloadError.Flatten().InnerExceptions, error => error is OptionsValidationException);
        Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);
        config["Mail:Port"] = "587";
        config.Reload();
        Assert.Equal(587, monitor.CurrentValue.Port);
        await host.StopAsync(token);
    }

    [Fact]
    public async Task RequiredSectionRemoval_InvalidatesMonitorEvenWithValidDefaults()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string directory = Path.Combine(Path.GetTempPath(), $"craft-configuration-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            await File.WriteAllTextAsync(path, """{"Feature":{"Enabled":true}}""", token);
            using ConfigurationRoot config = (ConfigurationRoot)new ConfigurationBuilder()
                .SetBasePath(directory).AddJsonFile("settings.json").Build();
            using IHost host = new HostBuilder().ConfigureServices(services =>
                services.AddCraftOptions<FeatureOptions>(config, "Feature")).Build();
            await host.StartAsync(token);
            IOptionsMonitor<FeatureOptions> monitor = host.Services.GetRequiredService<IOptionsMonitor<FeatureOptions>>();
            Assert.True(monitor.CurrentValue.Enabled);

            await File.WriteAllTextAsync(path, "{}", token);
            Assert.Throws<AggregateException>(config.Reload);
            OptionsValidationException error = Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);
            Assert.Contains("Required configuration section 'Feature' is missing.", error.Failures);
            await host.StopAsync(token);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task NestedValidation_DoesNotEchoSecretValues()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string marker = "test-secret";
        IConfigurationRoot config = Config(("Service:Credentials:Key", marker));
        using IHost host = new HostBuilder().ConfigureServices(services =>
            services.AddCraftOptions<ServiceOptions>(config, "Service")).Build();
        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(token));
        Assert.Contains(error.Failures, failure => failure.Contains(nameof(CredentialOptions.Key), StringComparison.Ordinal));
        Assert.DoesNotContain(marker, error.Message);
    }

    [Fact]
    public void RequiredSectionAndArguments_AreGuarded()
    {
        ServiceCollection services = new();
        IConfigurationRoot config = Config(("Mail:Host", "mail.local"), ("Mail:Port", "587"));
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddCraftOptions<MailOptions>(config, "Mail"));
        Assert.Throws<ArgumentNullException>(() => services.AddCraftOptions<MailOptions>(null!, "Mail"));
        Assert.Throws<ArgumentException>(() => services.AddCraftOptions<MailOptions>(config, " "));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftOptions<MailOptions>(config, "Missing"));
    }

    private static IConfigurationRoot Config(params (string Key, string Value)[] values)
        => new ConfigurationBuilder().AddInMemoryCollection(values.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();

    public sealed class FeatureOptions
    {
        public bool Enabled { get; set; } = true;
    }

    public sealed class ServiceOptions
    {
        [ValidateObjectMembers]
        public CredentialOptions Credentials { get; set; } = new();
    }

    public sealed class CredentialOptions
    {
        [MinLength(30)]
        public string Key { get; set; } = string.Empty;
    }

    public sealed class MailOptions
    {
        [Required]
        public string Host { get; set; } = string.Empty;

        [Range(1, 65535)]
        public int Port { get; set; }
    }
}
