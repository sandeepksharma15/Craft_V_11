namespace Craft.Outbox;

public interface IOutboxPublisher
{
    /// <summary>Deliver a committed message. Repeated delivery of the same EventId must be safe.</summary>
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default);
}
