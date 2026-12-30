using Bunit;

namespace Craft.Blazor.CSS.Tests;

public sealed class PlanningTests : BunitContext
{
    private static readonly DateOnly First = new(2028, 2, 28);
    private static readonly CraftScheduleItem Bridge = new("bridge", "Check bridge", First, First.AddDays(1));
    private static readonly CraftScheduleItem Camp = new("camp", "Check camp", First.AddDays(2), First.AddDays(2));

    [Fact]
    public void Schedule_IncludesBothEndpointsAndLeapDay()
    {
        Assert.Equal(2, Bridge.Days);
        Assert.Equal(1, Camp.Days);
        Assert.True(Bridge.Includes(new DateOnly(2028, 2, 29)));
        Assert.False(Bridge.Overlaps(Camp));
        CraftScheduleItem overlap = new("other", "Other", Bridge.End, Camp.End);
        Assert.True(Bridge.Overlaps(overlap));
        Assert.True(overlap.Overlaps(Camp));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CraftScheduleItem("bad", "Invalid", Camp.Start, First));
    }

    [Fact]
    public void Editor_RejectsOverlapAndAllowsAdjacentDate()
    {
        CraftScheduleItem? saved = null;
        var view = Render<CraftScheduleEditor>(p => p.Add(c => c.InitialDate, Bridge.End)
            .Add(c => c.BlockedRanges, new[] { Bridge })
            .Add(c => c.OnSave, item => saved = item));
        view.Find("input:not([type=date])").Change(" New outing ");
        view.Find("form").Submit();
        Assert.Null(saved);
        Assert.Contains("Check bridge", view.Find("[role=alert]").TextContent);
        view.FindAll("input[type=date]")[1].Change("2028-03-01");
        view.FindAll("input[type=date]")[0].Change("2028-03-01");
        view.Find("form").Submit();
        Assert.NotNull(saved);
        Assert.Equal("New outing", saved.Title);
        Assert.Equal(Camp.Start, saved.Start);
        Assert.Equal(1, saved.Days);
    }

    [Fact]
    public void Editor_ExcludesItselfAndPreservesIdentity()
    {
        CraftScheduleItem? saved = null;
        var view = Render<CraftScheduleEditor>(p => p.Add(c => c.Item, Bridge)
            .Add(c => c.BlockedRanges, new[] { Bridge, Camp }).Add(c => c.OnSave, item => saved = item));
        view.Find("input:not([type=date])").Change("Repaired");
        view.Find("form").Submit();
        Assert.NotNull(saved);
        Assert.Equal(Bridge.Id, saved.Id);
        Assert.Equal("Repaired", saved.Title);
        Assert.Equal("Check bridge", Bridge.Title);
    }

    [Fact]
    public void Timeline_OrdersByDateAndHighlightsSpanningItem()
    {
        CraftScheduleItem? selected = null;
        var view = Render<CraftTimeline>(p => p.Add(c => c.Items, new[] { Camp, Bridge })
            .Add(c => c.SelectedDate, Bridge.End).Add(c => c.OnSelect, item => selected = item));
        Assert.Equal("2028-02-28", view.Find("time").GetAttribute("datetime"));
        Assert.Equal(3, view.FindAll("time").Count);
        view.Find("li[data-active] button").Click();
        Assert.Same(Bridge, selected);
    }

    [Fact]
    public void Kanban_DropAndSelectEnforceLimitsAndPermissions()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        List<KanbanMove<CraftScheduleItem>> moves = [];
        KanbanColumn[] lanes = [new("todo", "To do"), new("busy", "Busy", 1), new("done", "Done")];
        var view = Render<CraftKanban<CraftScheduleItem>>(p => p.Add(c => c.Columns, lanes)
            .Add(c => c.Items, new[] { Bridge, Camp }).Add(c => c.ItemKey, i => i.Id)
            .Add(c => c.ItemText, i => i.Title).Add(c => c.ColumnKey, i => i == Bridge ? "todo" : "busy")
            .Add(c => c.CanMove, (item, key) => item != Camp)
            .Add(c => c.OnMove, move => moves.Add(move)));
        view.Find("[aria-label='Move Check bridge']").Change("busy");
        view.Find(".craft-drag-item").DragStart(new());
        view.FindAll(".craft-drop-zone__target")[1].Drop(new());
        view.Find("[aria-label='Move Check camp']").Change("done");
        Assert.Empty(moves);
        view.Find(".craft-drag-item").DragStart(new());
        view.FindAll(".craft-drop-zone__target")[2].Drop(new());
        Assert.Equal(new KanbanMove<CraftScheduleItem>(Bridge, "todo", "done"), Assert.Single(moves));
        view.FindAll(".craft-drop-zone__target")[2].Drop(new());
        Assert.Single(moves);
    }
}
