using System.Text.Json.Serialization;
using Craft.HttpServices.Models;
using Craft.HttpServices.Tests.Transport;

namespace Craft.HttpServices.Tests;

[JsonSerializable(typeof(TransportTests.Payload))]
[JsonSerializable(typeof(HttpProblem))]
internal partial class HttpTestJsonContext : JsonSerializerContext;
