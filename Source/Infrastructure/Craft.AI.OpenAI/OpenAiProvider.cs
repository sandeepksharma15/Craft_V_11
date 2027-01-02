using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using global::OpenAI;

namespace Craft.AI.OpenAI;

public static class OpenAiProvider
{
    /// <summary>Require hosted permission even when a local proxy forwards requests.</summary>
    public static AiProvider CreateHosted(Uri endpoint, string chatModel, string? embeddingModel = null,
        string? apiKey = null, HttpClient? httpClient = null)
        => Create(endpoint, chatModel, embeddingModel, apiKey, httpClient) with { Hosted = true };

    /// <summary>Use server-owned configuration. HTTP is permitted only on loopback.</summary>
    public static AiProvider Create(Uri endpoint, string chatModel, string? embeddingModel = null,
        string? apiKey = null, HttpClient? httpClient = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chatModel);
        if (!endpoint.IsAbsoluteUri || endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 ||
            endpoint.Fragment.Length > 0 || (endpoint.Scheme != Uri.UriSchemeHttps &&
            !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)))
            throw new ArgumentException("Use an HTTPS or loopback HTTP API base URI.", nameof(endpoint));

        if (!endpoint.IsLoopback)
            ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        var options = new OpenAIClientOptions { Endpoint = endpoint };
        if (httpClient is not null)
            options.Transport = new HttpClientPipelineTransport(httpClient);

        var client = new OpenAIClient(new ApiKeyCredential(apiKey ?? "local"), options);
        return new(client.GetChatClient(chatModel).AsIChatClient(), !endpoint.IsLoopback,
            embeddingModel is null ? null : client.GetEmbeddingClient(embeddingModel).AsIEmbeddingGenerator());
    }
}
