namespace Craft.Outbox;

/// <summary>Persisted event envelope. The publisher routes by the stable event name, never a CLR type name from storage.</summary>
public sealed record OutboxMessage(Guid EventId, string EventType, DateTime OccurredOnUtc, string Payload)
{
    /// <summary>One-based delivery claim, including retries after abandoned claims.</summary>
    public int Attempt { get; init; } = 1;
}

public sealed record OutboxDispatchResult(int Published, int Retried, int DeadLettered, int LeaseLost);

public sealed record OutboxDeadLetter(Guid EventId, string EventType, int Attempts, DateTime DeadLetteredOnUtc);
