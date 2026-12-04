using System.Net;

namespace Craft.HttpServices.Models;

public sealed record HttpResponseInfo(HttpStatusCode? StatusCode = null, string? ETag = null,
    Uri? Location = null, HttpProblem? Problem = null);
