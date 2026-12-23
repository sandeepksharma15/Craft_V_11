namespace Craft.Emails;

public enum SmtpSecurity
{
    StartTls,
    SslOnConnect
}

public sealed class SmtpEmailOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string SenderAddress { get; set; } = string.Empty;
    public string? SenderName { get; set; }
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;
    public int TimeoutSeconds { get; set; } = 30;

    internal bool IsValid()
        => !string.IsNullOrWhiteSpace(Host) && Uri.CheckHostName(Host) != UriHostNameType.Unknown
            && Port is >= 1 and <= 65535 && MailRequestValidation.IsAddress(SenderAddress)
            && (SenderName is null || (SenderName.Length <= 200 && !SenderName.Any(char.IsControl)))
            && ((UserName is null && Password is null) || (!string.IsNullOrWhiteSpace(UserName) && !string.IsNullOrWhiteSpace(Password)))
            && Enum.IsDefined(Security) && TimeoutSeconds is >= 1 and <= 300;
}
