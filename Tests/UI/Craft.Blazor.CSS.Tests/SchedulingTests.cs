using Bunit;

namespace Craft.Blazor.CSS.Tests;

public sealed class SchedulingTests : BunitContext
{
    private static readonly DateOnly Friday = new(2026, 3, 6);
    private static readonly CraftResource Crew = new("crew", "Crew", TimeZoneInfo.FindSystemTimeZoneById("America/New_York"),
        new(8, 0), new(17, 0), Enum.GetValues<DayOfWeek>().ToHashSet(), new HashSet<DateOnly> { Friday.AddDays(10) });

    [Fact]
    public void WeeklySeries_KeepsLocalTimeAcrossClockChange()
    {
        IReadOnlyList<CraftAppointment> items = CraftAvailability.Book(Crew, [], "Survey", Friday, new(9, 0), new(10, 0),
            AppointmentRepeat.Weekly, 2);

        Assert.Equal(2, items.Count);
        Assert.Equal(14, items[0].Start.UtcDateTime.Hour);
        Assert.Equal(13, items[1].Start.UtcDateTime.Hour);
        Assert.Equal(9, items[1].LocalStart(Crew).Hour);
        Assert.NotNull(items[0].SeriesId);
        Assert.Equal(items[0].SeriesId, items[1].SeriesId);
        Assert.NotEqual(items[0].Id, items[1].Id);
    }

    [Theory]
    [InlineData(3, 8, 2)]
    [InlineData(11, 1, 1)]
    public void ClockChange_RejectsMissingOrAmbiguousTime(int month, int day, int hour)
    {
        CraftResource night = Crew with { Opens = TimeOnly.MinValue };
        Assert.Throws<ArgumentException>(() => CraftAvailability.Book(night, [], "Night", new(2026, month, day),
            new(hour, 30), new(4, 0)));
    }

    [Fact]
    public void Series_RejectsLaterConflictsAndHolidays()
    {
        IReadOnlyList<CraftAppointment> items = CraftAvailability.Book(Crew, [], "Existing", Friday.AddDays(1), new(9, 0), new(10, 0));

        Assert.Throws<ArgumentException>(() => CraftAvailability.Book(Crew, items, "Survey", Friday, new(9, 30), new(11, 0),
            AppointmentRepeat.Daily, 2));
        Assert.Throws<ArgumentException>(() => CraftAvailability.Book(Crew, items, "Survey", Friday.AddDays(9), new(9, 0), new(10, 0),
            AppointmentRepeat.Daily, 2));
        Assert.Single(items);
    }

    [Fact]
    public void Booking_AllowsAdjacentAndOtherResourcesAndPreservesEditIdentity()
    {
        IReadOnlyList<CraftAppointment> items = CraftAvailability.Book(Crew, [], "Existing", Friday, new(9, 0), new(10, 0));
        Assert.Single(CraftAvailability.Book(Crew, items, "Next", Friday, new(10, 0), new(11, 0)));
        Assert.Single(CraftAvailability.Book(Crew with { Id = "other" }, items, "Other", Friday, new(9, 0), new(10, 0)));
        CraftAppointment edit = Assert.Single(CraftAvailability.Book(Crew, items, "Edit", Friday, new(9, 0), new(11, 0), replacing: items[0]));
        Assert.Equal(items[0].Id, edit.Id);
        Assert.Throws<ArgumentException>(() => CraftAvailability.Book(Crew, items, "Late", Friday, new(16, 0), new(18, 0)));
    }

    [Fact]
    public void Gantt_ShowsViolationsAndRejectsCycles()
    {
        CraftScheduleItem[] tasks = [new("a", "Survey", Friday, Friday), new("b", "Build", Friday, Friday.AddDays(2))];
        var chart = Render<CraftGantt>(parameters => parameters.Add(item => item.Items, tasks)
            .Add(item => item.Dependencies, [new("a", "b")]));

        Assert.Contains("After Survey", chart.Markup);
        Assert.Single(chart.FindAll(".craft-error"));
        Assert.Throws<ArgumentException>(() => Render<CraftGantt>(parameters => parameters.Add(item => item.Items, tasks)
            .Add(item => item.Dependencies, [new("a", "b"), new("b", "a")])));
    }
}
