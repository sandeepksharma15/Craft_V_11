namespace Craft.Search.Advanced;

/// <summary>Per-session counters. Records no terms, identities or result content.</summary>
public sealed class SearchAnalytics
{
    private readonly Lock _gate = new();

    public long Queries { get; private set; }
    public long Empty { get; private set; }
    public long Selections { get; private set; }
    public double AverageMilliseconds { get; private set; }

    public void Record(int hits, TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hits);
        lock (_gate)
        {
            Queries++;
            if (hits == 0)
                Empty++;
            AverageMilliseconds += (elapsed.TotalMilliseconds - AverageMilliseconds) / Queries;
        }
    }

    public void Selected()
    {
        lock (_gate)
            Selections++;
    }
}
