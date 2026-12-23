# Craft.Emails (P2.7)

Optional immediate email delivery with a scoped service, provider contract and typed templates.
No EF Core, Jobs, ASP.NET Core, queue or external service is required for immediate usage.
MailKit supplies the real SMTP/MIME implementation; the host owns configuration and credentials.

## Consumer setup

Reference Craft.Emails and use the normal .NET host logging and options services.

```csharp
using Craft.Emails;

services.AddCraftSmtpEmails(options =>
{
    options.Host = "smtp.example.com";
    options.Port = 587;
    options.SenderAddress = "catalog@example.com";
    options.SenderName = "Catalog";
});
```

For configuration binding, use native options or the optional Craft.Configuration integration:

```csharp
services.AddCraftSmtpEmails();
services.AddCraftOptions<SmtpEmailOptions>(configuration, "Email");
```

Native validation runs on host startup and requires a valid host, port, sender,
paired optional username/password, supported TLS mode and 1–300 second timeout.
STARTTLS (required, port 587 by default) and implicit TLS (typically port 465) are supported.
Certificate validation remains enabled; there is no plaintext fallback or certificate bypass.
Provide credentials through trusted configuration/secret providers, never source control or
message arguments. Use an application-owned restart/rotation policy for the default options.

Inject `IMailService`:

```csharp
MailRequest message = new(["recipient@example.com"], "Order ready")
{
    TextBody = "Your order is ready.",
    HtmlBody = "<p>Your order is ready.</p>"
};
Result<Guid> result = await mail.SendAsync(message, cancellationToken: cancellationToken);
```

To/Cc/Bcc, ReplyTo, plain text, HTML or multipart alternative, and in-memory attachments
are supported. The host-configured SMTP sender is not overridable by the message.
Arbitrary MIME headers, external file paths and runtime template compilation are not supported.
The service requires a bare individual address per recipient, at least one To, up to 50
total recipients, a non-empty control-free subject of at most 200 characters, non-empty
text or HTML content up to 256 KiB combined UTF-8, and up to five named non-empty attachments
with a combined 10 MiB limit. Validation failures return Core Result errors; caller cancellation
propagates. Copying recipient and attachment data before calling the provider prevents a
later caller mutation from changing the message. The host must not mutate input concurrently.

The result's GUID is generated or explicitly supplied by the caller. SMTP uses it in a
stable Message-ID (with the configured sender domain); successful return means the server
accepted the SMTP transaction, not that a recipient received/read the email. SMTP cannot
promise exactly-once acceptance, and a connection failure after acceptance can be ambiguous.
No implicit retry on immediate send. Errors and logs omit addresses, subject, content,
credentials and raw server responses. The host owns other logging sources, authorization,
spam/abuse controls, verification, quotas, data protection and deliverability.

For another provider, use `services.AddCraftEmails<ApplicationProvider>()` with a scoped
`IEmailProvider` implementation. Return successfully only after real provider acceptance;
throw on failure, honor cancellation, and use the delivery ID for any supported destination
idempotency. Register one provider per host; tenant-dependent routing can be implemented by
that provider using trusted scoped tenant state, not user message arguments.

## Typed templates

Implement `IEmailTemplate<TModel>` and return an `EmailContent` value from its `Render`
method. Application-owned code controls localization, formatting and the trusted HTML
template. Explicitly HTML-encode dynamic values, e.g. `WebUtility.HtmlEncode(name)`.

```csharp
public sealed class WelcomeTemplate : IEmailTemplate<string>
{
    public EmailContent Render(string name)
        => new("Welcome", $"Hello {name}", $"<p>Hello {WebUtility.HtmlEncode(name)}</p>");
}

IEmailTemplate<string> template = new WelcomeTemplate();
EmailContent preview = template.Render("Sandeep");
MailRequest welcome = template.CreateMessage(["recipient@example.com"], "Sandeep");
```

The rendered message can be sent immediately or staged with
[Craft.Emails.Jobs](../Craft.Emails.Jobs/README.md). No extra template engine or global
template cache is imposed. For compiled Razor or provider-specific templates, supply an
application-owned implementation; never allow untrusted runtime code as a template.

Immediate delivery is independent of database transaction outcomes. Use the durable bridge
when mail depends on committed business data. Large or sensitive attachments and expiring
identity tokens need application-owned security/storage and generation policies rather
than unprotected durable payloads.
