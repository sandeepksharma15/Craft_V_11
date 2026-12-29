using Bunit;

namespace Craft.Blazor.CSS.Tests;

public sealed class EnterpriseTests : BunitContext
{
    [Fact]
    public void InvalidDraft_ShowsLinkedError_ThenReviewsBeforeSaving()
    {
        var view = Render<EditorFixture>();
        view.Find("form").Submit();
        var input = view.Find("input");
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Contains(view.Find(".craft-error").Id!, input.GetAttribute("aria-describedby"));
        Assert.Equal(input.Id, view.Find("label").GetAttribute("for"));
        input.Change("Ada");
        view.Find("form").Submit();
        Assert.Contains("Reviewing Ada", view.Markup);
        Assert.Equal(0, view.Instance.Saves);
        view.Find("form").Submit();
        Assert.Equal(1, view.Instance.Saves);
    }

    [Fact]
    public void FailedSave_PreservesReviewAndAllowsRetry()
    {
        var view = Render<EditorFixture>();
        view.Find("input").Change("Ada");
        view.Find("form").Submit();
        view.Instance.Fail = true;
        view.Find("form").Submit();
        Assert.Contains("operation failed", view.Find("[role=alert]").TextContent);
        Assert.DoesNotContain("Internal details", view.Markup);
        view.Instance.Fail = false;
        view.Find("form").Submit();
        Assert.Equal(1, view.Instance.Saves);
        Assert.Empty(view.FindAll("[role=alert]"));
    }

    [Fact]
    public void Delete_RequiresExplicitConfirmation()
    {
        var view = Render<EditorFixture>();
        void Click(string label) => view.FindAll("button").Single(b => b.TextContent == label).Click();
        Click("Delete");
        Click("Back");
        Click("Cancel");
        Assert.Equal(1, view.Instance.Cancels);
        Assert.Equal(0, view.Instance.Deletes);
        Click("Delete");
        Click("Confirm deletion");
        Assert.Equal(1, view.Instance.Deletes);
    }

    [Fact]
    public void Page_PreservesTitleWhileSwitchingFromEmptyToReady()
    {
        var view = Render<CraftPage>(p => p.Add(c => c.Title, "Records")
            .Add(c => c.State, Craft.Blazor.Components.ViewState.Empty)
            .Add(c => c.EmptyContent, "No records").AddChildContent("Results"));
        Assert.Equal("Records", view.Find("h1").TextContent);
        Assert.Contains("No records", view.Markup);
        Assert.DoesNotContain("Results", view.Markup);
        view.Render(p => p.Add(c => c.State, Craft.Blazor.Components.ViewState.Ready));
        Assert.Contains("Results", view.Markup);
    }
}
