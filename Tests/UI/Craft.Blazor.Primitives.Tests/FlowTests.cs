using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.Blazor.Primitives.Tests;

public sealed class FlowTests
{
    [Theory]
    [InlineData(true, "one", "<p>yes</p><span>short</span>", "<p>first</p>")]
    [InlineData(false, "missing", "<p>no</p><span>unless</span>", "<p>default</p>")]
    [InlineData(false, null, "<p>no</p><span>unless</span>", "<p>null</p>")]
    public async Task Flow_RendersOnlySelectedBranches(bool condition, string? selection, string lead, string tail)
    {
        string html = await RenderAsync(new()
        {
            [nameof(FlowFixture.Condition)] = condition,
            [nameof(FlowFixture.Selection)] = selection,
            [nameof(FlowFixture.Items)] = new[] { "a", "b" }
        });

        Assert.Equal(lead + "<span>0</span><span>1</span><span>2</span><p>a</p><p>b</p>" + tail, html);
    }

    [Theory]
    [InlineData(5, 0, -2, "<span>5</span><span>3</span><span>1</span>")]
    [InlineData(0, 5, 2, "<span>0</span><span>2</span><span>4</span>")]
    [InlineData(2, 2, 1, "")]
    [InlineData(5, 0, 1, "")]
    [InlineData(0, 5, -1, "")]
    [InlineData(int.MaxValue - 1, int.MaxValue, 2, "<span>2147483646</span>")]
    [InlineData(int.MinValue + 1, int.MinValue, -2, "<span>-2147483647</span>")]
    public async Task For_RendersFiniteRangeAndHandlesIntegerLimits(int start, int end, int step, string expected)
    {
        string html = await RenderAsync(new()
        {
            [nameof(FlowFixture.Start)] = start,
            [nameof(FlowFixture.EndExclusive)] = end,
            [nameof(FlowFixture.Step)] = step,
            [nameof(FlowFixture.Items)] = Array.Empty<string>()
        });

        Assert.Equal("<p>no</p><span>unless</span>" + expected + "<p>empty</p><p>null</p>", html);
    }

    [Fact]
    public async Task For_RejectsZeroStep()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            RenderAsync(new() { [nameof(FlowFixture.Step)] = 0 }));
    }

    [Fact]
    public async Task ForEach_EnumeratesOnlyOnce()
    {
        int enumerations = 0;
        IEnumerable<string> Items()
        {
            enumerations++;
            yield return "once";
        }

        string html = await RenderAsync(new() { [nameof(FlowFixture.Items)] = Items() });

        Assert.Contains("<p>once</p>", html);
        Assert.Equal(1, enumerations);
    }

    private static async Task<string> RenderAsync(Dictionary<string, object?> values)
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<FlowFixture>(ParameterView.FromDictionary(values));
            return Regex.Replace(root.ToHtmlString().Trim(), @">\s+<", "><");
        });
    }
}
