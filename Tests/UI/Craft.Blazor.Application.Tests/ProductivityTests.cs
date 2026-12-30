using System.ComponentModel.DataAnnotations;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Blazor.Application.Tests;

public sealed class ProductivityTests : BunitContext
{
    public ProductivityTests()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        Services.AddScoped<ApplicationText>();
    }

    [Fact]
    public void AutoFields_OptInOnly_BindsTypedValuesAndNotifiesForm()
    {
        var model = new TestDraft();
        var context = new EditContext(model);
        var fields = Render<AutoFields<TestDraft>>(parameters => parameters.AddCascadingValue(context)
            .Add(component => component.Model, model));

        Assert.DoesNotContain("Secret", fields.Markup);
        Assert.DoesNotContain("Revision", fields.Markup);
        Assert.Equal("Name", fields.Find("label").TextContent.Trim());
        Assert.True(fields.Find("input").HasAttribute("required"));
        fields.Find("input").Input("Repairs");
        fields.Find("input[type=number]").Change("25");
        fields.Find("input[type=checkbox]").Change(true);
        fields.Find("input[type=date]").Change("2027-01-23");
        fields.Find("select").Change("High");

        Assert.Equal("Repairs", model.Title);
        Assert.Equal(25, model.Count);
        Assert.True(model.Active);
        Assert.Equal(new DateOnly(2027, 1, 23), model.Date);
        Assert.Equal("High", model.Priority);
        Assert.True(context.IsModified(context.Field(nameof(TestDraft.Title))));
    }

    [Theory]
    [InlineData("Shift+x")]
    [InlineData("ctrl+x")]
    [InlineData("x")]
    [InlineData("Control+k")]
    [InlineData("Meta+K")]
    [InlineData("Alt+Alt+x")]
    [InlineData("Shift+Alt+X")]
    public void Commands_InvalidOrConflictingShortcut_RejectsRegistration(string shortcut)
    {
        var builder = new ApplicationBuilder();
        builder.AddCommand(new("One", "Alt+Shift+x", data => new SaveAppearance(data.Appearance)));

        Assert.Throws<ArgumentException>(() => builder.AddCommand(
            new("Two", shortcut, data => new SaveAppearance(data.Appearance))));
    }

    [Fact]
    public void Commands_CurrentPermissions_FilterCommandsAndCreateChanges()
    {
        WorkspaceMenu menu = new ApplicationBuilder().AddCommand(
            new("Dark", "Alt+d", data => new SaveAppearance(data.Appearance with { Dark = true }), "change")).Build();
        var data = new WorkspaceSnapshot(new WorkspaceSettings("Test"), new Appearance(), [], []);

        Assert.Empty(menu.Commands(data));
        WorkspaceCommand command = Assert.Single(menu.Commands(data with { Permissions = ["change"] }));
        Assert.Equal(new SaveAppearance(new Appearance(Dark: true)), command.Create(data));
    }

    [Fact]
    public void Lookup_BoundsResultsAndPassesSelectedRecord()
    {
        int calls = 0;
        string? selected = null;
        var lookup = Render<EntityLookup<string>>(parameters => parameters
            .Add(component => component.Label, "Find")
            .Add(component => component.Display, value => value)
            .Add(component => component.Selected, value => selected = value)
            .Add(component => component.Search, (term, token) =>
            {
                calls++;
                return Task.FromResult<IReadOnlyList<string>>(Enumerable.Range(1, 11).Select(i => term + i).ToArray());
            }));

        lookup.Find("input").Change("x");
        Assert.Equal(0, calls);
        lookup.Find("input").Change("sample");
        Assert.Equal(10, lookup.FindAll("li").Count);
        lookup.Find("li button").Click();
        Assert.Equal("sample1", selected);
        Assert.Empty(lookup.FindAll("li"));
    }

    [Fact]
    public async Task Lookup_StaleRequest_CannotReplaceLatestMatches()
    {
        var pending = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken firstToken = default;
        var lookup = Render<EntityLookup<string>>(parameters => parameters
            .Add(component => component.Label, "Find")
            .Add(component => component.Display, value => value)
            .Add(component => component.Selected, _ => { })
            .Add(component => component.Search, (term, token) =>
            {
                if (term == "second")
                    return Task.FromResult<IReadOnlyList<string>>(["new match"]);

                firstToken = token;
                return pending.Task;
            }));

        Task first = lookup.Find("input").ChangeAsync(new ChangeEventArgs { Value = "first" });
        lookup.WaitForAssertion(() => Assert.True(firstToken.CanBeCanceled));
        lookup.Find("input").Change("second");
        Assert.True(firstToken.IsCancellationRequested);
        pending.SetResult(["old match"]);
        await first;
        Assert.Equal("new match", lookup.Find("li").TextContent.Trim());
    }

    [Fact]
    public void Confirmation_CancelDoesNotExecute()
    {
        int calls = 0;
        bool cancelled = false;
        var view = Render<ConfirmAction>(parameters => parameters
            .Add(component => component.Prompt, "Complete?")
            .Add(component => component.Confirm, () => calls++)
            .Add(component => component.Cancel, () => cancelled = true));

        view.FindAll("button")[1].Click();
        Assert.True(cancelled);
        Assert.Equal(0, calls);
        view.Find("button").Click();
        Assert.Equal(1, calls);
    }

    private sealed class TestDraft
    {
        public string Secret { get; set; } = "Secret";

        [Editable(false), Display(AutoGenerateField = true)]
        public int Revision { get; set; }

        [Display(AutoGenerateField = true)]
        public int? Count { get; set; }

        [Display(AutoGenerateField = true, Name = "Name", Order = 1), Required]
        public string? Title { get; set; }

        [Display(AutoGenerateField = true)]
        public bool Active { get; set; }

        [Display(AutoGenerateField = true)]
        public DateOnly? Date { get; set; }

        [Display(AutoGenerateField = true), AllowedValues("Low", "High")]
        public string? Priority { get; set; }
    }
}
