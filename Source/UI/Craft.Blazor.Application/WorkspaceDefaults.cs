using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Craft.Blazor.Application;

/// <summary>Application defaults and the allowed personal and tenant overrides.</summary>
public sealed class WorkspaceDefaults
{
    private static readonly HashSet<string> KnownCultures = CultureInfo.GetCultures(CultureTypes.AllCultures)
        .Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public WorkspaceDefaults(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection("Workspace");
        string? language = section["Language"];
        Culture = language is null ? CultureInfo.CurrentUICulture : ReadCulture(language);

        string[] names = section.GetSection("SupportedCultures").Get<string[]>() ?? ["en-US", "fr-FR", "ar-EG"];
        if (names.Length is < 1 or > 64)
            throw new InvalidOperationException("Configure between 1 and 64 workspace cultures.");

        SupportedCultures = Array.AsReadOnly(names.Select(ReadCulture).DistinctBy(item => item.Name).ToArray());
        Name = section["Name"];
        Announcement = section["Announcement"] ?? "";
        Intake = section.GetValue("Intake", true);
        if (!SettingsDraft.Valid(CreateSettings("Workspace")))
            throw new InvalidOperationException("Check Workspace name and announcement lengths.");
    }

    public CultureInfo Culture { get; }
    public IReadOnlyList<CultureInfo> SupportedCultures { get; }
    public string? Name { get; }
    public string Announcement { get; }
    public bool Intake { get; }

    public WorkspaceSettings CreateSettings(string fallbackName)
        => new(Name ?? fallbackName, Announcement, Intake);

    public bool Allows(string? name) => name is null || Find(name) is not null;

    public CultureInfo Resolve(WorkspaceSettings settings, Appearance appearance)
        => Find(appearance.Language) ?? Find(settings.Language) ?? Culture;

    private CultureInfo? Find(string? name)
        => SupportedCultures.FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static CultureInfo ReadCulture(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !KnownCultures.Contains(name))
            throw new InvalidOperationException($"Unsupported workspace culture '{name}'.");

        return CultureInfo.GetCultureInfo(name);
    }
}
