namespace Craft.Blazor.CSS;

public sealed record CraftScheduleItem
{
    public CraftScheduleItem(string id, string title, DateOnly start, DateOnly end)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        Id = id;
        Title = title;
        Start = start;
        End = end;
    }

    public string Id { get; }
    public string Title { get; }
    public DateOnly Start { get; }
    public DateOnly End { get; }
    public int Days => End.DayNumber - Start.DayNumber + 1;

    public bool Includes(DateOnly date) => Start <= date && date <= End;
    public bool Overlaps(CraftScheduleItem other) => Start <= other.End && other.Start <= End;
}
