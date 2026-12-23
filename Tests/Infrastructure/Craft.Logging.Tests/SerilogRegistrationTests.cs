using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Craft.Logging.Tests;

public sealed class SerilogRegistrationTests
{
    [Fact]
    public void AddCraftSerilog_UsesNativeConfigurationStructuredScopesAndHostDisposal()
    {
        CapturingSink sink = new();
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Serilog:MinimumLevel:Default"] = "Warning" }).Build();
        Serilog.ILogger original = Log.Logger;

        using (IHost host = new HostBuilder()
            .ConfigureServices(services => services.AddCraftSerilog(configuration, logger => logger.WriteTo.Sink(sink)))
            .Build())
        {
            ILogger<SerilogRegistrationTests> logger = host.Services.GetRequiredService<ILogger<SerilogRegistrationTests>>();
            using (logger.BeginScope(new Dictionary<string, object?> { ["CorrelationId"] = "request-1" }))
            {
                logger.LogInformation("Filtered {Value}", 1);
                logger.LogWarning("Order {OrderId} reached", 42);
            }

            logger.LogWarning("Outside scope");
            LogEvent[] events = sink.Events.ToArray();

            Assert.Equal(2, events.Length);
            Assert.Equal(LogEventLevel.Warning, events[0].Level);
            Assert.Equal(42, Assert.IsType<ScalarValue>(events[0].Properties["OrderId"]).Value);
            Assert.Equal("request-1", Assert.IsType<ScalarValue>(events[0].Properties["CorrelationId"]).Value);
            Assert.False(events[1].Properties.ContainsKey("CorrelationId"));
            Assert.Same(original, Log.Logger);
        }

        Assert.True(sink.Disposed);
        Assert.Same(original, Log.Logger);
    }

    [Fact]
    public void AddCraftSerilog_SeparateHostsDoNotShareSinksOrGlobalLogger()
    {
        CapturingSink first = new();
        CapturingSink second = new();
        IConfiguration configuration = new ConfigurationBuilder().Build();
        Serilog.ILogger original = Log.Logger;

        using IHost host1 = new HostBuilder()
            .ConfigureServices(services => services.AddCraftSerilog(configuration, logger => logger.WriteTo.Sink(first)))
            .Build();
        using IHost host2 = new HostBuilder()
            .ConfigureServices(services => services.AddCraftSerilog(configuration, logger => logger.WriteTo.Sink(second)))
            .Build();

        host1.Services.GetRequiredService<ILoggerFactory>().CreateLogger("App").LogInformation("Host one");
        host2.Services.GetRequiredService<ILoggerFactory>().CreateLogger("App").LogInformation("Host two");
        host1.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.Test").LogInformation("Filtered");
        host2.Services.GetRequiredService<ILoggerFactory>().CreateLogger("System.Test").LogInformation("Filtered");

        Assert.Equal("Host one", Assert.Single(first.Events).RenderMessage());
        Assert.Equal("Host two", Assert.Single(second.Events).RenderMessage());
        Assert.Same(original, Log.Logger);
    }

    [Fact]
    public void AddCraftSerilog_UsesConfigurationWithoutCodeCallback()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Serilog:MinimumLevel:Default"] = "Error" }).Build();
        using IHost host = new HostBuilder()
            .ConfigureServices(services => services.AddCraftSerilog(configuration))
            .Build();

        Microsoft.Extensions.Logging.ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("App");
        Assert.False(logger.IsEnabled(LogLevel.Warning));
        Assert.True(logger.IsEnabled(LogLevel.Error));
    }

    [Fact]
    public void AddCraftSerilog_RejectsMissingConfigurationAndDuplicateProvider()
    {
        ServiceCollection services = new();
        IConfiguration configuration = new ConfigurationBuilder().Build();
        Assert.Throws<ArgumentNullException>(() => LoggingRegistration.AddCraftSerilog(null!, configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddCraftSerilog(null!));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftSerilog(configuration));

        services.AddCraftSerilog(configuration, logger => logger.WriteTo.Sink(new CapturingSink()));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftSerilog(configuration, _ => { }));

        ServiceCollection native = new();
        native.AddSerilog((_, logger) => logger.WriteTo.Sink(new CapturingSink()), preserveStaticLogger: true);
        Assert.Throws<InvalidOperationException>(() => native.AddCraftSerilog(configuration, _ => { }));
    }

    private sealed class CapturingSink : ILogEventSink, IDisposable
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public bool Disposed { get; private set; }

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);

        public void Dispose() => Disposed = true;
    }
}
