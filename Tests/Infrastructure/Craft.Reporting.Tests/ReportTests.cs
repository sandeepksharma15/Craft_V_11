using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using UglyToad.PdfPig;

namespace Craft.Reporting.Tests;

public sealed class ReportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed record Sale(string Team, decimal Amount);

    private readonly ReportDefinition<Sale> _sales = new("Sales",
        [new("Team", item => item.Team), new("Amount", item => item.Amount, "N2")],
        [new("Lines", ReportAggregate.Count), new("Sales", ReportAggregate.Sum, item => item.Amount),
         new("Average", ReportAggregate.Average, item => item.Amount),
         new("Low", ReportAggregate.Minimum, item => item.Amount),
         new("High", ReportAggregate.Maximum, item => item.Amount)]);

    [Fact]
    public void GroupTotalsAndGrandTotalsUseOnlyMatchingRecords()
    {
        ReportDocument report = _sales.Run([new("A", 1), new("B", 9), new("A", 5), new("B", -4)],
            item => item.Amount > 0, item => item.Team, CultureInfo.GetCultureInfo("fr-FR"), cancellationToken: Token);
        Assert.Equal(3, report.RecordCount);
        Assert.Equal("1,00", report.Rows[1].Cells[1].Text);
        Assert.Equal(["A", "B"], report.Rows.Where(row => row.Kind == ReportRowKind.Group).Select(row => row.Cells[0].Text));
        Assert.Equal(new decimal?[] { 2, 6, 3, 1, 5, 1, 9, 9, 9, 9 },
            report.Rows.Where(row => row.Kind == ReportRowKind.Summary).Select(row => row.Cells[1].Number));
        Assert.Equal(new decimal?[] { 3, 15, 5, 1, 9 },
            report.Rows.Where(row => row.Kind == ReportRowKind.Total).Select(row => row.Cells[1].Number));
    }

    [Fact]
    public void EmptyReportHasNoInventedAverageOrExtrema()
    {
        ReportDocument report = _sales.Run([], cancellationToken: Token);
        Assert.Equal(new decimal?[] { 0, 0, null, null, null }, report.Rows.Select(row => row.Cells[1].Number));
    }

    [Fact]
    public void LimitAndCancellationNeverProducePartialTotals()
    {
        Assert.Throws<InvalidOperationException>(() => _sales.Run([new("A", 1), new("A", 2)], maxRecords: 1, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => _sales.Run([], cancellationToken: new CancellationToken(true)));
        Assert.Throws<ArgumentException>(() => new ReportDefinition<Sale>("Missing columns", []));
    }

    [Fact]
    public void ExcelHasLiteralTextAndNumericAmounts()
    {
        ReportDocument report = _sales.Run([new("=1+1", 12.5m)], culture: CultureInfo.GetCultureInfo("fr-FR"), cancellationToken: Token);
        using var stream = new MemoryStream(new ReportWriter().Write(report, ReportFormat.Excel, Token).Content);
        using SpreadsheetDocument workbook = SpreadsheetDocument.Open(stream, false);
        Assert.Empty(new OpenXmlValidator().Validate(workbook, TestContext.Current.CancellationToken));
        Worksheet sheet = workbook.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        Assert.Empty(sheet.Descendants<CellFormula>());
        Assert.Contains(sheet.Descendants<Cell>(), cell => cell.InlineString?.InnerText == "=1+1");
        Assert.Contains(sheet.Descendants<Cell>(), cell => cell.CellValue?.Text == "12.5");
    }

    [Fact]
    public void PrintLayoutEncodesGroupNamesAndCells()
    {
        ReportDocument report = _sales.Run([new("<script>", 9)], groupBy: item => item.Team, cancellationToken: Token);
        string html = Encoding.UTF8.GetString(new ReportWriter().Write(report, ReportFormat.Html, Token).Content);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("@media print", html);
    }

    [Fact]
    public void LongSubjectsWidenExcelColumnsAndWrapBetweenWordsInPdf()
    {
        string subject = new string('A', 45) + " scanner";
        ReportDocument report = _sales.Run([new(subject, 10)], cancellationToken: Token);
        var writer = new ReportWriter();
        using var stream = new MemoryStream(writer.Write(report, ReportFormat.Excel, Token).Content);
        using SpreadsheetDocument book = SpreadsheetDocument.Open(stream, false);
        Column first = book.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Column>().First();
        Assert.Equal(52d, first.Width!.Value);

        using PdfDocument pdf = PdfDocument.Open(writer.Write(report, ReportFormat.Pdf, Token).Content);
        Assert.Contains(pdf.GetPage(1, Token).GetWords(), word => word.Text == "scanner");
    }

    [Fact]
    public void PdfRepeatsTitleAndIncludesGrandTotals()
    {
        ReportDocument report = _sales.Run(Enumerable.Range(1, 80).Select(index => new Sale("A", index)), cancellationToken: Token);
        using PdfDocument pdf = PdfDocument.Open(new ReportWriter().Write(report, ReportFormat.Pdf, Token).Content);
        Assert.True(pdf.NumberOfPages > 1);
        Assert.All(pdf.GetPages(TestContext.Current.CancellationToken), page => Assert.Contains("Sales", page.Text));
        Assert.Contains("3240", pdf.GetPage(pdf.NumberOfPages, TestContext.Current.CancellationToken).Text);
    }
}
