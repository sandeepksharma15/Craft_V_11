using Bunit;
using Craft.Blazor.CSS.Http;
using Craft.QuerySpec;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Blazor.CSS.Tests;

public sealed class AdvancedTests : BunitContext
{
    private sealed class Period
    {
        public DateOnly? Start { get; set; }
        public DateOnly? End { get; set; }
    }

    [Fact]
    public void Range_IncludesBothEndsAndExcludesNull()
    {
        GridCondition range = new("Capacity", GridComparison.Between, 10) { UpperBound = 14 };
        Assert.True(range.Matches(10));
        Assert.True(range.Matches(14));
        Assert.False(range.Matches(9));
        Assert.False(range.Matches(15));
        Assert.False(range.Matches(null));
    }

    [Fact]
    public void MatchAny_KeepsBothRangeBoundsInOneGroup()
    {
        GridRequest request = new(1, 20, "", [], new Dictionary<string, string>(), [])
        {
            MatchAny = true,
            Conditions =
            [
                new GridCondition("Id", GridComparison.Between, 1) { UpperBound = 3 },
                new GridCondition("Team", GridComparison.Equal, "Red")
            ]
        };

        QueryRequest query = CraftQueryGrid<GridFixture.Record>.BuildQuery(request);
        FilterGroup alternatives = Assert.Single(query.Filter!.Groups);
        Assert.Equal(FilterLogic.Or, alternatives.Logic);
        Assert.Equal("Team", Assert.Single(alternatives.Filters).Field);
        FilterGroup range = Assert.Single(alternatives.Groups);
        Assert.Equal(FilterLogic.And, range.Logic);
        Assert.Collection(range.Filters, lower =>
        {
            Assert.Equal(FilterOperator.GreaterThanOrEqual, lower.Operator);
            Assert.Equal(1, lower.Value.GetInt32());
        }, upper =>
        {
            Assert.Equal(FilterOperator.LessThanOrEqual, upper.Operator);
            Assert.Equal(3, upper.Value.GetInt32());
        });
    }

    [Fact]
    public async Task Picker_PreventsIncompleteAndReversedPeriods()
    {
        Period period = new();
        EditContext context = new(period);
        var view = Render<CraftDateRangePicker>(p => p
            .AddCascadingValue(context)
            .Add(c => c.Label, "Availability")
            .Add(c => c.Required, true)
            .Add(c => c.StartExpression, () => period.Start)
            .Add(c => c.EndExpression, () => period.End));

        Assert.False(await view.InvokeAsync(async () => await context.ValidateAsync()));
        Assert.Contains("Choose both dates", view.Markup);
        period.Start = new DateOnly(2027, 1, 2);
        period.End = period.Start.Value.AddDays(-1);
        view.Render(p => p.Add(c => c.Start, period.Start).Add(c => c.End, period.End));
        Assert.False(await view.InvokeAsync(async () => await context.ValidateAsync()));
        Assert.Contains("End date must", view.Markup);
        period.End = period.Start;
        view.Render(p => p.Add(c => c.End, period.End));
        Assert.True(await view.InvokeAsync(async () => await context.ValidateAsync()));
        Assert.Empty(view.FindAll("[aria-invalid=true]"));
    }

    [Fact]
    public void Notifications_BoundHistoryAndDismissOnlyTheChosenMessage()
    {
        Services.AddScoped<CraftNotificationService>();
        CraftNotificationService service = Services.GetRequiredService<CraftNotificationService>();
        var host = Render<CraftNotificationHost>();
        for (int i = 1; i <= 6; i++)
            service.Show($"Notice {i}");

        host.WaitForAssertion(() => Assert.Equal(5, host.FindAll("button").Count));
        Assert.DoesNotContain("Notice 1", host.Markup);
        host.Find("[aria-label='Dismiss Notice 4']").Click();
        Assert.DoesNotContain("Notice 4", host.Markup);
        Assert.Equal(4, service.Items.Count);
        using IServiceScope other = Services.CreateScope();
        Assert.Empty(other.ServiceProvider.GetRequiredService<CraftNotificationService>().Items);
        service.Clear();
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("button")));
    }
}
