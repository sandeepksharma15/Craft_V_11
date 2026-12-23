using System.Text;
using Craft.Core.Results;

namespace Craft.Notifications;

public static class NotificationValidation
{
    public static bool IsSupportedKey<TKey>() where TKey : notnull
        => typeof(TKey) == typeof(int) || typeof(TKey) == typeof(long) || typeof(TKey) == typeof(Guid) || typeof(TKey) == typeof(string);

    public static bool IsValidKey<TKey>(TKey key) where TKey : notnull
        => IsSupportedKey<TKey>() && !EqualityComparer<TKey>.Default.Equals(key, default)
            && (key is not string text || IsText(text, 256, false));

    public static bool IsCategory(string? category)
        => category is { Length: > 0 and <= 64 }
            && category.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-');

    public static bool IsSingleChannel(NotificationChannel channel)
        => channel is NotificationChannel.InApp or NotificationChannel.Email or NotificationChannel.Push or NotificationChannel.Sms or NotificationChannel.Webhook;

    public static bool IsPreference(NotificationPreference? preference)
        => preference is not null && (preference.EnabledChannels & ~NotificationChannel.All) == 0
            && Enum.IsDefined(preference.MinimumPriority);

    public static Result Validate<TKey>(NotificationRequest<TKey>? request) where TKey : notnull
    {
        if (request is null || !IsValidKey(request.RecipientId))
            return Invalid("recipientId");
        if (!IsCategory(request.Category))
            return Invalid("category");
        if (!IsText(request.Title, 200, false))
            return Invalid("title");
        if (!IsText(request.Message, 4000, true))
            return Invalid("message");
        if (request.Channels == NotificationChannel.None || (request.Channels & ~NotificationChannel.All) != 0)
            return Invalid("channels");
        if (!Enum.IsDefined(request.Priority) || !Enum.IsDefined(request.Type))
            return Invalid("priorityOrType");
        return Result.Success();
    }

    private static bool IsText(string? text, int maximum, bool multiline)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > maximum
            || text.Any(c => char.IsControl(c) && !(multiline && c is '\r' or '\n' or '\t')))
            return false;
        try { _ = new UTF8Encoding(false, true).GetByteCount(text); return true; }
        catch (EncoderFallbackException) { return false; }
    }

    private static Result Invalid(string target)
        => Result.Failure(new Error("notification.invalid", "Invalid notification.", ErrorKind.Validation, target));
}
