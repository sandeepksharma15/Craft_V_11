using System.Text.Json.Serialization;

namespace Craft.HttpServices.Tests;

[JsonSerializable(typeof(TransportTests.Payload))]
[JsonSerializable(typeof(HttpProblem))]
internal partial class HttpTestJsonContext : JsonSerializerContext;
