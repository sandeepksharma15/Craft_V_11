namespace Craft.Emails;

public sealed record EmailContent(string Subject, string? TextBody = null, string? HtmlBody = null);

/// <summary>Application-owned, strongly typed rendering. Encode untrusted values for the output format.</summary>
public interface IEmailTemplate<in TModel>
{
    EmailContent Render(TModel model);
}

public static class EmailTemplateExtensions
{
    extension<TModel>(IEmailTemplate<TModel> template)
    {
        public MailRequest CreateMessage(IReadOnlyList<string> to, TModel model)
        {
            ArgumentNullException.ThrowIfNull(template);
            EmailContent content = template.Render(model);
            return new MailRequest(to, content.Subject) { TextBody = content.TextBody, HtmlBody = content.HtmlBody };
        }
    }
}
