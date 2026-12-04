using System.Text.Json;
using Craft.Data;
using Craft.Repositories;
using Craft.Repositories.Tests;
using Microsoft.EntityFrameworkCore;

namespace Craft.QuerySpec.Tests;

public sealed class LikeTests
{
    [Theory]
    [InlineData("a%", null, FilterOperator.Like, "alpha|alps|a_b|a%b")]
    [InlineData("a_p%", null, FilterOperator.Like, "alpha|alps")]
    [InlineData("a!_b", "!", FilterOperator.Like, "a_b")]
    [InlineData("a!%b", "!", FilterOperator.Like, "a%b")]
    [InlineData("a!!b", "!", FilterOperator.Like, "")]
    [InlineData("a!!", "!", FilterOperator.Like, "")]
    [InlineData("!!", "!", FilterOperator.Like, "")]
    [InlineData("a\\_b", null, FilterOperator.Like, "a_b")]
    [InlineData("", null, FilterOperator.Like, "")]
    [InlineData("a%", null, FilterOperator.NotLike, "beta")]
    [InlineData("a!_b", "!", FilterOperator.NotLike, "alpha|alps|a%b|beta")]
    [InlineData("%' OR 1=1 --", null, FilterOperator.Like, "")]
    public async Task Like_ExecutesWildcardsEscapingAndNegationInDatabase(string pattern, string? escape,
        FilterOperator operation, string expected)
    {
        using Fixture fixture = new();
        await using ShopContext db = fixture.Open();
        db.Products.AddRange("alpha|alps|a_b|a%b|beta"
            .Split('|').Select(name => new Product { Name = name }));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        QueryRequest request = new()
        {
            Filter = new FilterGroup
            {
                Filters = [new QueryFilter("name", operation, JsonSerializer.SerializeToElement(pattern)) { EscapeCharacter = escape }]
            }
        };
        QueryPolicy<Product> policy = new QueryPolicy<Product>()
            .Allow("name", row => row.Name, false, FilterOperator.Like, FilterOperator.NotLike);
        QueryRepository<Product, int, ShopContext> repository = new(db, Fixture.Limits);
        IReadOnlyList<string> names = await repository.ListAsync(policy.Build(request).Value, row => row.Name,
            TestContext.Current.CancellationToken);

        Assert.Equal(expected.Length == 0 ? [] : expected.Split('|'), names);
    }

    [Fact]
    public async Task SearchGroups_PreserveTenantSoftDeleteAndApplicationFilters()
    {
        using Fixture fixture = new();
        await using (ShopContext seed = fixture.Open())
        {
            seed.Products.AddRange(new Product { Name = "alpha" }, new Product { Name = "beta" },
                new Product { Name = "alps" }, new Product { Name = "hidden" }, new Product { Name = "archived" });
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            Product archived = await seed.Products.SingleAsync(row => row.Name == "archived", TestContext.Current.CancellationToken);
            seed.Remove(archived);
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await using (ShopContext other = fixture.Open("b"))
        {
            other.Products.Add(new Product { Name = "alpha" });
            await other.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        List<string> commands = [];
        DbContextOptionsBuilder<ShopContext> options = new DbContextOptionsBuilder<ShopContext>()
            .UseSqlite(fixture.Connection)
            .LogTo(commands.Add, [Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandExecuted]);
        options.UseCraftData(Fixture.Features());
        await using ShopContext db = new(options.Options);
        QueryRequest request = new QueryBuilder<Product>()
            .Search("name", "a%", 1)
            .Search("name", "b%", 1)
            .Search("name", "%a", 2)
            .Build();
        QueryPolicy<Product> policy = new QueryPolicy<Product>().Allow("name", row => row.Name, false, FilterOperator.Like);
        Query<Product> query = policy.Build(request).Value;
        QueryRepository<Product, int, ShopContext> repository = new(db, Fixture.Limits);
        CancellationToken token = TestContext.Current.CancellationToken;

        Assert.Equal(["alpha", "beta"], await repository.ListAsync(query, row => row.Name, token));
        Assert.Equal(2, await repository.CountAsync(query, token));
        Assert.True(await repository.AnyAsync(query, token));
        Assert.Equal("beta", Assert.Single((await repository.PageAsync(query, row => row.Name, 2, 1, token)).Items));
        Query<Product> all = policy.Build(new QueryBuilder<Product>().Search("name", "%").Build()).Value;
        Assert.Equal(3, await repository.CountAsync(all, token));
        Assert.Empty(db.ChangeTracker.Entries<Product>());
        Assert.True(commands.Any(command => command.Contains("LIKE @", StringComparison.Ordinal)), string.Join(Environment.NewLine, commands));
        string escape = "!";
        Assert.Equal(1, await repository.CountAsync(new Query<Product>()
            .Where(row => QueryFunctions.Like(row.Name, "b%", escape)), token));
        Assert.Equal(2, await repository.CountAsync(new Query<Product>().Where(row => QueryFunctions.Like(row.Name, "a%", null)), token));
    }

    [Fact]
    public void Like_RejectsInvalidOrDisallowedWireValuesAndInMemoryExecution()
    {
        QueryPolicy<PolicyTests.Row> policy = new QueryPolicy<PolicyTests.Row>()
            .Allow("name", row => row.Name, false, FilterOperator.Like, FilterOperator.NotLike, FilterOperator.Equal)
            .Allow("id", row => row.Id, false, FilterOperator.Like);
        QueryFilter[] invalid =
        [
            new("name", FilterOperator.Like, JsonSerializer.SerializeToElement<string?>(null)),
            new("name", FilterOperator.Like, JsonSerializer.SerializeToElement(1)),
            new("id", FilterOperator.Like, JsonSerializer.SerializeToElement(1)),
            new("secret", FilterOperator.Like, JsonSerializer.SerializeToElement("%")),
            new("name", FilterOperator.Like),
            new("name", FilterOperator.Like, JsonSerializer.SerializeToElement("a!")) { EscapeCharacter = "!" },
            new("name", FilterOperator.Like, JsonSerializer.SerializeToElement("a\\")),
            new("name", FilterOperator.NotLike, JsonSerializer.SerializeToElement("!")) { EscapeCharacter = "!" },
            new("name", FilterOperator.Contains, JsonSerializer.SerializeToElement("a")),
            new("name", FilterOperator.Equal, JsonSerializer.SerializeToElement("a")) { EscapeCharacter = "!" },
            new("name", FilterOperator.Like, JsonSerializer.SerializeToElement("%")) { EscapeCharacter = "" },
            new("name", FilterOperator.Like, JsonSerializer.SerializeToElement("%")) { EscapeCharacter = "xx" },
            new("name", FilterOperator.Like, JsonSerializer.SerializeToElement("%")) { EscapeCharacter = "\ud800" }
        ];
        foreach (QueryFilter filter in invalid)
            Assert.False(policy.Build(new QueryRequest { Filter = new FilterGroup { Filters = [filter] } }).IsSuccess);

        Assert.Throws<NotSupportedException>(() => QueryFunctions.Like("a", "%"));
        Query<PolicyTests.Row> query = policy.Build(new QueryBuilder<PolicyTests.Row>().Where("name", "%", FilterOperator.NotLike).Build()).Value;
        Assert.Empty(query.ApplyFilters(new[] { new PolicyTests.Row(1, null) }.AsQueryable()));
    }
}
