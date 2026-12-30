using Microsoft.Extensions.Configuration;

namespace CraftWorkspace;

public sealed record Destination(string Section, string Group, string Title, string Keywords);

public static class WorkspaceMenu
{
    public static Destination[] Visible(WorkspaceSnapshot data, IConfiguration configuration)
    {
        IConfigurationSection menu = configuration.GetSection("Workspace:Navigation");
        return Permitted(data)
            .OrderBy(item => menu.GetValue($"{item.Section}:Position", 100))
            .Select(item => item with
            {
                Title = menu[$"{item.Section}:Title"] ?? item.Title,
                Group = menu[$"{item.Section}:Group"] ?? item.Group
            })
            .ToArray();
    }

    private static IEnumerable<Destination> Permitted(WorkspaceSnapshot data)
    {
        yield return new("overview", "Work", "Overview", "home dashboard");
        yield return new("orders", "Work", "Work orders", "requests tasks grid");
        yield return new("inbox", "Personal", "Notifications", "messages inbox alerts");
        yield return new("preferences", "Personal", "Preferences", "theme density appearance");

        if (data.CanConfigure)
            yield return new("settings", "Management", "Application settings", "name intake banner");

        if (data.CanAudit)
            yield return new("administration", "Management", "Administration", "accounts permissions history");
    }
}
