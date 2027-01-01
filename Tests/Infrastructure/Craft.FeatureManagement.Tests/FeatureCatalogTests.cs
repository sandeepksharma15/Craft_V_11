namespace Craft.FeatureManagement.Tests;

public sealed class FeatureCatalogTests
{
    private const string Code = "orders.batch";
    private readonly FeatureSubject _subject = new("tenant:a", "user", "pro");

    [Fact]
    public void AuthorizationAndEntitlementsCannotBeBypassedByTenantOverrides()
    {
        var catalog = new FeatureCatalog([new(Code, Plans: ["pro"], Scopes: ["tenant:a"]), new("off", false)]);
        Assert.True(catalog.Evaluate(Code, _subject, true).Available);
        Assert.Equal(FeatureStatus.Forbidden, catalog.Evaluate(Code, _subject, false, 100).Status);
        Assert.Equal(FeatureStatus.Forbidden, catalog.Evaluate(Code, _subject with { Account = "" }, true).Status);
        Assert.Equal(FeatureStatus.Unknown, catalog.Evaluate("missing", _subject, true).Status);
        Assert.Equal(FeatureStatus.Disabled, catalog.Evaluate("off", _subject, true, 100).Status);
        Assert.Equal(FeatureStatus.ScopeExcluded, catalog.Evaluate(Code, _subject with { Scope = "tenant:b" }, true, 100).Status);
        Assert.Equal(FeatureStatus.PlanExcluded, catalog.Evaluate(Code, _subject with { Plan = null }, true).Status);
        Assert.Equal(FeatureStatus.PlanExcluded, catalog.Evaluate(Code, _subject with { Plan = "basic" }, true, 100).Status);
    }

    [Fact]
    public void CohortsAreStableAndExpandingRolloutsKeepExistingMembers()
    {
        var first = new FeatureCatalog([new(Code, Percentage: 50)]);
        var second = new FeatureCatalog([new(Code, Percentage: 75)]);
        int included = 0;
        int changedScope = 0;
        for (int index = 0; index < 1000; index++)
        {
            FeatureSubject user = _subject with { Account = $"user-{index}" };
            FeatureDecision decision = first.Evaluate(Code, user, true, 100);
            Assert.Equal(50, decision.EffectivePercentage);
            Assert.Equal(decision, second.Evaluate(Code, user with { Plan = "plus" }, true, 50));
            if (decision.Available)
            {
                included++;
                Assert.True(second.Evaluate(Code, user, true).Available);
            }

            if (decision != first.Evaluate(Code, user with { Scope = "tenant:b" }, true))
                changedScope++;
        }

        Assert.InRange(included, 400, 600);
        Assert.InRange(changedScope, 400, 600);
    }

    [Fact]
    public void PolicySnapshotsAreIsolatedAndEmptyAllowlistsDenyAccess()
    {
        string[] plans = ["pro"];
        var catalog = new FeatureCatalog([new(Code, Plans: plans), new("empty", Plans: [])]);
        plans[0] = "basic";
        Assert.True(catalog.Evaluate(Code, _subject, true).Available);
        Assert.False(catalog.Evaluate("empty", _subject, true).Available);
        Assert.False(catalog.Evaluate(Code, _subject, true, 0).Available);
        Assert.Equal(FeatureStatus.InvalidLimit, catalog.Evaluate(Code, _subject, true, -1).Status);
        Assert.Equal(FeatureStatus.InvalidLimit, catalog.Evaluate(Code, _subject, true, 101).Status);
    }

    [Fact]
    public void InvalidDefinitionsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new FeatureCatalog([new(Code), new(Code)]));
        Assert.Throws<ArgumentException>(() => new FeatureCatalog([new(Code, Plans: [" "])]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FeatureCatalog([new(Code, Percentage: 101)]));
    }
}
