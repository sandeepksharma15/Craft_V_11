namespace Craft.Blazor.CSS;

public enum SchedulerView { Day, Week, Month }

public enum AppointmentRepeat { Once, Daily, Weekly }

public sealed record CraftResource(string Id, string Name, TimeZoneInfo Zone, TimeOnly Opens, TimeOnly Closes,
    IReadOnlySet<DayOfWeek> WorkingDays, IReadOnlySet<DateOnly> Holidays)
{
    public bool Works(DateOnly date) => WorkingDays.Contains(date.DayOfWeek) && !Holidays.Contains(date);
}

public sealed record CraftAppointment(string Id, string Title, string ResourceId, DateTimeOffset Start,
    DateTimeOffset End, string? SeriesId = null)
{
    public DateTime LocalStart(CraftResource resource) => TimeZoneInfo.ConvertTime(Start, resource.Zone).DateTime;
    public DateTime LocalEnd(CraftResource resource) => TimeZoneInfo.ConvertTime(End, resource.Zone).DateTime;
}

/// <summary>Expand a local request into independently editable occurrences or reject the entire change.</summary>
public static class CraftAvailability
{
    public static IReadOnlyList<CraftAppointment> Book(CraftResource resource, IEnumerable<CraftAppointment> existing,
        string title, DateOnly date, TimeOnly start, TimeOnly end, AppointmentRepeat repeat = AppointmentRepeat.Once,
        int count = 1, CraftAppointment? replacing = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource.Id);

        if (start >= end)
            throw new ArgumentException("End time must follow start time.");

        if (start < resource.Opens || end > resource.Closes)
            throw new ArgumentException("Choose a time within working hours.");

        if (!Enum.IsDefined(repeat) || count is < 1 or > 52 || (repeat == AppointmentRepeat.Once && count != 1)
            || (replacing is not null && count != 1))
            throw new ArgumentException("Choose one occurrence for edits and up to 52 for new bookings.");

        CraftAppointment[] occupied = [.. existing.Where(item => item.ResourceId == resource.Id && item.Id != replacing?.Id)];
        List<CraftAppointment> result = [];
        string? series = count > 1 ? Guid.NewGuid().ToString("N") : replacing?.SeriesId;

        for (int index = 0; index < count; index++)
        {
            DateOnly day = date.AddDays(index * (repeat == AppointmentRepeat.Weekly ? 7 : 1));
            if (!resource.Works(day))
                throw new ArgumentException($"{day:d} is a holiday or non-working day.");

            DateTimeOffset from = Resolve(day.ToDateTime(start), resource.Zone);
            DateTimeOffset until = Resolve(day.ToDateTime(end), resource.Zone);
            if (occupied.Any(item => item.Start < until && from < item.End))
                throw new ArgumentException($"Another booking overlaps on {day:d}.");

            result.Add(new(replacing?.Id ?? Guid.NewGuid().ToString("N"), title.Trim(), resource.Id, from, until, series));
        }

        return result;
    }

    private static DateTimeOffset Resolve(DateTime local, TimeZoneInfo zone)
    {
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            throw new ArgumentException($"Choose an unambiguous time on {local:d} because the clock changes.");

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}

public sealed record TaskDependency(string Before, string After);
