using System.Security.Cryptography;
using System.Text;
using Craft.Core.Results;
using Craft.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Craft.Notifications;

public interface INotificationQueue<TContext, TKey> where TContext : DbContext where TKey : notnull
{
    /// <summary>Stage one durable job per channel in the caller's unit of work. The caller commits.</summary>
    Result<Guid> Queue(NotificationRequest<TKey> request, DateTimeOffset? notBefore = null, Guid? notificationId = null);
}

internal sealed class NotificationQueue<TContext, TKey>(IJobScheduler<TContext> scheduler, INotificationService<TKey> notifications)
    : INotificationQueue<TContext, TKey> where TContext : DbContext where TKey : notnull
{
    public Result<Guid> Queue(NotificationRequest<TKey> request, DateTimeOffset? notBefore = null, Guid? notificationId = null)
    {
        Result validation = notifications.Validate(request);
        if (validation.IsFailure)
            return Result<Guid>.Failure(validation.Errors);
        Guid id = notificationId ?? Guid.NewGuid();
        if (id == Guid.Empty)
            return Result<Guid>.Failure(new Error("notification.invalid", "Notification ID must not be empty.", ErrorKind.Validation, "notificationId"));

        foreach (NotificationChannel channel in Enum.GetValues<NotificationChannel>().Where(NotificationValidation.IsSingleChannel))
        {
            if (!request.Channels.HasFlag(channel))
                continue;
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"craft.notifications.v1:{id:N}:{(int)channel}")));
            Guid deliveryId = new(hash.AsSpan(0, 16));
            scheduler.Schedule<NotificationDeliveryJob<TKey>, NotificationDelivery<TKey>>(
                new(id, deliveryId, channel, request), notBefore, deliveryId);
        }
        return Result<Guid>.Success(id);
    }
}

public sealed class NotificationDeliveryJob<TKey>(INotificationService<TKey> notifications) : IBackgroundJob<NotificationDelivery<TKey>> where TKey : notnull
{
    public async Task ExecuteAsync(NotificationDelivery<TKey> arguments, JobExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (arguments.DeliveryId != context.JobId
            || (await notifications.DeliverAsync(arguments, cancellationToken)).IsFailure)
            throw new InvalidOperationException("Notification delivery was not accepted.");
    }
}
