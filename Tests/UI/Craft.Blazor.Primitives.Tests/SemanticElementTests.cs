using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.Blazor.Primitives.Tests;

public sealed class SemanticElementTests
{
    public static TheoryData<Type, string> Containers => Elements<ContainerElement>();

    public static TheoryData<Type, string> Voids => Elements<HtmlElement>(voidOnly: true);

    private static TheoryData<Type, string> Elements<TElement>(bool voidOnly = false)
    {
        TheoryData<Type, string> data = new();

        foreach (Type type in typeof(HtmlElement).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(TElement).IsAssignableFrom(type)
                && (!voidOnly || !typeof(ContainerElement).IsAssignableFrom(type)))
            .OrderBy(type => type.Name, StringComparer.Ordinal))
            data.Add(type, type.Name.ToLowerInvariant());

        return data;
    }

    [Theory]
    [MemberData(nameof(Containers))]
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
    [MemberData(nameof(Voids))]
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
        Assert.Contains("""<table aria-label="Inventory"><caption>Inventory</caption><thead><tr><th scope="col">Product</th></tr></thead><tbody><tr><td>Keyboard</td></tr></tbody></table>""", compact);
        Assert.Contains("""<form action="/catalog" method="post">""", compact);
        Assert.Contains("""<label for="product-name">Name</label>""", compact);
        Assert.Matches("""<input id="product-name" name="name" required\s*/?>""", compact);
        Assert.Contains("""<select name="category"><option value="music">Music</option></select>""", compact);
        Assert.Contains("""<button type="submit">Save</button>""", compact);
        Assert.Contains("<details><summary>More</summary><p>Details</p></details>", compact);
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
