using Bunit;
using Microsoft.AspNetCore.Components.Forms;

namespace Craft.Blazor.CSS.Tests;

public sealed class ProductivityTests : BunitContext
{
    [Theory]
    [InlineData("AA-####", "AB1234", "AB-1234")]
    [InlineData("AA-####", "AB-1234", "AB-1234")]
    [InlineData("(###) ***", "123A0X", "(123) A0X")]
    public void Mask_FormatsRawAndFormattedValues(string mask, string value, string expected)
    {
        string? result = null;
        var view = Render<CraftMaskedInput>(p => p.Add(c => c.Label, "Code").Add(c => c.Mask, mask)
            .Add(c => c.ValueChanged, next => result = next));
        view.Find("input").Change(value);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Mask_DoesNotCommitIncompleteInput()
    {
        int commits = 0;
        var view = Render<CraftMaskedInput>(p => p.Add(c => c.Label, "Code").Add(c => c.Mask, "##-##")
            .Add(c => c.ValueChanged, _ => commits++));
        view.Find("input").Change("123");
        Assert.Equal(0, commits);
        Assert.Contains("must match", view.Find("[role=alert]").TextContent);
        view.Find("input").Change("1234");
        Assert.Equal(1, commits);
        Assert.Empty(view.FindAll("[role=alert]"));
    }

    [Fact]
    public void MultiSelect_PreservesFilteredAndLockedChoices()
    {
        int[] selected = [1];
        var view = Render<CraftMultiSelect<int>>(p => p.Add(c => c.Label, "Options")
            .Add(c => c.Items, new[] { 1, 2, 2, 3 })
            .Add(c => c.IsDisabled, item => item == 1)
            .Add(c => c.Value, selected)
            .Add(c => c.ValueChanged, items => selected = items));
        view.Find("input[type=search]").Input("2");
        Assert.Single(view.FindAll("input[type=checkbox]")).Change(true);
        Assert.Equal(new[] { 1, 2 }, selected);
        view.Render(p => p.Add(c => c.Value, selected));
        view.Find("button").Click();
        Assert.Equal(new[] { 1 }, selected);
    }

    [Fact]
    public void RichText_EncodesMarkupAndPreservesFormatting()
    {
        CraftTextRun[] runs = [new("<b>hello</b>", Bold: true, Italic: true)];
        var view = Render<CraftRichText>(p => p.Add(c => c.Value, runs));
        Assert.Equal("<b>hello</b>", view.Find(".craft-run--bold.craft-run--italic").TextContent);
        Assert.Empty(view.FindAll("b"));
    }

    [Fact]
    public void Upload_RejectsOversizeThenCopiesToOwnedStream()
    {
        MemoryStream destination = new();
        int completions = 0;
        var view = Render<CraftFileUpload>(p => p.Add(c => c.Label, "Attachment")
            .Add(c => c.MaxFileSize, 4)
            .Add(c => c.OpenDestination, (_, _) => Task.FromResult<Stream>(destination))
            .Add(c => c.OnUploaded, _ => completions++));
        view.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("large"));
        Assert.Empty(view.FindAll("button"));
        Assert.Contains("4 bytes", view.Find("[role=status]").TextContent);
        view.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("test"));
        view.Find("button").Click();
        view.WaitForAssertion(() => Assert.Equal(1, completions));
        Assert.Equal("test"u8.ToArray(), destination.ToArray());
        Assert.False(destination.CanWrite);
    }

    [Fact]
    public async Task Upload_CancelStopsTransferAndKeepsTheFileForRetry()
    {
        int completions = 0;
        TaskCompletionSource<Stream> destination = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = Render<CraftFileUpload>(p => p.Add(c => c.Label, "Attachment")
            .Add(c => c.OpenDestination, (_, token) => destination.Task.WaitAsync(token))
            .Add(c => c.OnUploaded, _ => completions++));
        view.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("content"));
        Task transfer = view.Find("button").ClickAsync(new());
        view.WaitForAssertion(() => Assert.Equal("Cancel upload", view.Find("button").TextContent));
        view.Find("button").Click();
        await transfer;
        Assert.Equal(0, completions);
        Assert.Equal("Upload cancelled.", view.Find("[role=status]").TextContent);
        Assert.Equal("Upload", view.Find("button").TextContent);
    }

    [Fact]
    public void Upload_RetainsFileOnFailureAndDoesNotExposeException()
    {
        int tries = 0;
        var view = Render<CraftFileUpload>(p => p.Add(c => c.Label, "Attachment")
            .Add(c => c.OpenDestination, (_, _) => ++tries == 1
                ? throw new IOException("Internal path")
                : Task.FromResult(Stream.Null)));
        view.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("test"));
        view.Find("button").Click();
        view.WaitForAssertion(() => Assert.Contains("failed", view.Find("[role=status]").TextContent));
        Assert.DoesNotContain("Internal path", view.Markup);
        view.Find("button").Click();
        view.WaitForAssertion(() => Assert.Contains("Uploaded", view.Find("[role=status]").TextContent));
    }
}
