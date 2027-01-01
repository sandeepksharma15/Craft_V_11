namespace Craft.Workflow;

public enum WorkflowEvent { Submission, Decision, Delegation, Escalation }

public sealed record WorkflowEntry(string Scope, Guid Id, string Definition, int Version, int Revision,
    WorkflowEvent Kind, string Action, string? Actor, string State, string? Assignee,
    DateTimeOffset At, DateTimeOffset? Due, string? Reason);

/// <summary>Immutable aggregate. Resolve actors and routing targets from trusted server data on each command.</summary>
public sealed class WorkflowInstance
{
    #region Fields

    private readonly WorkflowDefinition _definition;

    #endregion

    #region Constructors

    private WorkflowInstance(WorkflowDefinition definition, WorkflowEntry[] history)
    {
        _definition = definition;
        History = Array.AsReadOnly(history);
    }

    #endregion

    #region Properties

    public IReadOnlyList<WorkflowEntry> History { get; }
    public WorkflowEntry Current => History[^1];
    public string Requester => History[0].Actor!;
    public bool Completed => Current.Assignee is null;

    #endregion

    #region Methods

    public static WorkflowInstance Start(WorkflowDefinition definition, WorkflowActor requester,
        WorkflowActor reviewer, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requester.Scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(requester.Id);
        if (!requester.Can(definition.SubmitPermission))
            throw new UnauthorizedAccessException();

        WorkflowState first = definition.State(definition.Initial);
        CheckReviewer(reviewer, requester.Scope, first, [requester.Id]);
        WorkflowEntry entry = new(requester.Scope, Guid.NewGuid(), definition.Name, definition.Version, 1,
            WorkflowEvent.Submission, "Submit", requester.Id, first.Name, reviewer.Id, now, now + first.Deadline, null);
        return new(definition, [entry]);
    }

    /// <summary>Load ordered, trusted storage rows only. Never accept client history.</summary>
    public static WorkflowInstance Restore(WorkflowDefinition definition, IEnumerable<WorkflowEntry> entries)
    {
        WorkflowEntry[] rows = entries.ToArray();
        if (rows.Length == 0 || rows[0].Kind != WorkflowEvent.Submission || rows[0].State != definition.Initial ||
            rows.Where((row, index) => row.Id != rows[0].Id || row.Scope != rows[0].Scope ||
                row.Definition != definition.Name || row.Version != definition.Version || row.Revision != index + 1 ||
                (definition.State(row.State).Permission is null) != (row.Assignee is null)).Any())
            throw new InvalidOperationException("Incomplete or mismatched workflow history.");

        return new(definition, rows);
    }

    public WorkflowInstance Decide(WorkflowActor actor, string action, DateTimeOffset now,
        WorkflowActor? next = null, string? reason = null)
    {
        Authorize(actor);
        WorkflowTransition route = _definition.Route(Current.State, action);
        if (route.RequiresReason)
            ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        WorkflowState destination = _definition.State(route.To);
        if (destination.Permission is not null)
            CheckReviewer(next, Current.Scope, destination, PreviousReviewers().Append(actor.Id));
        else if (next is not null)
            throw new ArgumentException("Terminal states cannot be assigned.", nameof(next));

        return Append(WorkflowEvent.Decision, action, actor.Id, destination.Name, next?.Id, now,
            now + destination.Deadline, reason);
    }

    public WorkflowInstance Delegate(WorkflowActor actor, WorkflowActor target, DateTimeOffset now, string reason)
    {
        Authorize(actor);
        WorkflowState state = _definition.State(Current.State);
        if (state.DelegationPermission is null || !actor.Can(state.DelegationPermission))
            throw new UnauthorizedAccessException();

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        CheckReviewer(target, Current.Scope, state, PreviousReviewers().Append(actor.Id));
        return Append(WorkflowEvent.Delegation, "Delegate", actor.Id, Current.State, target.Id, now, Current.Due, reason);
    }

    public WorkflowInstance Escalate(WorkflowActor target, DateTimeOffset now)
    {
        if (Current.Due is null || now < Current.Due)
            throw new InvalidOperationException("No escalation is due.");

        CheckReviewer(target, Current.Scope, _definition.State(Current.State), PreviousReviewers().Append(Current.Assignee!));
        return Append(WorkflowEvent.Escalation, "Escalate", null, Current.State, target.Id, now, null, "Deadline reached");
    }

    private void Authorize(WorkflowActor actor)
    {
        if (Completed || actor.Scope != Current.Scope || actor.Id != Current.Assignee ||
            !actor.Can(_definition.State(Current.State).Permission!))
            throw new UnauthorizedAccessException();
    }

    private IEnumerable<string> PreviousReviewers()
        => History.Where(e => e.Kind is WorkflowEvent.Submission or WorkflowEvent.Decision).Select(e => e.Actor!);

    private static void CheckReviewer(WorkflowActor? reviewer, string scope, WorkflowState state, IEnumerable<string> excluded)
    {
        if (reviewer is null || string.IsNullOrWhiteSpace(reviewer.Id) || reviewer.Scope != scope ||
            excluded.Contains(reviewer.Id) || !reviewer.Can(state.Permission!))
            throw new UnauthorizedAccessException();
    }

    private WorkflowInstance Append(WorkflowEvent kind, string action, string? actor, string state,
        string? assignee, DateTimeOffset now, DateTimeOffset? due, string? reason)
    {
        if (now < Current.At)
            throw new ArgumentOutOfRangeException(nameof(now));

        WorkflowEntry entry = new(Current.Scope, Current.Id, Current.Definition, Current.Version,
            checked(Current.Revision + 1), kind, action, actor, state, assignee, now, due, reason);
        return new(_definition, [.. History, entry]);
    }

    #endregion
}
