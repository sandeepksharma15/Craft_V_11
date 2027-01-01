using Craft.Data;
using Craft.Emails;
using Craft.Jobs;
using Craft.Outbox;
using Craft.Reporting.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Reporting.Tests;

public sealed class DeliveryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeliveryResolvesOnlyDueCommittedSubscriptionsAndChecksAccessAgain(bool revoked)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(token);
        var clock = new Clock();
        var recipient = new Recipient();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IReportSubscriptionSource>(recipient);
        services.AddSingleton(recipient);
        services.AddCraftDbContext<ReportsDb>(options => options.UseSqlite(connection), features => features.UseOutbox());
        services.AddCraftJobs<ReportsDb>(jobs => jobs.AddReportDelivery());
        services.AddCraftJobWorker<ReportsDb>(runHosted: false);
        services.AddCraftEmails<Capture>();
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        Guid jobId;
        await using (AsyncServiceScope scope = provider.CreateAsyncScope())
        {
            ReportsDb db = scope.ServiceProvider.GetRequiredService<ReportsDb>();
            await db.Database.EnsureCreatedAsync(token);
            IJobScheduler<ReportsDb> scheduler = scope.ServiceProvider.GetRequiredService<IJobScheduler<ReportsDb>>();
            jobId = scheduler.ScheduleReport(recipient.Id, clock.Now.AddMinutes(1));
            await db.SaveChangesAsync(token);
        }

        IJobWorker<ReportsDb> worker = provider.GetRequiredService<IJobWorker<ReportsDb>>();
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.Equal(0, recipient.Loads);
        recipient.Revoked = revoked;
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.Equal(1, recipient.Loads);
        if (revoked)
            Assert.Null(recipient.File);
        else
        {
            Assert.Equal(jobId, recipient.DeliveryId);
            Assert.Equal("report.pdf", recipient.File!.FileName);
            Assert.True(recipient.File.Content.AsSpan().StartsWith("%PDF"u8));
        }
    }

    private sealed class ReportsDb(DbContextOptions<ReportsDb> options) : CraftDbContext(options);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Recipient : IReportSubscriptionSource
    {
        public Guid Id { get; } = Guid.NewGuid();
        public bool Revoked { get; set; }
        public int Loads { get; set; }
        public Guid DeliveryId { get; set; }
        public MailAttachment? File { get; set; }

        public Task<ReportMessage?> LoadAuthorizedAsync(Guid subscriptionId, CancellationToken token)
        {
            Assert.Equal(Id, subscriptionId);
            Loads++;
            var report = new ReportDefinition<int>("Orders", [new("Id", id => id)]);
            return Task.FromResult<ReportMessage?>(Revoked ? null :
                new("reader@example.test", "Orders", "Attached", report.Run([1]), ReportFormat.Pdf));
        }
    }

    private sealed class Capture(Recipient recipient) : IEmailProvider
    {
        public Task SendAsync(MailRequest request, Guid deliveryId, CancellationToken cancellationToken = default)
        {
            recipient.File = Assert.Single(request.Attachments);
            recipient.DeliveryId = deliveryId;
            return Task.CompletedTask;
        }
    }
}
