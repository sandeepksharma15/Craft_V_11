using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.Blazor.Primitives.Tests;

public sealed class NativeEventTests
{
    [Fact]
    public async Task NativeRazorEventDirectives_AreNotSerializedAsInlineHandlers()
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, services.GetRequiredService<ILoggerFactory>());
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<EventFixture>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { [nameof(EventFixture.Value)] = "Craft & Blazor" }));
            return root.ToHtmlString();
        });

        Assert.Contains("""<label for="native-name">Name</label>""", html);
        Assert.Matches("""<input id="native-name" value="Craft &amp; Blazor"\s*/?>""", html);
        Assert.Equal(2, Regex.Matches(html, """<button type="button" __internal_preventDefault_onclick __internal_stopPropagation_onclick>Click</button>""").Count);
        Assert.DoesNotContain("onclick=", html);
        Assert.DoesNotContain("oninput=", html);
    }
}
