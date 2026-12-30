using System.ComponentModel.DataAnnotations;

namespace CraftWorkspace;

public sealed record WorkOrder(long Number, string Subject, string Team, bool Completed, long Revision);

public sealed record InboxItem(long Id, string Message, bool Seen);

public sealed record Appearance(bool Dark = false, bool Compact = false);

public sealed record WorkspaceSettings(string Name, string Announcement = "", bool Intake = true, long Revision = 0);

public sealed record WorkspaceSnapshot(WorkspaceSettings Settings, Appearance Appearance, WorkOrder[] Orders,
    InboxItem[] Inbox, bool CanConfigure, bool CanAudit);

public abstract record WorkspaceChange;

public sealed record SaveAppearance(Appearance Value) : WorkspaceChange;

public sealed record SaveSettings(WorkspaceSettings Value) : WorkspaceChange;

public sealed record SaveOrder(WorkOrder Value) : WorkspaceChange;

public sealed record MarkRead(long Through) : WorkspaceChange;

public interface IWorkspaceStore
{
    Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token);
    Task<bool> ApplyAsync(WorkspaceChange change, CancellationToken token);
}

public sealed class OrderDraft
{
    public static IReadOnlyList<string> Teams { get; } = ["Facilities", "Operations", "Technology"];

    [Required, StringLength(100, MinimumLength = 3)]
    public string? Subject { get; set; }

    public string Team { get; set; } = Teams[0];

    public static bool Valid(WorkOrder order)
        => order.Subject.Trim().Length is >= 3 and <= 100 && Teams.Contains(order.Team);
}

public sealed class SettingsDraft
{
    [Required, StringLength(50)]
    public string? Name { get; set; }

    [StringLength(180)]
    public string? Announcement { get; set; }

    public bool Intake { get; set; }

    public static bool Valid(WorkspaceSettings settings)
        => settings.Name.Trim().Length is > 0 and <= 50 && settings.Announcement.Length <= 180;
}
