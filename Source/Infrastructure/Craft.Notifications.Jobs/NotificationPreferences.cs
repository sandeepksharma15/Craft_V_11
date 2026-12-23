using Craft.Core.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Craft.Notifications;

internal sealed class NotificationPreferences<TContext, TKey>(TContext context, ICurrentUser<TKey>? user = null)
    : INotificationPreferences<TKey>, INotificationPreferenceReader<TKey> where TContext : DbContext where TKey : notnull
{
    public async Task<NotificationPreference?> FindAsync(TKey recipientId, string category, CancellationToken cancellationToken = default)
    {
        if (!NotificationValidation.IsCategory(category))
            throw new ArgumentException("Invalid notification category.", nameof(category));
        string recipient = NotificationFeature.HashKey(recipientId);
        var candidates = await ScopedRows(recipient).Where(row => row.Category == category || row.Category == "")
            .Select(row => new { row.Category, row.EnabledChannels, row.MinimumPriority }).ToListAsync(cancellationToken);
        var match = candidates.FirstOrDefault(row => row.Category == category) ?? candidates.FirstOrDefault(row => row.Category == "");
        return match is null ? null : new(match.EnabledChannels, match.MinimumPriority);
    }

    public async Task<NotificationPreference?> GetAsync(string? category = null, CancellationToken cancellationToken = default)
    {
        string key = CategoryKey(category);
        return await ScopedRows(CurrentRecipient()).Where(row => row.Category == key)
            .Select(row => new NotificationPreference(row.EnabledChannels, row.MinimumPriority)).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task SetAsync(NotificationPreference preference, string? category = null, CancellationToken cancellationToken = default)
    {
        if (!NotificationValidation.IsPreference(preference))
            throw new ArgumentException("Invalid notification preference.", nameof(preference));
        string partition = NotificationFeature.Require(context).Partition;
        string recipient = CurrentRecipient();
        string key = CategoryKey(category);
        NotificationPreferenceRecord? row = await context.Set<NotificationPreferenceRecord>().FindAsync([partition, recipient, key], cancellationToken);
        if (row is null)
        {
            row = new() { Partition = partition, Recipient = recipient, Category = key };
            context.Add(row);
        }
        row.EnabledChannels = preference.EnabledChannels;
        row.MinimumPriority = preference.MinimumPriority;
    }

    private IQueryable<NotificationPreferenceRecord> ScopedRows(string recipient)
    {
        string partition = NotificationFeature.Require(context).Partition;
        return context.Set<NotificationPreferenceRecord>().AsNoTracking()
            .Where(row => row.Partition == partition && row.Recipient == recipient);
    }

    private string CurrentRecipient()
        => NotificationActor.Hash(user);

    private static string CategoryKey(string? category)
        => category is null ? "" : NotificationValidation.IsCategory(category) ? category
            : throw new ArgumentException("Invalid notification category.", nameof(category));
}
