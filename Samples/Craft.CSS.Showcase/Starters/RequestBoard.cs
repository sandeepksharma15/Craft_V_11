namespace StarterUI;

public enum StarterKind { Dashboard, Portal, Focus }

public sealed record ServiceRequest(int Number, string Subject, string Team, string Status);

public sealed class RequestBoard
{
    public IReadOnlyList<ServiceRequest> Items { get; private set; } =
    [
        new(104, "Plan the spring workshop", "Training", "Open"),
        new(103, "Review the field guide", "Operations", "In review"),
        new(102, "Book the meeting room", "Facilities", "Complete"),
        new(101, "Replace a radio", "Operations", "Complete")
    ];

    public int Add(string subject, string team)
    {
        int number = Items.Max(item => item.Number) + 1;
        Items = [new ServiceRequest(number, subject.Trim(), team, "Open"), .. Items];
        return number;
    }
}
