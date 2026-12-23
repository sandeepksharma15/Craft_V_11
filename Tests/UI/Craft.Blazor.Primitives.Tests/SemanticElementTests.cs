using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.Blazor.Primitives.Tests;

public sealed class SemanticElementTests
{
    [Theory]
    [InlineData(typeof(Div), "div")]
    [InlineData(typeof(H1), "h1")]
    [InlineData(typeof(P), "p")]
    [InlineData(typeof(Section), "section")]
    [InlineData(typeof(Span), "span")]
    public async Task Container_RendersOnlyNativeElementAndEncodedContent(Type component, string tag)
    {
        Dictionary<string, object?> parameters = new()
        {
            ["id"] = "example",
            ["data-name"] = "A & B",
            [nameof(ContainerElement.ChildContent)] = (RenderFragment)(builder => builder.AddContent(0, "<script>"))
        };

        string html = await RenderAsync(component, parameters);

        Assert.Equal($"<{tag} id=\"example\" data-name=\"A &amp; B\">&lt;script&gt;</{tag}>", html);
    }

    [Theory]
    [InlineData(typeof(Br), "br")]
    [InlineData(typeof(Hr), "hr")]
    [InlineData(typeof(Img), "img")]
    public async Task VoidElement_RendersNativeVoidTagWithoutChildContent(Type component, string tag)
    {
        Dictionary<string, object?> parameters = new() { ["id"] = "example" };

        string html = await RenderAsync(component, parameters);

        Assert.Matches($"^<{tag} id=\"example\"\\s*/?>$", html);
        Assert.Null(component.GetProperty(nameof(ContainerElement.ChildContent)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConsumerMarkup_PreservesNestingAttributesAndNativeBooleanSemantics(bool hidden)
    {
        Dictionary<string, object?> parameters = new()
        {
            [nameof(PrimitiveFixture.Title)] = "Products <New>",
            [nameof(PrimitiveFixture.HideDescription)] = hidden
        };

        string html = await RenderAsync(typeof(PrimitiveFixture), parameters);
        string compact = Regex.Replace(html.Trim(), @">\s+<", "><");

        Assert.StartsWith("<section id=\"catalog\" class=\"catalog\" aria-label=\"Products\" data-owner=\"consumer\">", compact);
        Assert.Contains("<h1>Products &lt;New&gt;</h1>", compact);
        Assert.Contains("<div style=\"display:flex\"><span>Available</span>", compact);
        Assert.Contains(hidden ? "<p hidden>Description</p>" : "<p>Description</p>", compact);
        Assert.Contains("<a href=\"/catalog\">Native link</a></div>", compact);
        Assert.Matches("<img src=\"/images/product.svg\" alt=\"Product\" loading=\"lazy\"\\s*/?>", compact);
        Assert.EndsWith("</section>", compact);
    }

    [Fact]
    public async Task Render_ExplicitAttributeDictionaryAndNullContentAreSupported()
    {
        Dictionary<string, object?> parameters = new()
        {
            [nameof(HtmlElement.AdditionalAttributes)] = new Dictionary<string, object>
            {
                ["class"] = "unmodified",
                ["aria-hidden"] = "true",
                ["data-id"] = 42
            }
        };

        string html = await RenderAsync(typeof(Div), parameters);

        Assert.Equal("<div class=\"unmodified\" aria-hidden=\"true\" data-id=\"42\"></div>", html);
    }

    private static async Task<string> RenderAsync(Type component, Dictionary<string, object?> parameters)
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync(component, ParameterView.FromDictionary(parameters));
            return root.ToHtmlString();
        });
    }
}
