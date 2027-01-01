using Craft.Blazor.Application;
using Craft.FeatureManagement;
using Microsoft.Extensions.Configuration;

namespace CraftWorkspace;

public sealed record FeatureLimit(string Code, int? Percentage, long Revision);

public sealed record SetFeatureLimit(FeatureLimit Value) : WorkspaceChange;

public sealed record OrderFlag(string Label, FeatureLimit Limit, FeatureDecision Decision);

public sealed record OrderFeatures(OrderFlag Create, OrderFlag Batch)
{
    public const string Creation = "orders.create";
    public const string Completion = "orders.batch";

    public bool Accepts(FeatureLimit change)
        => change.Percentage is not (< 0 or > 100) && change.Code switch
        {
            Creation => change.Revision == Create.Limit.Revision,
            Completion => change.Revision == Batch.Limit.Revision,
            _ => false
        };

    public static OrderFeatures Resolve(IConfiguration configuration, string scope, string account,
        bool authorized, IReadOnlyList<FeatureLimit> limits)
    {
        IConfigurationSection section = configuration.GetSection("Workspace:Features");
        var catalog = new FeatureCatalog([Read(Creation), Read(Completion)]);
        var subject = new FeatureSubject(scope, account, configuration["Workspace:Plan"]);
        return new(Decide(Creation, "Create work orders"), Decide(Completion, "Complete in bulk"));

        FeatureRule Read(string code)
        {
            IConfigurationSection rule = section.GetSection(code);
            return new(code, rule.GetValue("Enabled", true), rule.GetValue("Percentage", 100),
                Values(rule, "Plans"), Values(rule, "Scopes"));
        }

        OrderFlag Decide(string code, string label)
        {
            FeatureLimit limit = limits.SingleOrDefault(item => item.Code == code) ?? new FeatureLimit(code, null, 0);
            FeatureDecision decision = catalog.Evaluate(code, subject, authorized, limit.Percentage);
            return new(label, limit, decision);
        }
    }

    private static string[]? Values(IConfigurationSection rule, string key)
    {
        IConfigurationSection? section = rule.GetChildren().FirstOrDefault(child =>
            child.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (section is null)
            return null;

        return section.Get<string[]>() ?? [];
    }
}
