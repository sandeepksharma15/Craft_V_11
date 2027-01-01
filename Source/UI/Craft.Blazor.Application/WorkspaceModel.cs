using System.ComponentModel.DataAnnotations;

namespace Craft.Blazor.Application;

public sealed record InboxItem(long Id, string Message, bool Seen)
{
    public string? Source { get; init; }
}

public sealed record Appearance(bool Dark = false, bool Compact = false)
{
    public string? Language { get; init; }
}

public sealed record WorkspaceSettings(string Name, string Announcement = "", bool Intake = true, long Revision = 0)
{
    public string? Language { get; init; }
}

public abstract record WorkspaceChange;

public sealed record SaveAppearance(Appearance Value) : WorkspaceChange;

public sealed record SaveSettings(WorkspaceSettings Value) : WorkspaceChange;

public sealed record MarkRead(long Through) : WorkspaceChange;

public interface IWorkspaceStore
{
    Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token);
    Task<bool> ApplyAsync(WorkspaceChange change, CancellationToken token);
}

public sealed class SettingsDraft
{
    [Required, StringLength(50)]
    public string? Name { get; set; }

    [StringLength(180)]
    public string? Announcement { get; set; }

    public bool Intake { get; set; }
    public string? Language { get; set; }

    public static bool Valid(WorkspaceSettings settings)
        => settings.Name.Trim().Length is > 0 and <= 50 && settings.Announcement.Length <= 180;
}
