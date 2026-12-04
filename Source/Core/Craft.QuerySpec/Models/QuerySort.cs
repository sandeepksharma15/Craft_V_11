using System.Text.Json.Serialization;

namespace Craft.QuerySpec;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuerySort(string Field, bool Descending = false);
