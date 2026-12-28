using Bunit;
using Craft.Blazor.CSS.Http;
using Craft.Core.Pagination;
using Craft.QuerySpec;
using Row = Craft.Blazor.CSS.Tests.GridFixture.Record;

namespace Craft.Blazor.CSS.Tests;

public sealed class GridTests : BunitContext
{
    [Fact]
    public void Columns_KeepDeclarationOrderAndRemoveConditionalTemplate()
    {
        var view = Render<GridFixture>();
        Assert.Contains("Manage Alia", view.Find(".craft-grid-row").TextContent);
        Assert.DoesNotContain("Id", view.Find("thead").TextContent);
        Assert.Equal("ascending", view.Find("th[aria-sort]").GetAttribute("aria-sort"));

        view.Find("th[aria-sort] button").Click();
        Assert.Contains("Cora", view.Find(".craft-grid-row").TextContent);
        view.Render(p => p.Add(f => f.Permissions, false));
        Assert.Empty(view.FindAll(".craft-grid-table-only"));
        Assert.Equal("descending", view.Find("th[aria-sort]").GetAttribute("aria-sort"));
    }

    [Fact]
    public void FilterAndSearch_ResetPageAndCombine()
    {
        var view = Render<GridFixture>();
        view.Find("nav button:last-child").Click();
        Assert.Single(view.FindAll(".craft-grid-row"));

        view.Find("[aria-label='Filter Team']").Change("blu");
        Assert.Equal(2, view.FindAll(".craft-grid-row").Count);
        view.Find("[aria-label='Search Users']").Change("BEN");
        Assert.Contains("Ben", view.Find(".craft-grid-row").TextContent);
        view.Find("[aria-label='Search Users']").Change("Alia");
        Assert.Contains("No records", view.Markup);
    }

    [Fact]
    public void SelectionExpansionAndActions_FollowStableKeysAcrossPages()
    {
        var view = Render<GridFixture>();
        view.Find(".craft-grid-row input").Change(true);
        Assert.Equal(2, Assert.Single(view.Instance.Selected));
        view.Find(".craft-grid-actions button").Click();
        Assert.Equal(2, view.Instance.Viewed);
        view.Find("[aria-expanded=false]").Click();
        view.Find("nav button:last-child").Click();
        Assert.Empty(view.FindAll("em"));
        view.Find("nav button:first-child").Click();
        Assert.Equal("Details for Alia", view.Find("em").TextContent);
        Assert.Single(view.FindAll(".craft-grid-row[data-selected]"));
    }

    [Fact]
    public async Task Provider_LateResponseCannotReplaceNewerPage()
    {
        TaskCompletionSource<Page<Row>> slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken first = default;
        int calls = 0;
        Task<Page<Row>> Fetch(GridRequest request, CancellationToken token)
        {
            if (++calls == 1)
            {
                first = token;
                return slow.Task;
            }

            return Task.FromResult(Page("Latest"));
        }

        var view = Render<GridFixture>(p => p.Add(f => f.Provider, Fetch));
        Assert.Contains("Loading", view.Markup);
        var grid = view.FindComponent<CraftGrid<Row>>();
        await grid.InvokeAsync(grid.Instance.RefreshAsync);
        Assert.True(first.IsCancellationRequested);
        slow.SetResult(Page("Obsolete"));
        await grid.InvokeAsync(() => Task.CompletedTask);
        Assert.Contains("Latest", view.Markup);
        Assert.DoesNotContain("Obsolete", view.Markup);
    }

    [Fact]
    public void Provider_ErrorOffersRetryWithoutExposingException()
    {
        int calls = 0;
        Task<Page<Row>> Fetch(GridRequest request, CancellationToken token)
            => ++calls == 1 ? throw new HttpRequestException("sensitive") : Task.FromResult(Page("Recovered"));

        var view = Render<GridFixture>(p => p.Add(f => f.Provider, Fetch));
        Assert.DoesNotContain("sensitive", view.Markup);
        view.Find("[role=alert] button").Click();
        Assert.Contains("Recovered", view.Markup);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void QueryAdapter_PreservesExternalFiltersAndGroupsSearch()
    {
        GridRequest request = new(3, 25, "a%b", ["UserName", "Email"],
            new Dictionary<string, string> { ["Team"] = "Blue" }, [new GridSort("Name", true)]);
        QueryRequest query = CraftQueryGrid<Row>.BuildQuery(request, builder => builder.Where("Active", true));
        Assert.Equal(3, query.Page);
        Assert.Equal(25, query.PageSize);
        Assert.Equal(new QuerySort("Name", true), Assert.Single(query.Sort));
        Assert.Equal(2, query.Filter!.Filters.Count);
        FilterGroup search = Assert.Single(query.Filter.Groups);
        Assert.Equal(FilterLogic.Or, search.Logic);
        Assert.Equal(2, search.Filters.Count);
        Assert.All(search.Filters, filter => Assert.Equal(FilterOperator.Contains, filter.Operator));
    }

    private static Page<Row> Page(string name) => new([new Row(1, name, "Blue")], new PageInfo(1, 2, 1));
}
