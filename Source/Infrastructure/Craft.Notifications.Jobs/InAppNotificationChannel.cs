using Microsoft.EntityFrameworkCore;

namespace Craft.Notifications;

public sealed class InAppNotificationChannel<TContext, TKey>(TContext context, TimeProvider clock)
    : INotificationChannel<TKey> where TContext : DbContext where TKey : notnull
{
    public async Task DeliverAsync(NotificationDelivery<TKey> delivery, CancellationToken cancellationToken = default)
    {
        if (delivery.Channel != NotificationChannel.InApp || delivery.NotificationId == Guid.Empty
            || delivery.DeliveryId == Guid.Empty || NotificationValidation.Validate(delivery.Request).IsFailure
            || !delivery.Request.Channels.HasFlag(NotificationChannel.InApp))
            throw new InvalidOperationException("Invalid in-app notification delivery.");
        string partition = NotificationFeature.Require(context).Partition;
        if (context.ChangeTracker.HasChanges() || context.Database.CurrentTransaction is not null
            || System.Transactions.Transaction.Current is not null)
            throw new InvalidOperationException("In-app delivery requires an independent, clean unit of work.");

        NotificationRequest<TKey> request = delivery.Request;
        string recipient = NotificationFeature.HashKey(request.RecipientId);
        NotificationRecord? existing = await context.Set<NotificationRecord>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == delivery.NotificationId && row.Partition == partition, cancellationToken);
        if (existing is not null)
        {
            if (existing.DeliveryId != delivery.DeliveryId || existing.Recipient != recipient || existing.Category != request.Category
                || existing.Title != request.Title || existing.Message != request.Message || existing.Type != request.Type
                || existing.Priority != request.Priority)
                throw new InvalidOperationException("Notification ID is already in use.");
            return;
        }

        context.Add(new NotificationRecord
        {
            Id = delivery.NotificationId, DeliveryId = delivery.DeliveryId, Partition = partition, Recipient = recipient,
            Category = request.Category, Title = request.Title, Message = request.Message, Type = request.Type,
            Priority = request.Priority, CreatedOnUtc = clock.GetUtcNow().UtcDateTime
        });
        await context.SaveChangesAsync(cancellationToken);
    }
}
