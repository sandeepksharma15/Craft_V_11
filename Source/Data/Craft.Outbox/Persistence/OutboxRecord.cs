namespace Craft.Outbox;

internal sealed class OutboxRecord
{
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DateTime OccurredOnUtc { get; set; }
    public string Payload { get; set; } = string.Empty;
    public string Partition { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public DateTime AvailableOnUtc { get; set; }
    public Guid? LeaseToken { get; set; }
    public DateTime? LeaseUntilUtc { get; set; }
    public DateTime? PublishedOnUtc { get; set; }
    public DateTime? DeadLetteredOnUtc { get; set; }
}
