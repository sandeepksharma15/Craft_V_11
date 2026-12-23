using Craft.Core.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Notifications;

internal sealed class NotificationService<TKey>(IServiceProvider services, NotificationChannel channels,
    INotificationPreferenceReader<TKey>? preferences) : INotificationService<TKey> where TKey : notnull
{
    public Result Validate(NotificationRequest<TKey> request)
    {
        Result validation = NotificationValidation.Validate(request);
        if (validation.IsFailure)
            return validation;
        return (request.Channels & ~channels) == 0 ? Result.Success()
            : Result.Failure(new Error("notification.channel_unavailable", "A requested channel is not registered.", ErrorKind.Validation, "channels"));
    }

    public async Task<Result<NotificationDeliveryOutcome>> DeliverAsync(NotificationDelivery<TKey> delivery, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        cancellationToken.ThrowIfCancellationRequested();
        Result validation = NotificationValidation.Validate(delivery.Request);
        if (validation.IsFailure)
            return Result<NotificationDeliveryOutcome>.Failure(validation.Errors);
        if (delivery.NotificationId == Guid.Empty || delivery.DeliveryId == Guid.Empty
            || !NotificationValidation.IsSingleChannel(delivery.Channel)
            || !delivery.Request.Channels.HasFlag(delivery.Channel) || !channels.HasFlag(delivery.Channel))
            return Result<NotificationDeliveryOutcome>.Failure(new Error("notification.invalid_delivery", "Invalid or unregistered channel delivery.", ErrorKind.Validation));

        try
        {
            NotificationPreference preference = (preferences is null ? null
                : await preferences.FindAsync(delivery.Request.RecipientId, delivery.Request.Category, cancellationToken)) ?? new();
            if (!NotificationValidation.IsPreference(preference))
                return Failed();
            if (!preference.EnabledChannels.HasFlag(delivery.Channel) || delivery.Request.Priority < preference.MinimumPriority)
                return Result<NotificationDeliveryOutcome>.Success(NotificationDeliveryOutcome.Suppressed);

            await services.GetRequiredKeyedService<INotificationChannel<TKey>>(delivery.Channel).DeliverAsync(delivery, cancellationToken);
            return Result<NotificationDeliveryOutcome>.Success(NotificationDeliveryOutcome.Accepted);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return Failed(); }
    }

    private static Result<NotificationDeliveryOutcome> Failed()
        => Result<NotificationDeliveryOutcome>.Failure(new Error("notification.delivery_failed", "Notification delivery was not accepted.", ErrorKind.Unavailable));
}
