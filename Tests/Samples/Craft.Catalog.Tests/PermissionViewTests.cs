using Craft.Permissions;
using Craft.Permissions.Blazor;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.Catalog.Tests;

public sealed class PermissionViewTests
{
    [Fact]
    public void DisplayContext_AnyOfRequiresAValidAlternativeAndRejectsAmbiguousConfiguration()
    {
        PermissionCatalog catalog = new([new("orders.read", "Read"), new("orders.approve", "Approve")]);
        PermissionDisplayContext access = new(catalog, PermissionScope.Tenant,
            catalog.Snapshot(PermissionScope.Tenant, "revision", ["orders.read"]));

        Assert.True(access.CanShow(null, ["orders.approve", "orders.read"]));
        Assert.False(access.CanShow(null, ["orders.approve"]));
        Assert.False(access.CanShow(null, []));
        Assert.False(access.CanShow("orders.read", ["orders.approve"]));
        Assert.False(access.CanShow(null, ["", "orders.read"]));
        Assert.False((access with { Snapshot = null }).CanShow(null, ["orders.read"]));
    }

    [Theory]
    [InlineData("approved", true)]
    [InlineData("denied", false)]
    [InlineData("missing", false)]
    [InlineData("different scope", false)]
    [InlineData("incompatible version", false)]
    [InlineData("invalid bits", false)]
    [InlineData("no context", false)]
    [InlineData("unknown code", false)]
    public async Task PermissionView_RendersOnlyMatchingPermissionHint(string scenario, bool visible)
    {
        PermissionCatalog catalog = new([new("orders.approve", "Approve")]);
        PermissionSnapshot snapshot = catalog.Snapshot(PermissionScope.Tenant, "revision", ["orders.approve"]);
        PermissionSnapshot? selected = scenario switch
        {
            "denied" => catalog.Snapshot(PermissionScope.Tenant, "revision", []),
            "missing" => null,
            "incompatible version" => snapshot with { Version = "old" },
            "invalid bits" => snapshot with { Bits = "bad!" },
            _ => snapshot
        };
        PermissionDisplayContext? context = scenario == "no context" ? null
            : new(catalog, scenario == "different scope" ? PermissionScope.Application : PermissionScope.Tenant, selected);

        ServiceCollection services = new();
        services.AddLogging();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            RenderFragment child = builder =>
            {
                builder.OpenComponent<PermissionView>(0);
                builder.AddComponentParameter(1, nameof(PermissionView.Code), scenario == "unknown code" ? "orders.unknown" : "orders.approve");
                builder.AddComponentParameter(2, nameof(PermissionView.ChildContent), (RenderFragment)(content => content.AddContent(0, "Approve")));
                builder.AddComponentParameter(3, nameof(PermissionView.NotAuthorized), (RenderFragment)(content => content.AddContent(0, "Denied")));
                builder.CloseComponent();
            };
            ParameterView parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(CascadingValue<PermissionDisplayContext>.Value)] = context,
                [nameof(CascadingValue<PermissionDisplayContext>.ChildContent)] = child
            });
            return (await renderer.RenderComponentAsync<CascadingValue<PermissionDisplayContext>>(parameters)).ToHtmlString();
        });

        Assert.Equal(visible ? "Approve" : "Denied", html);
    }
}
