# Craft.Workflow

Use a versioned definition for sequential reviews. Install Craft.Workflow alone for the decision engine.
The showcase at /shell → Application settings → Purchase approval uses this package with simulated users.

```csharp
var policy = new WorkflowDefinition("purchase", 1, "Team", "purchase.submit",
    [new("Team", "team.review", TimeSpan.FromDays(1), "team.delegate"),
     new("Finance", "finance.review"), new("Approved"), new("Rejected")],
    [new("Team", "Approve", "Finance"), new("Finance", "Approve", "Approved"),
     new("Team", "Reject", "Rejected", true), new("Finance", "Reject", "Rejected", true)]);

WorkflowInstance request = WorkflowInstance.Start(policy, requester, lead, clock.GetUtcNow());
WorkflowInstance assigned = request.Delegate(lead, deputy, clock.GetUtcNow(), "On leave");
WorkflowInstance reviewed = assigned.Decide(deputy, "Approve", clock.GetUtcNow(), finance);
WorkflowInstance final = reviewed.Decide(finance, "Approve", clock.GetUtcNow());
```

Each command returns a new snapshot. Persist one revision per command, including submission. Bind the ID to the
business record on the server and authorize that object before showing its history. Load trusted ordered rows with
WorkflowInstance.Restore using the original definition. Keep old versions available until their history retires.

Supply canonical case-sensitive scope and user IDs, UTC time and permission predicates from the server.
Resolve all targets through trusted routing rules. For example, construct the authenticated reviewer with
`new WorkflowActor(scopeId, subjectId, code => grants.Contains(code))` after refreshing scoped grants.
Never bind actors, time, definitions or history from clients. The requester and prior decision makers cannot
review later steps. Every decision consumes a reviewer, including a loop back to an earlier state.
Actions in a state share the state permission. Rejection routes can require a reason.

A deadline makes a review eligible for one reassignment. Delegation preserves the deadline.
Only a trusted worker should call Escalate. A late decision can still win until an escalation commits.
A terminal state has no reviewer. Define a new workflow for resubmission. Protect audit data and limit user-entered
reasons per your retention policy. For persistence, notifications and deadline processing see Craft.Workflow.Jobs.
