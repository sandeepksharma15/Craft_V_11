using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Craft.Core.Results;
using Craft.HttpServices.Models;
using Craft.HttpServices.Options;

namespace Craft.HttpServices.Services;

/// <summary>
/// The caller owns the HttpClient. Each operation owns its request and response.
/// </summary>
public abstract class HttpServiceBase
{
    #region Fields

    private readonly HttpClient _client;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly int _maximumResponseBytes;
    private readonly TimeSpan _timeout;

    #endregion Fields

    #region Constructors

    protected HttpServiceBase(HttpClient client, HttpServiceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        options ??= new HttpServiceOptions();
        ArgumentNullException.ThrowIfNull(options.JsonOptions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumResponseBytes);
        if (options.Timeout <= TimeSpan.Zero || options.Timeout.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(options), "Timeout must be positive and supported by CancellationTokenSource.");

        _client = client;
        _timeout = options.Timeout;
        _maximumResponseBytes = options.MaximumResponseBytes;
        _jsonOptions = new JsonSerializerOptions(options.JsonOptions);
    }

    #endregion Constructors

    #region Methods

    private static HttpResult<T> Failure<T>(string code, string message, ErrorKind kind, HttpResponseInfo info)
        => new(Result<T>.Failure(new Error(code, message, kind)), info);

    private static IReadOnlyList<Error> ReadErrors(HttpStatusCode status, HttpProblem? problem)
    {
        ErrorKind kind = (int)status switch
        {
            400 or 422 => ErrorKind.Validation,
            401 => ErrorKind.Unauthorized,
            403 => ErrorKind.Forbidden,
            404 => ErrorKind.NotFound,
            409 or 412 or 428 => ErrorKind.Conflict,
            408 or 504 => ErrorKind.Timeout,
            429 or 502 or 503 => ErrorKind.Unavailable,
            _ => ErrorKind.Failure
        };
        string code = $"http.{(int)status}";
        List<Error> errors = [];

        if (kind == ErrorKind.Validation && problem?.Errors is not null)
        {
            foreach (KeyValuePair<string, string[]> entry in problem.Errors)
            {
                foreach (string message in entry.Value ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(message))
                        errors.Add(new Error(code, message, kind, string.IsNullOrWhiteSpace(entry.Key) ? null : entry.Key));
                }
            }
        }

        if (errors.Count == 0)
            errors.Add(new Error(code, $"The server returned HTTP {(int)status}.", kind));

        return errors;
    }

    private static ReadOnlySpan<byte> WithoutBom(byte[] payload)
        => payload.AsSpan().StartsWith("\uFEFF"u8) ? payload.AsSpan(3) : payload;

    private async Task<HttpResult<T>> ExecuteAsync<T>(HttpMethod method, string path, object? body,
        string? ifMatch, bool readBody, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Uri.TryCreate(path, UriKind.Relative, out Uri? uri) || path.StartsWith('/') || path.Contains('\\'))
            throw new ArgumentException("Use a relative path without a leading slash.", nameof(path));

        cancellationToken.ThrowIfCancellationRequested();

        using HttpRequestMessage request = new(method, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (ifMatch is not null)
        {
            EntityTagHeaderValue tag = ValidateETag(ifMatch);
            request.Headers.IfMatch.Add(tag);
        }

        if (body is not null)
        {
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), _jsonOptions);
            request.Content = new ByteArrayContent(payload);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        HttpResponseInfo info = new();

        try
        {
            using HttpResponseMessage response = await _client.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            info = new HttpResponseInfo(response.StatusCode, response.Headers.ETag?.ToString(), response.Headers.Location);

            if (response.IsSuccessStatusCode && !readBody)
                return new HttpResult<T>(Result<T>.Success(default!), info);

            if (!response.IsSuccessStatusCode)
            {
                HttpProblem? problem = await ReadProblemAsync(response.Content, timeout.Token).ConfigureAwait(false);
                info = info with { Problem = problem };
                return new HttpResult<T>(Result<T>.Failure(ReadErrors(response.StatusCode, problem)), info);
            }

            byte[] payload = await ReadBodyAsync(response.Content, timeout.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            T? value = JsonSerializer.Deserialize<T>(WithoutBom(payload), _jsonOptions);
            return value is null
                ? Failure<T>("http.invalid_response", "The server returned no value.", ErrorKind.Failure, info)
                : new HttpResult<T>(Result<T>.Success(value), info);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure<T>("http.timeout", "The request timed out.", ErrorKind.Timeout, info);
        }
        catch (HttpRequestException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failure<T>("http.unavailable", "The server could not be reached.", ErrorKind.Unavailable, info);
        }
        catch (IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failure<T>("http.unavailable", "The response could not be read.", ErrorKind.Unavailable, info);
        }
        catch (JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failure<T>("http.invalid_response", "The server returned an invalid response.", ErrorKind.Failure, info);
        }
    }

    private async Task<byte[]> ReadBodyAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > _maximumResponseBytes)
            throw new JsonException("Response limit exceeded.");

        using Stream stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[Math.Min(8192, _maximumResponseBytes)];

        while (true)
        {
            int count = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (count == 0)
                return buffer.ToArray();
            if (buffer.Length + count > _maximumResponseBytes)
                throw new JsonException("Response limit exceeded.");

            buffer.Write(chunk, 0, count);
        }
    }

    private async Task<HttpProblem?> ReadProblemAsync(HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            byte[] payload = await ReadBodyAsync(content, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            return JsonSerializer.Deserialize<HttpProblem>(WithoutBom(payload), _jsonOptions);
        }
        catch (JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    protected static EntityTagHeaderValue ValidateETag(string ifMatch)
    {
        EntityTagHeaderValue tag = EntityTagHeaderValue.Parse(ifMatch);
        return tag.IsWeak || tag.Tag == "*" ? throw new ArgumentException("Use one original strong ETag.", nameof(ifMatch)) : tag;
    }

    protected Task<HttpResult<T>> SendAsync<T>(HttpMethod method, string path, object? body = null,
                                    string? ifMatch = null, CancellationToken cancellationToken = default)
        => ExecuteAsync<T>(method, path, body, ifMatch, true, cancellationToken);

    protected async Task<HttpResult> SendAsync(HttpMethod method, string path, object? body = null,
        string? ifMatch = null, CancellationToken cancellationToken = default)
    {
        HttpResult<bool> result = await ExecuteAsync<bool>(method, path, body, ifMatch, false, cancellationToken).ConfigureAwait(false);
        Result outcome = result.Outcome.IsSuccess ? Result.Success() : Result.Failure(result.Outcome.Errors);

        return new HttpResult(outcome, result.Response);
    }

    #endregion Methods
}
