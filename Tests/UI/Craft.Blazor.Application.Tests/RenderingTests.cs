using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Blazor.Application.Tests;

public sealed class RenderingTests : BunitContext
{
    public RenderingTests()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        Services.AddScoped<ApplicationText>();
    }

    [Fact]
    public void ToolbarOmitsForbiddenActionsAndDisablesUnavailableOnes()
    {
        var data = new WorkspaceSnapshot(new WorkspaceSettings("Test"), new Appearance(), [], ["read"]);
        var context = new WorkspaceContext(data, null, default);
        int calls = 0;
        EventCallback callback = EventCallback.Factory.Create(this, () => calls++);
        ApplicationAction[] actions = [new("Open", callback, "read"), new("Remove", callback, "write"),
            new("Export", callback, Disabled: true)];

        var toolbar = Render<ApplicationActions>(parameters => parameters
            .AddCascadingValue(context).Add(component => component.Label, "Orders")
            .Add(component => component.Actions, actions));

        Assert.DoesNotContain("Remove", toolbar.Markup);
        Assert.True(toolbar.FindAll("button")[1].HasAttribute("disabled"));
        toolbar.Find("button").Click();
        Assert.Equal(1, calls);
    }

    [Fact]
    public void BoundaryHidesExceptionAndRetries()
    {
        bool failed = true;
        RenderFragment body = builder =>
        {
            if (failed)
                throw new InvalidOperationException("Internal data");

            builder.AddContent(0, "Recovered");
        };
        var boundary = Render<ApplicationBoundary>(parameters => parameters.Add(component => component.ChildContent, body));
        Assert.DoesNotContain("Internal data", boundary.Markup);
        Assert.Contains("Retry", boundary.Find("[role=alert]").TextContent);
        failed = false;
        boundary.Find("button").Click();
        Assert.Contains("Recovered", boundary.Markup);
    }
}
