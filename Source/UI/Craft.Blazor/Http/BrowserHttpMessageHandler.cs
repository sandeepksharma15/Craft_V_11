using System.Net;
using System.Net.Http.Headers;
using Microsoft.JSInterop;

namespace Craft.Blazor;

/// <summary>Bounded same-origin JSON transport through the active browser, not the server's HttpClient.</summary>
public sealed class BrowserHttpMessageHandler : HttpMessageHandler
{
    #region Fields

    public const string SessionHeader = "X-Craft-Browser-Session";

    public const string AntiforgeryHeader = "X-Craft-Antiforgery";

    public const int MaximumBodyBytes = 16 * 1024;

    private readonly IJSRuntime _javascript;
    private readonly Uri _baseAddress;
    private readonly string _session;

    #endregion

    #region Constructors

    public BrowserHttpMessageHandler(IJSRuntime javascript, Uri baseAddress, string session)
    {
        ArgumentNullException.ThrowIfNull(javascript);
        ArgumentNullException.ThrowIfNull(baseAddress);
        if (!baseAddress.IsAbsoluteUri || baseAddress.Scheme != Uri.UriSchemeHttps
            || !baseAddress.AbsolutePath.EndsWith('/') || baseAddress.UserInfo.Length != 0
            || baseAddress.Query.Length != 0 || baseAddress.Fragment.Length != 0)
            throw new ArgumentException("Use an HTTPS API directory ending in '/'.", nameof(baseAddress));

        ArgumentException.ThrowIfNullOrWhiteSpace(session);
        if (session.Length > 128 || session.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw new ArgumentException("Invalid browser session identifier.", nameof(session));

        _javascript = javascript;
        _baseAddress = baseAddress;
        _session = session;
    }

    #endregion

    #region Properties

    /// <summary>Request token issued for this browser session. Clear when access becomes unavailable.</summary>
    public string? AntiforgeryToken { get; set; }

    #endregion

    #region Methods

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Uri? target = request.RequestUri;
        if (target is null || !target.IsAbsoluteUri || !_baseAddress.IsBaseOf(target)
            || target.UserInfo.Length != 0 || target.Fragment.Length != 0
            || !target.AbsolutePath.StartsWith(_baseAddress.AbsolutePath, StringComparison.Ordinal))
            throw new HttpRequestException("The request is outside the configured browser API directory.");

        string method = request.Method.Method;
        bool safe = method is "GET" or "HEAD";
        if (!safe && method is not ("POST" or "PUT" or "PATCH" or "DELETE"))
            throw new HttpRequestException("The browser API method is not supported.");

        string? antiforgery = safe ? null : AntiforgeryToken;
        if (!safe && (string.IsNullOrWhiteSpace(antiforgery) || antiforgery.Length > 4096))
            throw new HttpRequestException("An antiforgery request token is required.");

        string? payload = null;
        if (request.Content is not null)
        {
            if (safe || request.Content.Headers.ContentType?.MediaType != "application/json")
                throw new HttpRequestException("Only JSON request bodies are supported.");

            await request.Content.LoadIntoBufferAsync(MaximumBodyBytes, cancellationToken);
            payload = Convert.ToBase64String(await request.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        string id = Guid.NewGuid().ToString("N");
        BrowserRequest input = new(id, _baseAddress.AbsoluteUri, target.AbsoluteUri, method, _session,
            antiforgery, payload, request.Headers.IfMatch.ToString(), request.Headers.IfNoneMatch.ToString());

        BrowserResponse result;
        try
        {
            result = await _javascript.InvokeAsync<BrowserResponse>("craftBrowserApi.send", cancellationToken, input);
        }
        catch (OperationCanceledException)
        {
            // Interop cancellation alone doesn't necessarily abort a browser fetch.
            try
            {
                using CancellationTokenSource cleanup = new(TimeSpan.FromSeconds(1));
                await _javascript.InvokeVoidAsync("craftBrowserApi.abort", cleanup.Token, id);
            }
            catch (Exception exception) when (exception is JSException or JSDisconnectedException or OperationCanceledException) { }

            throw;
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException)
        {
            throw new HttpRequestException("The browser API request could not be completed.");
        }

        if (result is null || result.Status is < 200 or > 599)
            throw new HttpRequestException("The browser returned an invalid HTTP response.");

        byte[] body;
        try
        {
            if (result.Body is { Length: > (MaximumBodyBytes * 4 + 2) / 3 + 4 })
                throw new FormatException();

            body = result.Body is null ? [] : Convert.FromBase64String(result.Body);
            if (body.Length > MaximumBodyBytes)
                throw new FormatException();
        }
        catch (FormatException)
        {
            throw new HttpRequestException("The browser response exceeded its supported size or format.");
        }

        HttpResponseMessage response = new((HttpStatusCode)result.Status) { Content = new ByteArrayContent(body) };
        if (MediaTypeHeaderValue.TryParse(result.ContentType, out MediaTypeHeaderValue? contentType))
            response.Content.Headers.ContentType = contentType;
        if (EntityTagHeaderValue.TryParse(result.ETag, out EntityTagHeaderValue? etag))
            response.Headers.ETag = etag;

        return response;
    }

    #endregion
}

// Interop DTOs carry only the bounded JSON body and explicitly supported headers.
public sealed record BrowserRequest(string Id, string BaseAddress, string Url, string Method,
    string Session, string? Antiforgery, string? Body, string? IfMatch, string? IfNoneMatch);

public sealed record BrowserResponse(int Status, string? ContentType, string? ETag, string? Body);
