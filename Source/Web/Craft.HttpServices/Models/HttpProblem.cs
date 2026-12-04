using System.Text.Json;
using System.Text.Json.Serialization;

namespace Craft.HttpServices;

/// <summary>Remote problem data is untrusted display data, not HTML or a navigation target.</summary>
public sealed class HttpProblem
{
    public string? Type { get; init; }

    public string? Title { get; init; }

    public int? Status { get; init; }

    public string? Detail { get; init; }

    public string? Instance { get; init; }

    public Dictionary<string, string[]>? Errors { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }
}
