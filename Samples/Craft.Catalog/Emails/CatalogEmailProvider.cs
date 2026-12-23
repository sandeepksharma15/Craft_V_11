using System.Collections.Concurrent;
using Craft.Core.Abstractions;
using Craft.Emails;

namespace Craft.Catalog.Emails;

public sealed record CatalogEmailReceipt(Guid DeliveryId, long TenantId);

public sealed class CatalogEmailCapture
{
    public ConcurrentQueue<CatalogEmailReceipt> Accepted { get; } = new();
}

// In-process demonstration only. No message is transmitted to a mail server.
internal sealed class CatalogEmailProvider(CatalogEmailCapture capture, ICurrentTenant<long> tenant) : IEmailProvider
{
    public Task SendAsync(MailRequest request, Guid deliveryId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!tenant.TryGetId(out long key))
            throw new InvalidOperationException("Email delivery requires the established demo tenant.");

        capture.Accepted.Enqueue(new(deliveryId, key));
        return Task.CompletedTask;
    }
}
