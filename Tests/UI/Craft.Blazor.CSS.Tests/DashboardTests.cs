using System.Globalization;
using Bunit;

namespace Craft.Blazor.CSS.Tests;

public sealed class DashboardTests : BunitContext
{
    [Theory]
    [InlineData("en-US", "#,##0.00", "1,234.50")]
    [InlineData("de-DE", "#,##0.00", "1.234,50")]
    [InlineData("en-US", "0.000", "1234.500")]
    public void NumericMask_UsesCultureForDisplayAndParsing(string locale, string mask, string expected)
    {
        decimal? saved = null;
        var view = Render<CraftNumericInput<decimal?>>(p => p.Add(c => c.Label, "Price")
            .Add(c => c.Calculator, false).Add(c => c.Culture, CultureInfo.GetCultureInfo(locale))
            .Add(c => c.Mask, mask).Add(c => c.Value, 1234.5m).Add(c => c.ValueChanged, next => saved = next));
        Assert.Equal(expected, view.Find("input").GetAttribute("value"));
        view.Find("input").Change("0");
        view.Find("input").Change(expected);
        Assert.Equal(1234.5m, saved);
        view.Find("input").Change("");
        Assert.Null(saved);
    }

    [Theory]
    [InlineData("1,2.00")]
    [InlineData("12.345")]
    [InlineData("12345678901234567890123456789.25")]
    [InlineData("letters")]
    public void NumericMask_RejectsInvalidOrInexactValues(string value)
    {
        int commits = 0;
        var view = Render<CraftNumericInput<decimal>>(p => p.Add(c => c.Label, "Amount")
            .Add(c => c.Calculator, false).Add(c => c.Culture, CultureInfo.InvariantCulture)
            .Add(c => c.ValueChanged, _ => commits++));
        view.Find("input").Change(value);
        Assert.Equal(0, commits);
        Assert.Contains("Amount", view.Find("[role=alert]").TextContent);
    }

    [Fact]
    public void BarChart_UsesSharedBaselineAndSelectsUnderlyingPoint()
    {
        ChartPoint[] points = [new("Refunds", -20), new("Sales", 20)];
        ChartPoint? selected = null;
        var view = Render<CraftChart>(p => p.Add(c => c.Label, "Balance").Add(c => c.Kind, ChartKind.Bar)
            .Add(c => c.Points, points).Add(c => c.OnSelect, point => selected = point));
        var bars = view.FindAll("rect");
        Assert.Equal("110", bars[0].GetAttribute("y"));
        Assert.Equal("16", bars[1].GetAttribute("y"));
        Assert.All(bars, bar => Assert.Equal("94", bar.GetAttribute("height")));
        view.FindAll("button")[1].Click();
        Assert.Equal(points[1], selected);
        Assert.Equal(2, view.FindAll("tbody tr").Count);
    }

    [Fact]
    public void Donut_HandlesZeroTotalAndComputesShares()
    {
        var view = Render<CraftChart>(p => p.Add(c => c.Label, "Totals").Add(c => c.Kind, ChartKind.Donut)
            .Add(c => c.Points, new ChartPoint[] { new("North", 0) }));
        Assert.Empty(view.FindAll("svg"));
        Assert.NotNull(view.Find("[role=status]"));
        view.Render(p => p.Add(c => c.Points, new ChartPoint[] { new("North", 1), new("South", 3) }));
        Assert.Equal("25 100", view.Find("circle").GetAttribute("stroke-dasharray"));
        Assert.Equal("-25", view.FindAll("circle")[1].GetAttribute("stroke-dashoffset"));
    }

    [Fact]
    public void FlatSparkline_HasFiniteCoordinates()
    {
        var view = Render<CraftSparkline>(p => p.Add(c => c.Values, new decimal[] { 5, 5 }));
        Assert.Equal("150,110 450,110", view.Find("polyline").GetAttribute("points"));
        Assert.Equal("true", view.Find("svg").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void Gauge_NormalizesOffsetRangeAndExposesActualValue()
    {
        var view = Render<CraftGauge>(p => p.Add(c => c.Label, "Temperature").Add(c => c.Min, -10)
            .Add(c => c.Max, 30).Add(c => c.Value, 0));
        Assert.Equal("0", view.Find("[role=meter]").GetAttribute("aria-valuenow"));
        Assert.Equal("25 100", view.Find("path[stroke-dasharray]").GetAttribute("stroke-dasharray"));
    }

    [Fact]
    public void Progress_OmitsValueWhenIndeterminate()
    {
        var view = Render<CraftProgress>(p => p.Add(c => c.Label, "Sync"));
        Assert.False(view.Find("progress").HasAttribute("value"));
        view.Render(p => p.Add(c => c.Value, 25));
        Assert.Equal("25", view.Find("progress").GetAttribute("value"));
    }
}
