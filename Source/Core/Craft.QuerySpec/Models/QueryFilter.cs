using System.Text.Json;
using System.Text.Json.Serialization;

namespace Craft.QuerySpec;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QueryFilter(string Field, FilterOperator Operator,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] JsonElement Value)
{
    // Bind an omitted value as Undefined without exporting an invalid JsonElement default in OpenAPI.
    [JsonConstructor]
    public QueryFilter(string Field, FilterOperator Operator) : this(Field, Operator, default) { }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EscapeCharacter { get; init; }
}
