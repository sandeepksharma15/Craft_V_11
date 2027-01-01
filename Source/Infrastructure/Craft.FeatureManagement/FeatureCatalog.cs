using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Craft.FeatureManagement;

public sealed record FeatureRule(string Code, bool Enabled = true, int Percentage = 100,
    IReadOnlyList<string>? Plans = null, IReadOnlyList<string>? Scopes = null);

public sealed record FeatureSubject(string Scope, string Account, string? Plan = null);

public enum FeatureStatus
{
    Available,
    Forbidden,
    Unknown,
    Disabled,
    ScopeExcluded,
    PlanExcluded,
    InvalidLimit,
    OutsideRollout
}

public sealed record FeatureDecision(FeatureStatus Status, int EffectivePercentage = 0)
{
    public bool Available => Status == FeatureStatus.Available;
}

/// <summary>Immutable policy snapshot. Always supply the current authorization result and trusted subject.</summary>
public sealed class FeatureCatalog
{
    private readonly Dictionary<string, FeatureRule> _rules = new(StringComparer.Ordinal);

    public FeatureCatalog(IEnumerable<FeatureRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        foreach (FeatureRule rule in rules)
        {
            ArgumentNullException.ThrowIfNull(rule);
            ArgumentException.ThrowIfNullOrWhiteSpace(rule.Code);
            if (rule.Percentage is < 0 or > 100)
                throw new ArgumentOutOfRangeException(nameof(rules), "Percentages must be between 0 and 100.");

            _rules.Add(rule.Code, rule with { Plans = Snapshot(rule.Plans), Scopes = Snapshot(rule.Scopes) });
        }
    }

    public FeatureDecision Evaluate(string code, FeatureSubject subject, bool authorized, int? tenantLimit = null)
    {
        if (!authorized || string.IsNullOrWhiteSpace(subject.Scope) || string.IsNullOrWhiteSpace(subject.Account))
            return new(FeatureStatus.Forbidden);

        if (!_rules.TryGetValue(code, out FeatureRule? rule))
            return new(FeatureStatus.Unknown);

        if (!rule.Enabled)
            return new(FeatureStatus.Disabled);

        if (rule.Scopes is not null && !rule.Scopes.Contains(subject.Scope, StringComparer.Ordinal))
            return new(FeatureStatus.ScopeExcluded);

        if (rule.Plans is not null && (subject.Plan is null || !rule.Plans.Contains(subject.Plan, StringComparer.Ordinal)))
            return new(FeatureStatus.PlanExcluded);

        if (tenantLimit is < 0 or > 100)
            return new(FeatureStatus.InvalidLimit);

        int percentage = Math.Min(tenantLimit ?? 100, rule.Percentage);
        bool included = percentage == 100 || percentage > 0 && Bucket(code, subject) < percentage;
        return new(included ? FeatureStatus.Available : FeatureStatus.OutsideRollout, percentage);
    }

    private static string[]? Snapshot(IReadOnlyList<string>? values)
    {
        if (values is null)
            return null;

        string[] copy = values.ToArray();
        foreach (string value in copy)
            ArgumentException.ThrowIfNullOrWhiteSpace(value);

        return copy;
    }

    private static uint Bucket(string code, FeatureSubject subject)
    {
        // Length prefixes preserve tuple boundaries. Plan and percentage changes must not reshuffle accounts.
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data, Encoding.UTF8);
        writer.Write(code);
        writer.Write(subject.Scope);
        writer.Write(subject.Account);
        return BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(data.ToArray())) % 100;
    }
}
