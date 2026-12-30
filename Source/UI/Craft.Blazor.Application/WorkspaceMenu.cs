using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Blazor.Application;

public sealed record Destination(string Section, string Group, string Title, string Keywords,
    string? Permission = null, Type? Component = null, string? Href = null);

public interface IApplicationModule
{
    void Register(ApplicationBuilder builder);
}

public sealed class ApplicationBuilder
{
    private readonly List<Destination> _pages =
    [
        new("overview", "Work", "Overview", "home dashboard"),
        new("inbox", "Personal", "Notifications", "messages inbox alerts"),
        new("preferences", "Personal", "Preferences", "theme density appearance"),
        new("settings", "Management", "Application settings", "name intake banner", "workspace.configure")
    ];

    public ApplicationBuilder AddModule<TModule>() where TModule : IApplicationModule, new()
    {
        new TModule().Register(this);
        return this;
    }

    public ApplicationBuilder AddPage<TPage>(string section, string group, string title,
        string keywords = "", string? permission = null) where TPage : IComponent
        => Add(new Destination(section, group, title, keywords, permission, typeof(TPage)));

    public ApplicationBuilder AddLink(string section, string group, string title, string href,
        string keywords = "", string? permission = null)
    {
        if (string.IsNullOrWhiteSpace(href) || href.StartsWith('/') || href.Contains('\\')
            || !Uri.IsWellFormedUriString(href, UriKind.Relative))
            throw new ArgumentException("Use an application-relative link.", nameof(href));

        return Add(new Destination(section, group, title, keywords, permission, Href: href));
    }

    public WorkspaceMenu Build() => new(_pages.ToArray());

    private ApplicationBuilder Add(Destination page)
    {
        if (string.IsNullOrWhiteSpace(page.Section) || !page.Section.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            || _pages.Any(p => string.Equals(p.Section, page.Section, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Use a unique section key containing letters, digits or dashes.");

        ArgumentException.ThrowIfNullOrWhiteSpace(page.Group);
        ArgumentException.ThrowIfNullOrWhiteSpace(page.Title);
        if (page.Permission is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(page.Permission);

        _pages.Add(page);
        return this;
    }
}

public sealed class WorkspaceMenu
{
    private readonly Destination[] _pages;

    internal WorkspaceMenu(Destination[] pages) => _pages = pages;

    public Destination[] Visible(WorkspaceSnapshot data, IConfiguration configuration, ApplicationText text)
    {
        IConfigurationSection menu = configuration.GetSection("Workspace:Navigation");
        return _pages.Where(page => data.Can(page.Permission))
            .OrderBy(item => menu.GetValue($"{item.Section}:Position", 100))
            .Select(item => item with
            {
                Title = text[menu[$"{item.Section}:Title"] ?? item.Title],
                Group = text[menu[$"{item.Section}:Group"] ?? item.Group]
            })
            .ToArray();
    }
}

public static class ApplicationRegistration
{
    public static IServiceCollection AddCraftApplication<TStore>(this IServiceCollection services,
        Action<ApplicationBuilder>? configure = null) where TStore : class, IWorkspaceStore
    {
        if (services.Any(service => service.ServiceType == typeof(WorkspaceMenu)))
            throw new InvalidOperationException("Register the application once and compose modules in its callback.");

        var builder = new ApplicationBuilder();
        configure?.Invoke(builder);
        services.AddSingleton(builder.Build());
        services.AddScoped<ApplicationText>();
        services.AddScoped<IWorkspaceStore, TStore>();
        services.AddScoped<WorkspaceSession>();
        return services;
    }
}
