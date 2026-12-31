using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Craft.Core.Results;
using Craft.HttpServices.Models;
using Craft.HttpServices.Options;
using Craft.HttpServices.Services;

namespace Craft.HttpServices.Tests.Transport;

public sealed class TransportTests
{
    #region Private Methods

    private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        => new(new Handler(send)) { BaseAddress = new Uri("https://example.test/prefix/") };

    #endregion Private Methods

    #region Private Classes

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        #region Protected Methods

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request, cancellationToken);

        #endregion Protected Methods
    }

    private sealed class Probe(HttpClient client, HttpServiceOptions? options = null) : HttpServiceBase(client, options)
    {
        #region Public Methods

        public Task<HttpResult> Delete()
            => SendAsync(HttpMethod.Delete, "items");

        public Task<HttpResult<T>> Get<T>(CancellationToken token = default)
                    => SendAsync<T>(HttpMethod.Get, "items", cancellationToken: token);

        public Task<HttpResult<int>> GetPath(string path)
            => SendAsync<int>(HttpMethod.Get, path);

        public Task<HttpResult<int>> NullMethod()
            => SendAsync<int>(null!, "items");

        public Task<HttpResult<T>> Post<T>(object model, string? tag)
                            => SendAsync<T>(HttpMethod.Post, "items", model, tag);

        #endregion Public Methods
    }

    private sealed class TrackedContent(string value, bool knownLength) : HttpContent
    {
        #region Private Fields

        private readonly byte[] _bytes = Encoding.UTF8.GetBytes(value);

        #endregion Private Fields

        #region Protected Methods

        protected override Task<Stream> CreateContentReadStreamAsync()
            => Task.FromResult<Stream>(new MemoryStream(_bytes));

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(_bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = _bytes.Length;
            return knownLength;
        }

        #endregion Protected Methods

        #region Public Properties

        public bool Disposed { get; private set; }

        #endregion Public Properties
    }

    private sealed class WaitingStream : MemoryStream
    {
        #region Public Methods

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        #endregion Public Methods
    }

    #endregion Private Classes

    #region Public Methods

    [Fact]
    public async Task DependencyAndOptionGuards_AreExplicit()
    {
        using HttpClient client = Client((_, _) => Task.FromResult(Response(200, "1")));
        _ = Assert.Throws<ArgumentNullException>(() => new Probe(null!));
        _ = Assert.Throws<ArgumentNullException>(() => new Probe(client, new HttpServiceOptions { JsonOptions = null! }));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Probe(client, new HttpServiceOptions { MaximumResponseBytes = 0 }));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Probe(client, new HttpServiceOptions { Timeout = TimeSpan.Zero }));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Probe(client, new HttpServiceOptions { Timeout = TimeSpan.FromDays(60) }));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => new Probe(client).NullMethod());
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("<html>proxy failure</html>", 1)]
    [InlineData("null", 1)]
    [InlineData("{}", 1)]
    [InlineData("{\"errors\":{}}", 1)]
    [InlineData("{\"errors\":{\"Name\":[\"Required\",\" \"],\"\":[\"Invalid\"],\"unused\":null}}", 2)]
    [InlineData("{\"errors\":{\"Name\":null}}", 1)]
    public async Task ErrorBodies_AreOptionalAndValidationTargetsArePreserved(string payload, int count)
    {
        using HttpClient client = Client((_, _) => Task.FromResult(Response(422, payload)));
        HttpResult<int> result = await new Probe(client).Get<int>(TestContext.Current.CancellationToken);

        Assert.Equal(count, result.Outcome.Errors.Count);
        Assert.All(result.Outcome.Errors, error => Assert.Equal(ErrorKind.Validation, error.Kind));
        if (count == 2)
        {
            Assert.Equal("Name", result.Outcome.Errors[0].Target);
            Assert.Null(result.Outcome.Errors[1].Target);
        }
    }

    [Theory]
    [InlineData(400, "module.duplicate", "Sku is already in use.")]
    [InlineData(409, "module.conflict", "Record unavailable or changed. Refresh and try again.")]
    public async Task ModuleProblems_PreserveCodeAndValidationTarget(int status, string code, string detail)
    {
        string payload = JsonSerializer.Serialize(new
        {
            status, code, detail,
            errors = status == 400 ? new Dictionary<string, string[]> { ["Sku"] = [detail] } : null
        });
        using HttpClient client = Client((_, _) => Task.FromResult(Response(status, payload)));
        HttpResult<int> result = await new Probe(client).Post<int>(new { action = "save" }, null);

        Assert.Equal(code, result.Response.Problem?.Extensions?["code"].GetString());
        Assert.Equal(detail, result.Response.Problem?.Detail);
        Error error = Assert.Single(result.Outcome.Errors);
        if (status == 400)
        {
            Assert.Equal("Sku", error.Target);
            Assert.Equal(detail, error.Message);
        }
        else
            Assert.Equal(ErrorKind.Conflict, error.Kind);
    }

    [Fact]
    public async Task ExactResponseLimit_AllowsCompletePayload()
    {
        using HttpClient client = Client((_, _) => Task.FromResult(Response(200, "12345")));
        Probe service = new(client, new HttpServiceOptions { MaximumResponseBytes = 5 });

        HttpResult<int> result = await service.Get<int>(TestContext.Current.CancellationToken);

        Assert.Equal(12345, result.Outcome.Value);
    }

    [Fact]
    public async Task GeneratedJsonMetadata_SupportsPayloadsAndProblemDetails()
    {
        HttpServiceOptions options = new()
        {
            JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                TypeInfoResolver = HttpTestJsonContext.Default
            }
        };
        using HttpClient client = Client(async (request, token) =>
        {
            Assert.Equal("{\"value\":3}", await request.Content!.ReadAsStringAsync(token));
            return Response(200, "{\"value\":7}");
        });
        using HttpClient failure = Client((_, _) => Task.FromResult(Response(400, "{\"title\":\"Invalid\"}")));

        HttpResult<Payload> result = await new Probe(client, options).Post<Payload>(new Payload(3), null);
        HttpResult<Payload> error = await new Probe(failure, options).Get<Payload>(TestContext.Current.CancellationToken);

        Assert.Equal(7, result.Outcome.Value.Value);
        Assert.Equal("Invalid", error.Response.Problem?.Title);
    }

    [Theory]
    [InlineData(400, ErrorKind.Validation)]
    [InlineData(401, ErrorKind.Unauthorized)]
    [InlineData(403, ErrorKind.Forbidden)]
    [InlineData(404, ErrorKind.NotFound)]
    [InlineData(409, ErrorKind.Conflict)]
    [InlineData(412, ErrorKind.Conflict)]
    [InlineData(428, ErrorKind.Conflict)]
    [InlineData(408, ErrorKind.Timeout)]
    [InlineData(504, ErrorKind.Timeout)]
    [InlineData(429, ErrorKind.Unavailable)]
    [InlineData(502, ErrorKind.Unavailable)]
    [InlineData(503, ErrorKind.Unavailable)]
    [InlineData(500, ErrorKind.Failure)]
    public async Task HttpFailure_UsesActualStatusAndPreservesProblemMetadata(int status, ErrorKind kind)
    {
        const string json = """{"type":"about:blank","title":"Failure","status":200,"detail":"Remote detail","instance":"request/1","traceId":"trace"}""";
        using HttpClient client = Client((_, _) => Task.FromResult(Response(status, json)));
        Probe service = new(client);

        HttpResult<int> result = await service.Get<int>(TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode)status, result.Response.StatusCode);
        Error error = Assert.Single(result.Outcome.Errors);
        Assert.Equal(kind, error.Kind);
        Assert.Equal($"http.{status}", error.Code);
        Assert.Equal("about:blank", result.Response.Problem?.Type);
        Assert.Equal("Failure", result.Response.Problem?.Title);
        Assert.Equal(200, result.Response.Problem?.Status);
        Assert.Equal("Remote detail", result.Response.Problem?.Detail);
        Assert.Equal("request/1", result.Response.Problem?.Instance);
        Assert.Equal("trace", result.Response.Problem?.Extensions?["traceId"].GetString());
        Assert.True(result.Map(value => value.ToString()).Outcome.IsFailure);
    }

    [Theory]
    [InlineData("https://evil.test/items")]
    [InlineData("/items")]
    [InlineData("items\\elsewhere")]
    [InlineData("")]
    public async Task InvalidPaths_AreRejectedBeforeSending(string path)
    {
        using HttpClient client = Client((_, _) => throw new InvalidOperationException("Must not send"));
        _ = await Assert.ThrowsAnyAsync<ArgumentException>(() => new Probe(client).GetPath(path));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("W/\"weak\"")]
    [InlineData("\"one\", \"two\"")]
    [InlineData("unquoted")]
    public async Task InvalidPreconditions_AreRejectedBeforeSending(string tag)
    {
        using HttpClient client = Client((_, _) => throw new InvalidOperationException("Must not send"));
        Exception? error = await Record.ExceptionAsync(() => new Probe(client).Post<int>(new { }, tag));
        Assert.True(error is ArgumentException or FormatException);
    }

    [Theory]
    [InlineData(200, "invalid")]
    [InlineData(200, "null")]
    [InlineData(204, "")]
    public async Task InvalidSuccessBody_IsTypedFailure(int status, string payload)
    {
        using HttpClient client = Client((_, _) => Task.FromResult(Response(status, payload)));
        HttpResult<string> result = await new Probe(client).Get<string>(TestContext.Current.CancellationToken);

        Assert.Equal("http.invalid_response", Assert.Single(result.Outcome.Errors).Code);
        Assert.Equal((HttpStatusCode)status, result.Response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NetworkFailure_IsSanitizedUnlessCallerCancelled(bool cancel)
    {
        using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using HttpClient client = Client((_, _) =>
        {
            if (cancel)
                source.Cancel();
            throw new HttpRequestException("private URL and credentials");
        });
        Probe service = new(client);

        if (cancel)
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.Get<int>(source.Token));
        else
        {
            HttpResult<int> result = await service.Get<int>(source.Token);
            Assert.Null(result.Response.StatusCode);
            Assert.Equal(ErrorKind.Unavailable, Assert.Single(result.Outcome.Errors).Kind);
            Assert.DoesNotContain("credentials", result.Outcome.Errors[0].Message);
        }
    }

    [Fact]
    public async Task NoContentOperations_PreserveMetadataAndFailures()
    {
        using HttpClient success = Client((_, _) => Task.FromResult(Response(204, "")));
        HttpResult result = await new Probe(success).Delete();
        Assert.True(result.Outcome.IsSuccess);
        Assert.Equal(HttpStatusCode.NoContent, result.Response.StatusCode);

        using HttpClient failure = Client((_, _) => Task.FromResult(Response(500, "")));
        Assert.True((await new Probe(failure).Delete()).Outcome.IsFailure);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OversizedErrorBody_PreservesHttpFailureAndDisposesContent(bool knownLength)
    {
        TrackedContent content = new("oversized error body", knownLength);
        using HttpClient client = Client((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = content
        }));
        Probe service = new(client, new HttpServiceOptions { MaximumResponseBytes = 5 });

        HttpResult<int> result = await service.Get<int>(TestContext.Current.CancellationToken);

        Assert.Equal("http.401", Assert.Single(result.Outcome.Errors).Code);
        Assert.Equal(ErrorKind.Unauthorized, result.Outcome.Errors[0].Kind);
        Assert.Equal(HttpStatusCode.Unauthorized, result.Response.StatusCode);
        Assert.Null(result.Response.Problem);
        Assert.True(content.Disposed);
    }

    [Fact]
    public async Task ProgrammingErrors_AreNotConvertedToRemoteFailures()
    {
        using HttpClient client = Client((_, _) => throw new InvalidOperationException("bug"));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => new Probe(client).Get<int>(TestContext.Current.CancellationToken));

        CyclicInput input = new();
        input.Next = input;
        _ = await Assert.ThrowsAsync<JsonException>(() => new Probe(client).Post<int>(input, null));
    }

    [Fact]
    public async Task Request_UsesSnapshotOptionsPerRequestHeadersAndDisposesContent()
    {
        HttpRequestMessage? captured = null;
        TrackedContent content = new("{\"value\":7}", true);
        using HttpClient client = Client(async (request, token) =>
        {
            captured = request;
            Assert.Equal("https://example.test/prefix/items", request.RequestUri!.AbsoluteUri);
            Assert.Equal("\"old\"", Assert.Single(request.Headers.IfMatch).ToString());
            Assert.Equal("application/json", Assert.Single(request.Headers.Accept).MediaType);
            Assert.Equal("{\"name\":\"sent\"}", await request.Content!.ReadAsStringAsync(token));
            HttpResponseMessage response = new(HttpStatusCode.OK) { Content = content };
            response.Headers.ETag = new EntityTagHeaderValue("\"new\"");
            response.Headers.Location = new Uri("items/7", UriKind.Relative);
            return response;
        });
        HttpServiceOptions options = new();
        Probe service = new(client, options);
        options.JsonOptions.PropertyNameCaseInsensitive = false;
        options.MaximumResponseBytes = 1;
        options.Timeout = TimeSpan.Zero;

        HttpResult<Payload> result = await service.Post<Payload>(new { Name = "sent" }, "\"old\"");

        Assert.Equal(7, result.Outcome.Value.Value);
        Assert.Equal("\"new\"", result.Response.ETag);
        Assert.Equal("items/7", result.Response.Location?.OriginalString);
        Assert.True(content.Disposed);
        Assert.Empty(client.DefaultRequestHeaders.IfMatch);
        _ = await Assert.ThrowsAsync<ObjectDisposedException>(() => captured!.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResponseSizeLimit_HandlesKnownAndStreamingBodies(bool knownLength)
    {
        TrackedContent content = new("123456", knownLength);
        using HttpClient client = Client((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        Probe service = new(client, new HttpServiceOptions { MaximumResponseBytes = 5 });

        HttpResult<int> result = await service.Get<int>(TestContext.Current.CancellationToken);

        Assert.Equal("http.invalid_response", Assert.Single(result.Outcome.Errors).Code);
        Assert.True(content.Disposed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StreamFailure_IsSanitizedUnlessCallerCancelled(bool cancel)
    {
        using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using HttpClient client = Client((_, _) =>
        {
            if (cancel)
                source.Cancel();
            throw new IOException("private file path");
        });
        Probe service = new(client);

        if (cancel)
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.Get<int>(source.Token));
        else
        {
            HttpResult<int> result = await service.Get<int>(source.Token);
            Assert.Equal(ErrorKind.Unavailable, Assert.Single(result.Outcome.Errors).Kind);
            Assert.DoesNotContain("private", result.Outcome.Errors[0].Message);
        }
    }

    [Fact]
    public async Task Timeout_CoversBodyReadingAfterHeaders()
    {
        using HttpClient client = Client((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new WaitingStream())
        }));
        Probe service = new(client, new HttpServiceOptions { Timeout = TimeSpan.FromMilliseconds(100) });

        HttpResult<int> result = await service.Get<int>(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, result.Response.StatusCode);
        Assert.Equal(ErrorKind.Timeout, Assert.Single(result.Outcome.Errors).Kind);
    }

    [Fact]
    public async Task Timeout_IsTypedWhileCallerCancellationPropagates()
    {
        using HttpClient client = Client(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException();
        });
        Probe service = new(client, new HttpServiceOptions { Timeout = TimeSpan.FromMilliseconds(20) });
        HttpResult<int> timedOut = await service.Get<int>(TestContext.Current.CancellationToken);
        Assert.Equal(ErrorKind.Timeout, Assert.Single(timedOut.Outcome.Errors).Kind);

        using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.Cancel();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.Get<int>(source.Token));
    }

    [Fact]
    public async Task Utf8Bom_IsAcceptedForSuccessAndProblemBodies()
    {
        using HttpClient success = Client((_, _) => Task.FromResult(Response(200, "\uFEFF42")));
        using HttpClient failure = Client((_, _) => Task.FromResult(Response(400, "\uFEFF{\"title\":\"Invalid\"}")));

        HttpResult<int> value = await new Probe(success).Get<int>(TestContext.Current.CancellationToken);
        HttpResult<int> problem = await new Probe(failure).Get<int>(TestContext.Current.CancellationToken);

        Assert.Equal(42, value.Outcome.Value);
        Assert.Equal("Invalid", problem.Response.Problem?.Title);
    }

    private static HttpResponseMessage Response(int status, string body)
        => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    #endregion Public Methods

    public sealed record Payload(int Value);

    #region Public Classes

    public sealed class CyclicInput
    {
        #region Public Properties

        public CyclicInput? Next { get; set; }

        #endregion Public Properties
    }

    #endregion Public Classes
}
