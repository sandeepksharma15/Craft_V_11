using Craft.Core.Abstractions;
using Craft.Notifications;

namespace Craft.Catalog.Emails;

internal sealed class CatalogNotificationRecipient(ICurrentTenant<long> tenant) : INotificationEmailRecipient<long>
{
    public Task<string?> FindAddressAsync(long recipientId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<string?>(tenant.TryGetId(out long tenantId) && tenantId == recipientId && recipientId is 1 or 2
            ? $"demo{recipientId}@example.test" : null);
    }
}
