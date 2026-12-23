using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Craft.Emails;

internal sealed class SmtpEmailProvider(IOptions<SmtpEmailOptions> options, ILogger<SmtpEmailProvider> logger) : IEmailProvider
{
    public async Task SendAsync(MailRequest request, Guid deliveryId, CancellationToken cancellationToken = default)
    {
        using SmtpClient client = new();
        await SendAsync(request, deliveryId, client, cancellationToken);
    }

    internal async Task SendAsync(MailRequest request, Guid deliveryId, SmtpClient client, CancellationToken cancellationToken)
    {
        SmtpEmailOptions settings = options.Value;
        using MimeMessage message = BuildMessage(request, deliveryId, settings);
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));

        client.Timeout = settings.TimeoutSeconds * 1000;
        SecureSocketOptions security = settings.Security == SmtpSecurity.StartTls
            ? SecureSocketOptions.StartTls : SecureSocketOptions.SslOnConnect;

        await client.ConnectAsync(settings.Host, settings.Port, security, deadline.Token);
        if (settings.UserName is not null)
            await client.AuthenticateAsync(settings.UserName, settings.Password!, deadline.Token);

        await client.SendAsync(message, deadline.Token);

        // Acceptance has already occurred; a failed QUIT must not cause a duplicate delivery.
        try
        {
            await client.DisconnectAsync(true, deadline.Token);
        }
        catch (Exception exception)
        {
            logger.LogWarning("SMTP cleanup after email acceptance {DeliveryId} failed ({ExceptionType}).",
                deliveryId, exception.GetType().Name);
        }
    }

    internal static MimeMessage BuildMessage(MailRequest request, Guid deliveryId, SmtpEmailOptions settings)
    {
        MimeMessage message = new();
        message.From.Add(new MailboxAddress(settings.SenderName ?? string.Empty, settings.SenderAddress));
        message.MessageId = $"{deliveryId:N}@{settings.SenderAddress[(settings.SenderAddress.LastIndexOf('@') + 1)..]}";
        message.Subject = request.Subject;
        message.To.AddRange(request.To.Select(MailboxAddress.Parse));
        message.Cc.AddRange(request.Cc.Select(MailboxAddress.Parse));
        message.Bcc.AddRange(request.Bcc.Select(MailboxAddress.Parse));

        if (request.ReplyTo is not null)
            message.ReplyTo.Add(MailboxAddress.Parse(request.ReplyTo));

        BodyBuilder body = new() { TextBody = request.TextBody, HtmlBody = request.HtmlBody };
        foreach (MailAttachment attachment in request.Attachments)
            body.Attachments.Add(attachment.FileName, attachment.Content);

        message.Body = body.ToMessageBody();
        return message;
    }
}
