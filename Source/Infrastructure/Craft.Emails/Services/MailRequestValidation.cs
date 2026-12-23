using System.Text;
using Craft.Core.Results;
using MimeKit;

namespace Craft.Emails;

public static class MailRequestValidation
{
    public static Result Validate(MailRequest request, Guid? deliveryId = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (deliveryId == Guid.Empty)
            return Invalid("deliveryId", "A supplied delivery ID must not be empty.");

        if (request.To is not { Count: > 0 and <= 50 } || request.Cc is not { Count: <= 50 }
            || request.Bcc is not { Count: <= 50 } || request.To.Count + request.Cc.Count + request.Bcc.Count > 50)
            return Invalid("recipients", "Supply between one and 50 recipients, including at least one To address.");

        if (request.To.Concat(request.Cc).Concat(request.Bcc).Any(address => !IsAddress(address)))
            return Invalid("recipients", "Recipient addresses must be individual bare email addresses.");

        if (request.ReplyTo is not null && !IsAddress(request.ReplyTo))
            return Invalid("replyTo", "Reply-To must be an individual bare email address.");

        if (string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Length > 200 || request.Subject.Any(char.IsControl))
            return Invalid("subject", "Subject must contain between one and 200 characters without controls.");

        if (string.IsNullOrWhiteSpace(request.TextBody) && string.IsNullOrWhiteSpace(request.HtmlBody))
            return Invalid("body", "Supply a plain text or HTML body.");

        if ((long)Encoding.UTF8.GetByteCount(request.TextBody ?? string.Empty)
            + Encoding.UTF8.GetByteCount(request.HtmlBody ?? string.Empty) > 256 * 1024)
            return Invalid("body", "Combined message bodies must not exceed 256 KiB in UTF-8.");

        if (request.Attachments is not { Count: <= 5 })
            return Invalid("attachments", "Supply at most five attachments.");

        long bytes = 0;
        foreach (MailAttachment attachment in request.Attachments)
        {
            if (attachment is null || string.IsNullOrWhiteSpace(attachment.FileName) || attachment.FileName.Length > 128
                || attachment.FileName is "." or ".." || attachment.FileName.Any(character =>
                    char.IsControl(character) || character is '/' or '\\' or ':' or '<' or '>' or '"' or '|' or '?' or '*')
                || attachment.Content is not { Length: > 0 })
                return Invalid("attachments", "Attachments require a safe file name and non-empty content.");

            bytes += attachment.Content.Length;
            if (bytes > 10 * 1024 * 1024)
                return Invalid("attachments", "Combined attachments must not exceed 10 MiB.");
        }

        return Result.Success();
    }

    internal static bool IsAddress(string? address)
        => address is { Length: > 0 and <= 254 } && !address.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            && address.Contains('@') && MailboxAddress.TryParse(address, out MailboxAddress? mailbox)
            && mailbox.Address == address && string.IsNullOrEmpty(mailbox.Name);

    private static Result Invalid(string field, string message)
        => Result.Failure(new Error("email.invalid", message, ErrorKind.Validation, field));
}
