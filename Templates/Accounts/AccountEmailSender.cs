using System.Text.Encodings.Web;
using Craft.Emails;
using CraftDesk.Data;
using Microsoft.AspNetCore.Identity;

namespace CraftDesk;

// Identity pages HTML-encode the callback URLs before calling the sender.
internal abstract class AccountEmailSender : IEmailSender<ApplicationUser>
{
    public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink)
        => SendAsync(email, "Confirm your email", $"<a href=\"{confirmationLink}\">Confirm your email</a>");

    public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink)
        => SendAsync(email, "Reset your password", $"<a href=\"{resetLink}\">Reset your password</a>");

    public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode)
        => SendAsync(email, "Reset your password", HtmlEncoder.Default.Encode(resetCode));

    protected abstract Task SendAsync(string email, string subject, string html);
}

internal sealed class PickupEmailSender(IHostEnvironment environment) : AccountEmailSender
{
    protected override Task SendAsync(string email, string subject, string html)
    {
        string folder = Path.Combine(environment.ContentRootPath, "App_Data", "mail");
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(folder);
        else
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return File.WriteAllTextAsync(Path.Combine(folder, $"{Guid.NewGuid():N}.html"),
            $"<p>To {HtmlEncoder.Default.Encode(email)}</p>{html}");
    }
}

internal sealed class SmtpAccountSender(IMailService mail) : AccountEmailSender
{
    protected override async Task SendAsync(string email, string subject, string html)
    {
        var result = await mail.SendAsync(new MailRequest([email], subject) { HtmlBody = html });
        if (result.IsFailure)
            throw new InvalidOperationException("Account email delivery failed.");
    }
}
