using Craft.Core.Results;
using Craft.Emails;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Notifications.Tests;

public sealed class NotificationServiceTests
{
    private static NotificationRequest<long> Request => new(1, "order.ready", "Order", "Ready");
    private static NotificationDelivery<long> Delivery(NotificationRequest<long> request, NotificationChannel channel = NotificationChannel.InApp)
        => new(Guid.NewGuid(), Guid.NewGuid(), channel, request);

    [Theory]
    [InlineData("", "Title", "Message", NotificationChannel.InApp)]
    [InlineData("Not.Canonical", "Title", "Message", NotificationChannel.InApp)]
    [InlineData("a", "", "Message", NotificationChannel.InApp)]
    [InlineData("a", "Title\n", "Message", NotificationChannel.InApp)]
    [InlineData("a", "Title", "", NotificationChannel.InApp)]
    [InlineData("a", "Title", "Message", NotificationChannel.None)]
    [InlineData("a", "Title", "Message", (NotificationChannel)1024)]
    public void Validation_RejectsInvalidContent(string category, string title, string body, NotificationChannel channels)
        => Assert.True(NotificationValidation.Validate(new NotificationRequest<long>(1, category, title, body) { Channels = channels }).IsFailure);

    [Fact]
    public void Validation_BoundsAndTypedKeys()
    {
        Assert.True(NotificationValidation.Validate(Request with { RecipientId = 0 }).IsFailure);
        Assert.True(NotificationValidation.Validate<long>(null).IsFailure);
        Assert.True(NotificationValidation.Validate(Request with { Category = new string('a', 65) }).IsFailure);
        Assert.True(NotificationValidation.Validate(Request with { Title = new string('a', 201) }).IsFailure);
        Assert.True(NotificationValidation.Validate(Request with { Message = new string('a', 4001) }).IsFailure);
        Assert.True(NotificationValidation.Validate(Request with { Message = "\ud800" }).IsFailure);
        Assert.True(NotificationValidation.Validate(Request with { Priority = (NotificationPriority)999 }).IsFailure);
        Assert.True(NotificationValidation.Validate(Request with { Type = (NotificationType)999 }).IsFailure);
        Assert.True(NotificationValidation.Validate(Request with { Message = "line\r\nnext\tline" }).IsSuccess);
        Assert.True(NotificationValidation.IsValidKey(1));
        Assert.True(NotificationValidation.IsValidKey(Guid.NewGuid()));
        Assert.True(NotificationValidation.IsValidKey("User"));
        Assert.False(NotificationValidation.IsValidKey(Guid.Empty));
        Assert.False(NotificationValidation.IsValidKey(" "));
        Assert.False(NotificationValidation.IsValidKey(new string('a', 257)));
        Assert.False(NotificationValidation.IsValidKey(3.5));
        Assert.False(NotificationValidation.IsPreference(null));
        Assert.False(NotificationValidation.IsPreference(new((NotificationChannel)256)));
        Assert.False(NotificationValidation.IsPreference(new(MinimumPriority: (NotificationPriority)999)));
    }

    [Fact]
    public void Registration_RejectsDuplicateInvalidOrMissingChannels()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddCraftNotifications<long>(_ => { }));
        Assert.Throws<NotSupportedException>(() => new ServiceCollection().AddCraftNotifications<double>(_ => { }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ServiceCollection().AddCraftNotifications<long>(channels
            => channels.Add<CaptureChannel>(NotificationChannel.InApp | NotificationChannel.Email)));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddCraftNotifications<long>(channels
            => channels.Add<CaptureChannel>(NotificationChannel.InApp).Add<CaptureChannel>(NotificationChannel.InApp)));
        IServiceCollection services = new ServiceCollection().AddCraftNotifications<long>(channels => channels.Add<CaptureChannel>(NotificationChannel.InApp));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftNotifications<long>(channels => channels.Add<CaptureChannel>(NotificationChannel.Email)));
    }

    [Fact]
    public async Task Delivery_DefaultOptInOnlyAndValidationDoNotCallIncorrectProvider()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Capture capture = new();
        using ServiceProvider services = new ServiceCollection().AddSingleton(capture)
            .AddCraftNotifications<long>(channels => channels.Add<CaptureChannel>(NotificationChannel.InApp).Add<CaptureChannel>(NotificationChannel.Email))
            .BuildServiceProvider();
        using IServiceScope scope = services.CreateScope();
        INotificationService<long> notifications = scope.ServiceProvider.GetRequiredService<INotificationService<long>>();
        NotificationRequest<long> both = Request with { Channels = NotificationChannel.InApp | NotificationChannel.Email };
        Assert.True(notifications.Validate(both).IsSuccess);
        Assert.True(notifications.Validate(both with { Channels = NotificationChannel.Push }).IsFailure);
        Assert.Equal(NotificationDeliveryOutcome.Suppressed, (await notifications.DeliverAsync(Delivery(both, NotificationChannel.Email), token)).Value);
        Assert.Equal(NotificationDeliveryOutcome.Accepted, (await notifications.DeliverAsync(Delivery(both), token)).Value);
        Assert.True((await notifications.DeliverAsync(Delivery(both, NotificationChannel.None), token)).IsFailure);
        Assert.True((await notifications.DeliverAsync(Delivery(both, NotificationChannel.Push), token)).IsFailure);
        Assert.True((await notifications.DeliverAsync(Delivery(Request, NotificationChannel.Email), token)).IsFailure);
        Assert.True((await notifications.DeliverAsync(Delivery(both) with { DeliveryId = Guid.Empty }, token)).IsFailure);
        Assert.True((await notifications.DeliverAsync(Delivery(both) with { NotificationId = Guid.Empty }, token)).IsFailure);
        Assert.True((await notifications.DeliverAsync(Delivery(both with { Title = "" }), token)).IsFailure);
        Assert.Single(capture.Deliveries);
    }

    [Fact]
    public async Task Delivery_ConsentAndPriorityAreCheckedAtExecutionAndFailuresAreSanitized()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Capture capture = new();
        PreferenceReader preferences = new() { Preference = new(NotificationChannel.Email, NotificationPriority.High) };
        using ServiceProvider services = new ServiceCollection().AddSingleton(capture).AddSingleton<INotificationPreferenceReader<long>>(preferences)
            .AddCraftNotifications<long>(channels => channels.Add<CaptureChannel>(NotificationChannel.InApp).Add<CaptureChannel>(NotificationChannel.Email))
            .BuildServiceProvider();
        using IServiceScope scope = services.CreateScope();
        INotificationService<long> notifications = scope.ServiceProvider.GetRequiredService<INotificationService<long>>();
        NotificationRequest<long> both = Request with { Channels = NotificationChannel.All & (NotificationChannel.InApp | NotificationChannel.Email) };
        Assert.Equal(NotificationDeliveryOutcome.Suppressed, (await notifications.DeliverAsync(Delivery(both, NotificationChannel.Email), token)).Value);
        Assert.Equal(NotificationDeliveryOutcome.Suppressed, (await notifications.DeliverAsync(Delivery(both with { Priority = NotificationPriority.Urgent }), token)).Value);
        NotificationDelivery<long> email = Delivery(both with { Priority = NotificationPriority.High }, NotificationChannel.Email);
        Assert.Equal(NotificationDeliveryOutcome.Accepted, (await notifications.DeliverAsync(email, token)).Value);
        Assert.Equal(email, Assert.Single(capture.Deliveries));
        preferences.Preference = new(NotificationChannel.None);
        Assert.Equal(NotificationDeliveryOutcome.Suppressed, (await notifications.DeliverAsync(email, token)).Value);
        preferences.Preference = new((NotificationChannel)64);
        Assert.True((await notifications.DeliverAsync(email, token)).IsFailure);
        preferences.Preference = new(NotificationChannel.Email);
        capture.Fail = true;
        Result<NotificationDeliveryOutcome> failed = await notifications.DeliverAsync(email, token);
        Assert.Equal("notification.delivery_failed", Assert.Single(failed.Errors).Code);
        Assert.DoesNotContain("secret", failed.Errors[0].Message);
        preferences.Fail = true;
        Assert.True((await notifications.DeliverAsync(email, token)).IsFailure);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => notifications.DeliverAsync(email, new CancellationToken(true)));
    }

    [Fact]
    public async Task EmailAdapter_ResolvesTrustedAddressAndPreservesStableDeliveryId()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        CaptureMail mail = new();
        Recipient recipient = new();
        EmailNotificationChannel<long> channel = new(recipient, mail);
        NotificationDelivery<long> delivery = Delivery(Request with { Channels = NotificationChannel.Email }, NotificationChannel.Email);
        await channel.DeliverAsync(delivery, token);
        Assert.Equal(delivery.DeliveryId, mail.Id);
        Assert.Equal("owner@example.test", Assert.Single(mail.Request!.To));
        Assert.Equal("Ready", mail.Request.TextBody);
        Assert.Null(mail.Request.HtmlBody);
        mail.Fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => channel.DeliverAsync(delivery, token));
        recipient.Address = null;
        await Assert.ThrowsAsync<InvalidOperationException>(() => channel.DeliverAsync(delivery, token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => channel.DeliverAsync(delivery with { Channel = NotificationChannel.InApp }, token));
    }

    public sealed class Capture
    {
        public List<NotificationDelivery<long>> Deliveries { get; } = [];
        public bool Fail { get; set; }
    }

    public sealed class CaptureChannel(Capture capture) : INotificationChannel<long>
    {
        public Task DeliverAsync(NotificationDelivery<long> delivery, CancellationToken cancellationToken = default)
        {
            if (capture.Fail)
                throw new InvalidOperationException("secret");
            capture.Deliveries.Add(delivery);
            return Task.CompletedTask;
        }
    }

    private sealed class PreferenceReader : INotificationPreferenceReader<long>
    {
        public NotificationPreference? Preference { get; set; }
        public bool Fail { get; set; }
        public Task<NotificationPreference?> FindAsync(long recipientId, string category, CancellationToken cancellationToken = default)
            => Fail ? throw new InvalidOperationException("secret") : Task.FromResult(Preference);
    }

    private sealed class Recipient : INotificationEmailRecipient<long>
    {
        public string? Address { get; set; } = "owner@example.test";
        public Task<string?> FindAddressAsync(long recipientId, CancellationToken cancellationToken = default) => Task.FromResult(Address);
    }

    private sealed class CaptureMail : IMailService
    {
        public Guid? Id { get; private set; }
        public MailRequest? Request { get; private set; }
        public bool Fail { get; set; }
        public Task<Result<Guid>> SendAsync(MailRequest request, Guid? deliveryId = null, CancellationToken cancellationToken = default)
        {
            Request = request;
            Id = deliveryId;
            return Task.FromResult(Fail ? Result<Guid>.Failure(new Error("failed", "Failed")) : Result<Guid>.Success(deliveryId!.Value));
        }
    }
}
