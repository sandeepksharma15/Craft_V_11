using Craft.Outbox;
using Microsoft.Extensions.Logging;

namespace Craft.Catalog.Data;

public sealed class CatalogOutboxPublisher(ILogger<CatalogOutboxPublisher> logger) : IOutboxPublisher
{
    public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Reference sample only; production publishers must acknowledge the real destination.
        logger.LogInformation("Catalog delivered outbox event {EventId} ({EventType}).", message.EventId, message.EventType);
        return Task.CompletedTask;
    }
}
