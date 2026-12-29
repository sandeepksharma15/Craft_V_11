using Bunit;
using Craft.Core.Pagination;

namespace Craft.Blazor.CSS.Tests;

public sealed class GridManagementTests : BunitContext
{
    [Fact]
    public void InlineEdit_RetainsDraftForRetryWithoutChangingOriginal()
    {
        var view = Render<ManagementFixture>();
        view.Find("[aria-label='Edit Blue']").Click();
        view.Find("input[type=number]").Change("11");
        view.Instance.Fail = true;
        view.Find("form").Submit();
        Assert.Equal(1, view.Instance.Errors);
        Assert.Equal(2, view.Instance.Items[0].Units);
        Assert.DoesNotContain("Internal error", view.Markup);
        view.Instance.Fail = false;
        view.Find("form").Submit();
        Assert.Equal(11, view.Instance.Items[0].Units);
        Assert.Empty(view.FindAll("form"));
        Assert.Contains("16 total", view.Find(".craft-grid-summary").TextContent);
    }

    [Fact]
    public void Batch_RetainsSelectionOnFailureAndClearsItOnSuccess()
    {
        var view = Render<ManagementFixture>();
        view.Find("thead input").Change(true);
        view.Find("nav button:last-child").Click();
        view.Find("tbody input").Change(true);
        view.Instance.Fail = true;
        void Apply() => view.FindAll("button").Single(b => b.TextContent.Contains("Apply to selected")).Click();
        Apply();
        Assert.Equal(3, view.Instance.Selected.Count);
        Assert.Equal(1, view.Instance.Errors);
        Assert.Contains("Batch failed", view.Find("[role=alert]").TextContent);
        view.Instance.Fail = false;
        Apply();
        Assert.Empty(view.Instance.Selected);
        Assert.Equal(new object[] { 1, 2, 3 }, view.Instance.Applied.Order());
    }

    [Fact]
    public void GroupSummary_UsesPageRowsAndSurvivesCollapse()
    {
        var view = Render<ManagementFixture>();
        view.Find(".craft-grid-toolbar select").Change("Name");
        Assert.Single(view.FindAll(".craft-grid-group"));
        view.Find(".craft-grid-group button").Click();
        Assert.Empty(view.FindAll(".craft-grid-row"));
        Assert.Contains("7 total", view.Find(".craft-grid-group").TextContent);
        view.Find("nav button:last-child").Click();
        Assert.Contains("9 total", view.Find(".craft-grid-group").TextContent);
    }

    [Fact]
    public void RemoteScroll_ReportsIncompleteFirstPageInsteadOfEmptyResults()
    {
        var view = Render<CraftGrid<ManagementFixture.Stock>>(p => p
            .Add(c => c.Virtualize, true)
            .Add(c => c.EnablePagination, false)
            .Add(c => c.ItemKey, row => row.Id)
            .Add(c => c.ItemsProvider, (query, _) => Task.FromResult(
                new Page<ManagementFixture.Stock>([], new PageInfo(query.Page, query.PageSize, 100))))
            .AddChildContent<CraftGridColumn<ManagementFixture.Stock>>(column =>
                column.Add(c => c.PropertyExpression, row => row.Name)));

        Assert.Contains("Retry", view.Find("[role=alert]").TextContent);
    }

    [Fact]
    public void ResetView_RestoresOriginalOrderAndWidths()
    {
        var view = Render<ManagementFixture>();
        view.Find("[aria-label='Move Units earlier']").Click();
        view.Find("[aria-label='Width of Units']").Input("410");
        Assert.Contains("410px", view.Find("th[aria-label=Units]").GetAttribute("style"));
        Assert.Equal("Units", view.Find("th[aria-label]").TextContent.Trim());
        view.FindAll("button").Single(b => b.TextContent == "Reset view").Click();
        Assert.Equal("Name", view.Find("th[aria-label]").TextContent.Trim());
        Assert.Contains("180px", view.Find("th[aria-label=Units]").GetAttribute("style"));
    }
}
