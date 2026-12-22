using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;

namespace Craft.QuerySpec.Tests;

public sealed class QueryFilterJsonTests
{
    [Fact]
    public void Filter_JsonDistinguishesMissingNullAndPresentValues()
    {
        QueryFilter missing = new("name", FilterOperator.IsNull);
        QueryFilter explicitNull = new("name", FilterOperator.Equal, JsonSerializer.SerializeToElement<string?>(null));
        QueryFilter present = new("name", FilterOperator.Equal, JsonSerializer.SerializeToElement("alpha"));

        Assert.Equal(JsonValueKind.Undefined, RoundTrip(missing).Value.ValueKind);
        Assert.Equal(JsonValueKind.Null, RoundTrip(explicitNull).Value.ValueKind);
        Assert.Equal("alpha", RoundTrip(present).Value.GetString());

        string schema = QueryFilterJsonContext.Default.QueryFilter.GetJsonSchemaAsNode().ToJsonString();
        Assert.Contains("Value", schema);
    }

    private static QueryFilter RoundTrip(QueryFilter filter)
        => JsonSerializer.Deserialize(
            JsonSerializer.Serialize(filter, QueryFilterJsonContext.Default.QueryFilter),
            QueryFilterJsonContext.Default.QueryFilter)!;
}

[JsonSerializable(typeof(QueryFilter))]
internal sealed partial class QueryFilterJsonContext : JsonSerializerContext;
