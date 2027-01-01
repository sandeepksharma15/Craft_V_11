using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CraftDesk;

internal sealed record WriteResult(string? Error, bool Uncertain = false)
{
    private static readonly WriteResult Unknown = new(
        "The save could not be confirmed. It may have completed. Check the records in another tab before starting another edit.", true);
    private static readonly WriteResult Denied = new("You do not have permission to save this record.");

    public static async Task<WriteResult> SendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage response = await send();
            return response.StatusCode switch
            {
                HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.NoContent => new(Error: null),
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => await ValidationAsync(response, token),
                HttpStatusCode.Unauthorized => new("Your session could not be verified. Sign in again."),
                HttpStatusCode.Forbidden => Denied,
                HttpStatusCode.NotFound => new("This record or its parent is no longer available. Refresh the list."),
                HttpStatusCode.Gone => new("This create already completed. The record is no longer available."),
                HttpStatusCode.Conflict when response.Headers.Contains("Idempotency-Conflict")
                    => new("This draft was already saved with different values. Check the list before creating another record."),
                HttpStatusCode.Conflict => new("The record changed or has dependent records. Review the latest values before retrying."),
                _ => Unknown
            };
        }
        catch (UnauthorizedAccessException)
        {
            return Denied;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or TimeoutException)
        {
            return Unknown;
        }
    }

    private static async Task<WriteResult> ValidationAsync(HttpResponseMessage response, CancellationToken token)
    {
        try
        {
            ValidationBody? problem = await response.Content.ReadFromJsonAsync<ValidationBody>(token);
            if (problem?.Errors is { Count: > 0 } errors)
            {
                string[] messages = errors.SelectMany(pair => (pair.Value ?? [])
                    .Where(message => !string.IsNullOrWhiteSpace(message))
                    .Select(message => string.IsNullOrEmpty(pair.Key) ? message : $"{pair.Key} — {message}"))
                    .Take(32).ToArray();
                if (messages.Length > 0)
                    return new(string.Join(" ", messages));
            }
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            // A gateway can replace the API's problem document.
        }

        return new("The server rejected these values. Check the fields and revision.");
    }

    private sealed record ValidationBody(Dictionary<string, string[]>? Errors);
}
