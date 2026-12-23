using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.Blazor.Primitives.Tests;

public sealed class RenderingEquivalenceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task NativeAndPrimitiveTables_ProduceIdenticalMarkupForFiveHundredRows()
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await RenderAsync(renderer, false, 5);
            await RenderAsync(renderer, true, 5);

            long start = Stopwatch.GetTimestamp();
            string native = await RenderAsync(renderer, false, 500);
            TimeSpan nativeElapsed = Stopwatch.GetElapsedTime(start);

            start = Stopwatch.GetTimestamp();
            string components = await RenderAsync(renderer, true, 500);
            TimeSpan componentsElapsed = Stopwatch.GetElapsedTime(start);

            Assert.Equal(native, components);
            Assert.Equal(500, Regex.Matches(components, "<tr>").Count);
            output.WriteLine($"500 rows: native {nativeElapsed.TotalMilliseconds:F2} ms; primitives {componentsElapsed.TotalMilliseconds:F2} ms.");
        });
    }

    private static async Task<string> RenderAsync(HtmlRenderer renderer, bool usePrimitives, int rows)
    {
        Dictionary<string, object?> values = new()
        {
            [nameof(TableEquivalenceFixture.UsePrimitives)] = usePrimitives,
            [nameof(TableEquivalenceFixture.Rows)] = rows
        };

        HtmlRootComponent root = await renderer.RenderComponentAsync<TableEquivalenceFixture>(ParameterView.FromDictionary(values));
        return Regex.Replace(root.ToHtmlString().Trim(), @">\s+<", "><");
    }
}
