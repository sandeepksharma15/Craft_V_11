# Craft.Notifications (P2.8)

Provider-neutral notifications. Reference this package for typed requests, channel providers and
preference-aware immediate delivery; no EF, HTTP, email transport, background worker or Blazor dependency.

- Recipient keys: `int`, `long`, `Guid` or canonical `string` (maximum 256 characters).
- Categories: lowercase ASCII letters/digits/dot/underscore/hyphen, up to 64 characters.
- Titles: plain text, up to 200 characters; messages: plain text, up to 4,000 characters.
- Type and priority are presentation/filtering metadata, not a priority queue.
- InApp, Email, Push, Sms and Webhook are channel flags. Register only implemented channels;
  unsupported requests fail validation rather than being silently dropped.

```csharp
services.AddCraftNotifications(channels => channels.Add<MyInAppChannel>(NotificationChannel.InApp));
services.AddScoped<INotificationPreferenceReader<KeyType>, MyRecipientPreferences>();
```

Implement `INotificationChannel<TKey>` for a single channel. Resolve the recipient/destination
from the trusted established scope, validate authorization, and use the supplied stable delivery ID
for idempotency. Return only after accepting delivery; throw if unsuccessful. Register an
`INotificationPreferenceReader<TKey>` to resolve effective preferences at delivery time; a missing
preference permits **in-app only**. The reader may return a more restrictive policy, including
no channels, or a category-specific override and minimum priority. No urgent-notification bypass.
Invalid preferences and provider exceptions fail closed with sanitized results. Only caller
cancellation is propagated. Delivery success means accepted or deliberately suppressed, not proof
of receipt. The host remains responsible for recipient authorization, consent and rate/abuse controls.

`INotificationService<TKey>.Validate(request)` verifies all requested channels before scheduling;
`DeliverAsync(new NotificationDelivery<TKey>(notificationId, deliveryId, channel, request), token)`
delivers one explicitly identified channel immediately. Do not call it inside a business save;
use the optional Jobs bridge for durable delivery after commit.

- [Craft.Notifications.Jobs](../Craft.Notifications.Jobs/README.md): transactional queue, optional relational inbox and preferences.
- [Craft.Notifications.Emails](../Craft.Notifications.Emails/README.md): optional email channel adapter.

Push, SMS, webhooks and realtime transports are extension points, not bundled delivery providers.
No arbitrary-address public send API, UI, attachments, receipt tracking or guaranteed exactly-once delivery.
