using System.Text;
using Bunit;
using Craft.Blazor.CSS.Export;
using Craft.Blazor.CSS.Http;
using Craft.Core.Pagination;
using Craft.QuerySpec;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using UglyToad.PdfPig;
using Row = Craft.Blazor.CSS.Tests.GridFixture.Record;

namespace Craft.Blazor.CSS.Tests;

public sealed class GridFeatureTests : BunitContext
{
    [Fact]
    public void Conditions_MatchTypedValuesAndPreserveHttpGrouping()
    {
        GridCondition[] conditions =
        [
            new("Count", GridComparison.GreaterThanOrEqual, 10),
            new("Date", GridComparison.LessThan, new DateOnly(2027, 1, 1)),
            new("Active", GridComparison.Equal, false),
            new("Note", GridComparison.IsNull, null)
        ];

        Assert.True(conditions[0].Matches(10));
        Assert.False(conditions[0].Matches(9));
        Assert.True(conditions[1].Matches(new DateOnly(2026, 12, 31)));
        Assert.True(conditions[2].Matches(false));
        Assert.True(conditions[3].Matches(null));

        GridRequest request = new(1, 10, "", [], new Dictionary<string, string>(), [])
        {
            Conditions = conditions,
            MatchAny = true
        };
        QueryRequest query = CraftQueryGrid<Row>.BuildQuery(request, builder => builder.Where("Team", "Blue"));
        Assert.Single(query.Filter!.Filters);
        FilterGroup group = Assert.Single(query.Filter.Groups);
        Assert.Equal(FilterLogic.Or, group.Logic);
        Assert.Equal(FilterOperator.GreaterThanOrEqual, group.Filters[0].Operator);
        Assert.Equal(10, group.Filters[0].Value.GetInt32());
        Assert.False(group.Filters[2].Value.GetBoolean());
        Assert.Equal(FilterOperator.IsNull, group.Filters[3].Operator);
    }

    [Fact]
    public async Task Export_HonorsSelectionAndVisibleFieldsAcrossPages()
    {
        var view = Render<GridFixture>();
        var grid = view.FindComponent<CraftGrid<Row>>().Instance;
        CancellationToken token = Xunit.TestContext.Current.CancellationToken;
        view.Find(".craft-grid-row input").Change(true);
        view.Find("nav button:last-child").Click();
        view.Find(".craft-grid-row input").Change(true);
        view.FindAll(".craft-grid-settings input[type=checkbox]")[1].Change(false);

        GridExport export = await grid.GetExportAsync(ExportScope.Selected, token);
        Assert.Equal(["Name"], export.Headers);
        Assert.Equal(["Alia", "Cora"], export.Rows.Select(row => row[0]));
        Assert.Single((await grid.GetExportAsync(ExportScope.Page, token)).Rows);
        Assert.Equal(3, (await grid.GetExportAsync(ExportScope.All, token)).Rows.Count);
    }

    [Fact]
    public async Task ProviderExport_ReadsEachPageWithoutMovingTheGrid()
    {
        List<long> calls = [];
        Task<Page<Row>> Load(GridRequest request, CancellationToken token)
        {
            calls.Add(request.Page);
            Row[] rows = request.Page == 1 ? [new(1, "A", "Blue"), new(2, "B", "Blue")] : [new(3, "C", "Red")];
            return Task.FromResult(new Page<Row>(rows, new PageInfo(request.Page, 2, 3)));
        }

        var view = Render<GridFixture>(p => p.Add(f => f.Provider, Load));
        var grid = view.FindComponent<CraftGrid<Row>>().Instance;
        CancellationToken token = Xunit.TestContext.Current.CancellationToken;
        GridExport export = await grid.GetExportAsync(ExportScope.All, token);

        Assert.Equal([1L, 1L, 2L], calls);
        Assert.Equal(["A", "B", "C"], export.Rows.Select(row => row[0]));
        Assert.Equal(1, grid.CurrentPage);
        Assert.Equal(2, view.FindAll(".craft-grid-row").Count);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            grid.GetExportAsync(ExportScope.All, new CancellationToken(true)));
    }

    [Fact]
    public void Csv_QuotesUntrustedValuesAndPreservesUnicode()
    {
        GridExport data = new(["Name", "Note"], [["A, \"B\"", "  =1+1"], ["Zoë", "first\nsecond"]]);
        string csv = Encoding.UTF8.GetString(data.ToCsv());
        Assert.Contains("\"A, \"\"B\"\"\",\"'  =1+1\"", csv);
        Assert.Contains("\"Zoë\",\"first\nsecond\"", csv);
    }

    [Fact]
    public void Workbook_IsValidAndTreatsFormulasAsText()
    {
        GridExport data = new(["Name"], [["=2+3"], ["Zoë"]]);
        using MemoryStream stream = new(new GridDocumentWriter().Write(data, ExportFormat.Excel));
        using SpreadsheetDocument workbook = SpreadsheetDocument.Open(stream, false);
        Assert.Empty(new OpenXmlValidator().Validate(workbook, Xunit.TestContext.Current.CancellationToken));
        string sheet = workbook.WorkbookPart!.WorksheetParts.Single().Worksheet!.OuterXml;
        Assert.DoesNotContain("<x:f>", sheet);
        Assert.Contains("=2+3", sheet);
        Assert.Contains("Zoë", sheet);
    }

    [Fact]
    public void Pdf_RepeatsHeadersAndContainsLastRecord()
    {
        GridExport data = new(["Name"], [.. Enumerable.Range(1, 80).Select(i => new[] { $"Record{i}" })]);
        using PdfDocument pdf = PdfDocument.Open(new GridDocumentWriter().Write(data, ExportFormat.Pdf));
        Assert.True(pdf.NumberOfPages > 1);
        Assert.All(pdf.GetPages(Xunit.TestContext.Current.CancellationToken), page => Assert.Contains("Name", page.Text));
        Assert.Contains("Record80", pdf.GetPage(pdf.NumberOfPages, Xunit.TestContext.Current.CancellationToken).Text);
    }
}
