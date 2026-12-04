using System.Linq.Expressions;
using System.Text.Json;
using Craft.Repositories.Tests;

namespace Craft.QuerySpec.Tests;

public sealed class BuilderTests
{
    [Fact]
    public void Build_RoundTripsTypedFiltersGroupsOrderingAndPaging()
    {
        IQueryBuilder<PolicyTests.Row> builder = new QueryBuilder<PolicyTests.Row>();
        QueryRequest request = builder
            .Where(row => row.Id, new[] { 1, 2 }, FilterOperator.In)
            .Group(FilterLogic.Or, group => group
                .Where(row => row.Name, "alpha")
                .Group(FilterLogic.And, child => child.Where("Age", 18, FilterOperator.GreaterThanOrEqual)))
            .OrderBy(row => row.Name)
            .OrderBy("Id", true)
            .SetPage(2, 1)
            .WithDetails()
            .Build();
        QueryRequest copy = JsonSerializer.Deserialize<QueryRequest>(JsonSerializer.Serialize(request))!;
        QueryPolicy<PolicyTests.Row> policy = new QueryPolicy<PolicyTests.Row>()
            .Allow("Id", row => row.Id, true, FilterOperator.In)
            .Allow("Name", row => row.Name, true, FilterOperator.Equal)
            .Allow("Age", row => row.Age, false, FilterOperator.GreaterThanOrEqual);
        Query<PolicyTests.Row> query = policy.Build(copy).Value;
        PolicyTests.Row[] rows = [new(1, "alpha"), new(2, "beta", 20), new(3, "alpha")];

        Assert.Equal([1, 2], query.ApplyOrdering(query.ApplyFilters(rows.AsQueryable()), row => row.Id).Select(row => row.Id));
        Assert.Equal(2, copy.Page);
        Assert.Equal(1, copy.PageSize);
        Assert.True(query.IncludeDetails);
    }

    [Fact]
    public void Build_SnapshotsValuesChildrenSearchAndSortBeforeReuse()
    {
        int[] ids = [1, 2];
        IFilterGroupBuilder<Product>? captured = null;
        IQueryBuilder<Product> builder = new QueryBuilder<Product>()
            .Where("id", ids, FilterOperator.In)
            .Group(FilterLogic.And, group =>
            {
                captured = group;
                group.Where("name", "a");
            })
            .Search(row => row.Name, "a%")
            .Search("name", "b%")
            .Search("name", "%z", 2)
            .OrderBy(row => (object)row.Id)
            .SetPage(3, 10)
            .WithDetails();
        QueryRequest snapshot = builder.Build();
        string json = JsonSerializer.Serialize(snapshot);
        ids[0] = 99;
        captured!.Clear();
        builder.Where("name", "new").Search("name", "c%").OrderBy("other").WithDetails(false);
        builder.Clear();

        Assert.Equal(json, JsonSerializer.Serialize(snapshot));
        Assert.Equal(3, snapshot.Filter!.Groups.Count);
        Assert.Equal(2, snapshot.Filter.Groups[1].Filters.Count);
        Assert.Equal(FilterLogic.Or, snapshot.Filter.Groups[1].Logic);
        QueryRequest cleared = builder.Build();
        Assert.Empty(cleared.Filter!.Filters);
        Assert.Empty(cleared.Filter.Groups);
        Assert.Empty(cleared.Sort);
        Assert.Equal(1, cleared.Page);
        Assert.Equal(20, cleared.PageSize);
        Assert.False(cleared.IncludeDetails);
        Assert.Throws<NotSupportedException>(() => ((IList<QuerySort>)snapshot.Sort).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<QueryFilter>)snapshot.Filter.Groups[1].Filters).Clear());
    }

    [Fact]
    public void Selectors_RequireParameterRootedPathsAndPreserveCase()
    {
        QueryRequest request = new QueryBuilder<Product>().Where(row => row.Name.Length, 3).Build();
        Assert.Equal("Name.Length", Assert.Single(request.Filter!.Filters).Field);
        IQueryBuilder<Product> builder = new QueryBuilder<Product>();
        Assert.Throws<ArgumentNullException>(() => builder.Where<int>(null!, 1));
        Assert.Throws<ArgumentException>(() => builder.Where(row => row.Id + 1, 1));
        Assert.Throws<ArgumentException>(() => builder.Where(row => row, null));
        Assert.Throws<ArgumentException>(() => builder.Where(row => DateTime.Today, null));
        Assert.Throws<ArgumentException>(() => builder.Where(row => -row.Id, 1));
        Assert.Throws<ArgumentException>(() => builder.Where(row => (decimal)row.Id, 1));
        Product other = new();
        Assert.Throws<ArgumentException>(() => builder.Where(row => other.Name, "a"));
        Assert.Throws<ArgumentException>(() => builder.Search(row => row.Name.ToLower(), "a"));
    }

    [Fact]
    public void Builders_RejectInvalidArgumentsWithoutChangingState()
    {
        IQueryBuilder<Product> builder = new QueryBuilder<Product>();
        Assert.Throws<ArgumentOutOfRangeException>(() => new FilterGroupBuilder<Product>((FilterLogic)99));
        Assert.Throws<ArgumentException>(() => builder.Where(" ", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Where("id", 1, (FilterOperator)99));
        Assert.Throws<ArgumentNullException>(() => builder.Group(FilterLogic.And, null!));
        Assert.Throws<ArgumentException>(() => builder.Search(" ", "a"));
        Assert.Throws<ArgumentNullException>(() => builder.Search("name", null!));
        Assert.Throws<ArgumentException>(() => builder.Search("name", "a", escapeCharacter: ""));
        Assert.Throws<ArgumentException>(() => builder.Search("name", "a", escapeCharacter: "xx"));
        Assert.Throws<ArgumentException>(() => builder.Search("name", "a", escapeCharacter: "\ud800"));
        Assert.Throws<ArgumentException>(() => builder.Search("name", "a!", escapeCharacter: "!"));
        Assert.Throws<ArgumentException>(() => builder.Search("name", "a\\"));
        Assert.Throws<ArgumentException>(() => builder.OrderBy(" "));
        builder.OrderBy("id");
        Assert.Throws<ArgumentException>(() => builder.OrderBy("id", true));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetPage(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetPage(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetPage(long.MaxValue));
        Assert.Empty(builder.Build().Filter!.Filters);
        Assert.Empty(builder.Build().Filter!.Groups);
        Assert.Single(builder.Build().Sort);
        Assert.Equal(1, builder.Build().Page);
    }
}
