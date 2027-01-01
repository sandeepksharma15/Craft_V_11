namespace Craft.Workflow;

public sealed record WorkflowActor(string Scope, string Id, Func<string, bool> Can);

/// <summary>A state without a reviewer permission is terminal.</summary>
public sealed record WorkflowState(string Name, string? Permission = null, TimeSpan? Deadline = null,
    string? DelegationPermission = null);

public sealed record WorkflowTransition(string From, string Action, string To, bool RequiresReason = false);

public sealed class WorkflowDefinition
{
    #region Fields

    private readonly Dictionary<string, WorkflowState> _states = [];
    private readonly Dictionary<(string, string), WorkflowTransition> _routes = [];

    #endregion

    #region Constructors

    public WorkflowDefinition(string name, int version, string initial, string submitPermission,
        IEnumerable<WorkflowState> states, IEnumerable<WorkflowTransition> transitions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(submitPermission);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        Name = name;
        Version = version;
        Initial = initial;
        SubmitPermission = submitPermission;

        foreach (WorkflowState state in states)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(state.Name);
            if (state.Permission is not null)
                ArgumentException.ThrowIfNullOrWhiteSpace(state.Permission);
            if (state.DelegationPermission is not null)
                ArgumentException.ThrowIfNullOrWhiteSpace(state.DelegationPermission);
            if (state.Deadline <= TimeSpan.Zero ||
                (state.Permission is null && (state.Deadline.HasValue || state.DelegationPermission is not null)))
                throw new ArgumentException("Only review states support delegation and positive deadlines.", nameof(states));

            _states.Add(state.Name, state);
        }

        if (!_states.TryGetValue(initial, out WorkflowState? first) || first.Permission is null)
            throw new ArgumentException("Start with a review state.", nameof(initial));

        foreach (WorkflowTransition route in transitions)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(route.Action);
            if (!_states.TryGetValue(route.From, out WorkflowState? from) || from.Permission is null ||
                !_states.ContainsKey(route.To) || route.Action is "Submit" or "Delegate" or "Escalate")
                throw new ArgumentException("Invalid workflow route or reserved action.", nameof(transitions));

            _routes.Add((route.From, route.Action), route);
        }

        HashSet<string> reachable = [initial];
        HashSet<string> finishing = _states.Values.Where(s => s.Permission is null).Select(s => s.Name).ToHashSet();
        int previous;
        do
        {
            previous = reachable.Count + finishing.Count;
            foreach (WorkflowTransition route in _routes.Values)
            {
                if (reachable.Contains(route.From))
                    reachable.Add(route.To);
                if (finishing.Contains(route.To))
                    finishing.Add(route.From);
            }
        } while (previous != reachable.Count + finishing.Count);

        if (reachable.Count != _states.Count || finishing.Count != _states.Count)
            throw new ArgumentException("Every state must be reachable and lead to a terminal state.", nameof(states));
    }

    #endregion

    #region Properties

    public string Name { get; }
    public int Version { get; }
    public string Initial { get; }
    public string SubmitPermission { get; }

    #endregion

    internal WorkflowState State(string name) => _states[name];

    internal WorkflowTransition Route(string state, string action)
        => _routes.TryGetValue((state, action), out WorkflowTransition? route)
            ? route : throw new InvalidOperationException("Action unavailable in the current state.");
}
