# Craft Minimal

Run `dotnet run` with .NET 11 and open the printed address. Start with App.razor,
MinimalChecklist.razor and wwwroot/brand.css. The root page renders on the server.
Only the checklist needs an interactive circuit. Reload to clear its state.

This template references Craft.Blazor.CSS and includes its four Craft dependencies
in CraftPackages. Keep their versions aligned. No account store, workspace, module
generator or developer portal is configured. For routing and generated records
choose Dashboard or Identity. Configure HTTPS and trusted proxy handling before
deployment. The process liveness probe is /health/live.
