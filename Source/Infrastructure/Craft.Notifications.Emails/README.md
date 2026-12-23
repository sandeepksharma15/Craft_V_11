# Craft.Notifications.Emails (P2.8)

Optional email provider adapter for Craft.Notifications. Reference it alongside your selected
notification persistence/delivery integration.

```csharp
services.AddCraftSmtpEmails(options =>
{
    options.Host = "smtp.example.com";
    options.SenderAddress = "catalog@example.com";
});
services.AddScoped<INotificationEmailRecipient<KeyType>, VerifiedRecipientDirectory>();
services.AddCraftNotifications(channels => channels.AddEmail());
```

With storage and Jobs, compose `channels.AddInApp<AppDbContext>().AddEmail()` instead of
registering notifications twice. Use existing `Craft.Emails` scoped provider configuration; the
adapter resolves a trusted verified address by recipient key at delivery, never from queued content.
The lookup must be constrained to the current authorized tenant and reject removed/inactive recipients.
Email requires explicit effective preference opt-in. The adapter forwards the stable delivery ID,
plain-text title and body to `IMailService`; no second email job is created. Missing/invalid addresses
and failed mail acceptance are notification failures; existing Jobs attempt limits bound retries.
Provider acceptance, not recipient inbox delivery, is the success criterion.
