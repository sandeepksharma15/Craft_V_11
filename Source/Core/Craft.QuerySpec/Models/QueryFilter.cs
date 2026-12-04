using System.Text.Json;
using System.Text.Json.Serialization;

namespace Craft.QuerySpec;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QueryFilter(string Field, FilterOperator Operator,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] JsonElement Value = default)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EscapeCharacter { get; init; }
}
