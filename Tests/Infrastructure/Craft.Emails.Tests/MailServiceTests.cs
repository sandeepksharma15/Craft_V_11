using System.Net;
using Craft.Core.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Craft.Emails.Tests;

public sealed class MailServiceTests
{
    private static MailRequest Valid() => new(["recipient@example.test"], "Receipt") { TextBody = "Your order is ready." };

    [Fact]
    public async Task Send_SnapshotsMessageAndRetainsSuppliedId()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ProbeProvider provider = new();
        IMailService service = new MailService(provider, NullLogger<MailService>.Instance);
        string[] recipients = ["recipient@example.test"];
        byte[] bytes = [1, 2, 3];
        MailRequest message = new(recipients, "Receipt") { TextBody = "Ready", Attachments = [new("order.txt", bytes)] };
        Guid id = Guid.NewGuid();

        Result<Guid> result = await service.SendAsync(message, id, token);
        recipients[0] = "changed@example.test";
        bytes[0] = 99;

        Assert.Equal(id, result.Value);
        Assert.Equal(id, provider.Id);
        Assert.Equal("recipient@example.test", Assert.Single(provider.Message!.To));
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(provider.Message.Attachments).Content);
        Assert.Equal(token, provider.Token);
        Assert.NotEqual(Guid.Empty, (await service.SendAsync(Valid(), cancellationToken: token)).Value);
    }

    [Fact]
    public async Task Send_ProviderFailureIsSanitizedAndCancellationPropagates()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ProbeProvider provider = new() { Failure = new InvalidOperationException("private recipient or SMTP response") };
        RecordingLogger logger = new();
        IMailService service = new MailService(provider, logger);

        Result<Guid> failed = await service.SendAsync(Valid(), cancellationToken: token);

        Error error = Assert.Single(failed.Errors);
        Assert.Equal("email.delivery_failed", error.Code);
        Assert.Equal(ErrorKind.Unavailable, error.Kind);
        Assert.DoesNotContain("private", error.Message);
        Assert.DoesNotContain("private", Assert.Single(logger.Messages));
        Assert.Contains(nameof(InvalidOperationException), Assert.Single(logger.Messages));

        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SendAsync(Valid(), cancellationToken: cancelled.Token));

        provider.Failure = new OperationCanceledException();
        Assert.True((await service.SendAsync(Valid(), cancellationToken: token)).IsFailure);
    }

    public static TheoryData<MailRequest, string> InvalidMessages()
    {
        MailRequest request = Valid();
        return new()
        {
            { request with { To = [] }, "recipients" },
            { request with { To = null! }, "recipients" },
            { request with { Cc = null! }, "recipients" },
            { request with { Bcc = null! }, "recipients" },
            { request with { To = Enumerable.Repeat("a@example.test", 51).ToArray() }, "recipients" },
            { request with { Cc = Enumerable.Repeat("a@example.test", 50).ToArray() }, "recipients" },
            { request with { Bcc = Enumerable.Repeat("a@example.test", 51).ToArray() }, "recipients" },
            { request with { To = ["Bob <bob@example.test>"] }, "recipients" },
            { request with { To = ["a@example.test,b@example.test"] }, "recipients" },
            { request with { To = ["a@example.test\r\nBcc: x@example.test"] }, "recipients" },
            { request with { To = ["invalid"] }, "recipients" },
            { request with { To = ["@"] }, "recipients" },
            { request with { To = ["x@" + new string('y', 300)] }, "recipients" },
            { request with { To = [null!] }, "recipients" },
            { request with { ReplyTo = " x@example.test" }, "replyTo" },
            { request with { Subject = "Hello\r\nX: y" }, "subject" },
            { request with { Subject = "" }, "subject" },
            { request with { Subject = new string('a', 201) }, "subject" },
            { request with { TextBody = " ", HtmlBody = null }, "body" },
            { request with { HtmlBody = new string('ह', 100_000) }, "body" },
            { request with { Attachments = null! }, "attachments" },
            { request with { Attachments = Enumerable.Repeat(new MailAttachment("a.txt", [1]), 6).ToArray() }, "attachments" },
            { request with { Attachments = [null!] }, "attachments" },
            { request with { Attachments = [new("", [1])] }, "attachments" },
            { request with { Attachments = [new(new string('a', 129), [1])] }, "attachments" },
            { request with { Attachments = [new("..", [1])] }, "attachments" },
            { request with { Attachments = [new("../a.txt", [1])] }, "attachments" },
            { request with { Attachments = [new("a\\b", [1])] }, "attachments" },
            { request with { Attachments = [new("a\r\nb", [1])] }, "attachments" },
            { request with { Attachments = [new("empty.txt", [])] }, "attachments" },
            { request with { Attachments = [new("null.txt", null!)] }, "attachments" },
            { request with { To = ["invalid@"] }, "recipients" },
            { request with { Cc = Enumerable.Repeat("a@example.test", 51).ToArray() }, "recipients" },
            { request with { To = [""] }, "recipients" }
        };
    }

    [Theory]
    [MemberData(nameof(InvalidMessages), DisableDiscoveryEnumeration = true)]
    public async Task Send_InvalidInputNeverReachesProvider(MailRequest request, string field)
    {
        ProbeProvider provider = new();
        IMailService service = new MailService(provider, NullLogger<MailService>.Instance);

        Result<Guid> result = await service.SendAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(field, Assert.Single(result.Errors).Target);
        Assert.Null(provider.Message);
    }

    [Fact]
    public async Task Send_RejectsOverSizeAndEmptyId()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ProbeProvider provider = new();
        IMailService service = new MailService(provider, NullLogger<MailService>.Instance);
        MailRequest request = Valid() with { Attachments = [new("huge.bin", new byte[10 * 1024 * 1024 + 1])] };

        Assert.Equal("attachments", Assert.Single((await service.SendAsync(request, cancellationToken: token)).Errors).Target);
        Assert.Equal("deliveryId", Assert.Single((await service.SendAsync(Valid(), Guid.Empty, token)).Errors).Target);
        Assert.Null(provider.Message);
    }

    [Fact]
    public void Template_RendersPreviewAndMessageUsingApplicationEncoding()
    {
        IEmailTemplate<string> template = new WelcomeTemplate();
        EmailContent preview = template.Render("<Sandeep>");
        MailRequest request = template.CreateMessage(["recipient@example.test"], "<Sandeep>");

        Assert.Equal(preview.Subject, request.Subject);
        Assert.Equal(preview.HtmlBody, request.HtmlBody);
        Assert.Contains("&lt;Sandeep&gt;", request.HtmlBody);
        Assert.True(MailRequestValidation.Validate(request).IsSuccess);
    }

    [Fact]
    public async Task Registration_IsExplicitScopedAndRejectsDuplicates()
    {
        ServiceCollection services = new();
        services.AddSingleton<ILogger<MailService>>(NullLogger<MailService>.Instance);
        services.AddCraftEmails<ProbeProvider>();
        Assert.Throws<InvalidOperationException>(() => services.AddCraftEmails<ProbeProvider>());
        Assert.Throws<InvalidOperationException>(() => services.AddCraftSmtpEmails());

        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using AsyncServiceScope first = provider.CreateAsyncScope();
        await using AsyncServiceScope second = provider.CreateAsyncScope();
        Assert.Same(first.ServiceProvider.GetRequiredService<IMailService>(), first.ServiceProvider.GetRequiredService<IMailService>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IMailService>(), second.ServiceProvider.GetRequiredService<IMailService>());
        Assert.IsType<ProbeProvider>(first.ServiceProvider.GetRequiredService<IEmailProvider>());
    }

    [Theory]
    [InlineData("host")]
    [InlineData("port")]
    [InlineData("sender")]
    [InlineData("sender-name")]
    [InlineData("username")]
    [InlineData("password")]
    [InlineData("security")]
    [InlineData("timeout")]
    [InlineData("missing-host")]
    [InlineData("high-port")]
    [InlineData("long-sender-name")]
    [InlineData("blank-account")]
    [InlineData("high-timeout")]
    public async Task SmtpRegistration_RejectsInvalidSettings(string field)
    {
        ServiceCollection services = new();
        services.AddCraftSmtpEmails(options =>
        {
            SetValidOptions(options);
            switch (field)
            {
                case "host": options.Host = "https://example.test"; break;
                case "port": options.Port = 0; break;
                case "sender": options.SenderAddress = "invalid"; break;
                case "sender-name": options.SenderName = "Bad\r\nHeader"; break;
                case "username": options.UserName = "account"; break;
                case "password": options.Password = "private-password"; break;
                case "security": options.Security = (SmtpSecurity)42; break;
                case "timeout": options.TimeoutSeconds = 0; break;
                case "missing-host": options.Host = " "; break;
                case "high-port": options.Port = 65536; break;
                case "long-sender-name": options.SenderName = new string('x', 201); break;
                case "blank-account": options.UserName = " "; options.Password = "private-password"; break;
                case "high-timeout": options.TimeoutSeconds = 301; break;
            }
        });

        await using ServiceProvider provider = services.BuildServiceProvider();
        OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<SmtpEmailOptions>>().Value);
        Assert.DoesNotContain("private-password", failure.Message);
    }

    [Fact]
    public async Task SmtpRegistration_UsesNativeOptionsAndRegisteredProvider()
    {
        ServiceCollection services = new();
        services.AddSingleton<ILogger<MailService>>(NullLogger<MailService>.Instance);
        services.AddSingleton<ILogger<SmtpEmailProvider>>(NullLogger<SmtpEmailProvider>.Instance);
        services.AddCraftSmtpEmails();
        services.Configure<SmtpEmailOptions>(SetValidOptions);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        SmtpEmailOptions options = scope.ServiceProvider.GetRequiredService<IOptions<SmtpEmailOptions>>().Value;
        Assert.Equal(SmtpSecurity.StartTls, options.Security);
        Assert.IsType<SmtpEmailProvider>(scope.ServiceProvider.GetRequiredService<IEmailProvider>());
    }

    [Fact]
    public void SmtpMessage_PreservesMultipartContentAndUsesStableMessageId()
    {
        SmtpEmailOptions settings = new();
        SetValidOptions(settings);
        MailRequest request = Valid() with
        {
            HtmlBody = "<p>Ready</p>", Cc = ["cc@example.test"], Bcc = ["bcc@example.test"],
            ReplyTo = "reply@example.test", Attachments = [new("order.txt", [1, 2, 3])]
        };
        Guid id = Guid.NewGuid();

        using MimeMessage message = SmtpEmailProvider.BuildMessage(request, id, settings);
        using MimeMessage retry = SmtpEmailProvider.BuildMessage(request, id, settings);

        Assert.Equal($"{id:N}@example.test", message.MessageId);
        Assert.Equal(message.MessageId, retry.MessageId);
        Assert.Equal("sender@example.test", message.From.Mailboxes.Single().Address);
        Assert.Equal("Catalog", message.From.Mailboxes.Single().Name);
        Assert.Equal(request.TextBody, message.TextBody);
        Assert.Equal(request.HtmlBody, message.HtmlBody);
        Assert.Single(message.Cc);
        Assert.Single(message.Bcc);
        Assert.Single(message.ReplyTo);
        MimePart attachment = Assert.IsAssignableFrom<MimePart>(Assert.Single(message.Attachments));
        Assert.Equal("order.txt", attachment.FileName);
        using MemoryStream bytes = new();
        Assert.NotNull(attachment.Content);
        attachment.Content.DecodeTo(bytes, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 1, 2, 3 }, bytes.ToArray());
    }

    internal static void SetValidOptions(SmtpEmailOptions options)
    {
        options.Host = "smtp.example.test";
        options.SenderAddress = "sender@example.test";
        options.SenderName = "Catalog";
    }

    public sealed class ProbeProvider : IEmailProvider
    {
        public MailRequest? Message { get; private set; }
        public Guid Id { get; private set; }
        public CancellationToken Token { get; private set; }
        public Exception? Failure { get; set; }

        public Task SendAsync(MailRequest request, Guid deliveryId, CancellationToken cancellationToken = default)
        {
            Message = request;
            Id = deliveryId;
            Token = cancellationToken;

            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }

    private sealed class WelcomeTemplate : IEmailTemplate<string>
    {
        public EmailContent Render(string model) => new("Welcome", HtmlBody: $"<p>Hello {WebUtility.HtmlEncode(model)}</p>");
    }

    private sealed class RecordingLogger : ILogger<MailService>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }
}
