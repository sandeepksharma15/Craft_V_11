# Craft.AI.OpenAI

Server adapter using Microsoft.Extensions.AI.OpenAI for OpenAI-compatible chat completions and embeddings.
Use a configured API base URI and models installed on that endpoint.

```csharp
using Craft.AI;
using Craft.AI.OpenAI;

AiProvider local = OpenAiProvider.Create(new Uri("http://127.0.0.1:11434/v1"), localChatModel, localEmbeddingModel);
AiProvider hosted = OpenAiProvider.Create(new Uri("https://api.openai.com/v1"), hostedChatModel,
    hostedEmbeddingModel, apiKey);
```

For the local example start a compatible service such as Ollama and install the selected models.
The embedding model is optional. Verify support for schema output and tool calling on the chosen server.
Use endpoints and API keys from trusted server configuration only. Never let clients choose the endpoint.
Non-loopback endpoints require HTTPS, a key and ai.cloud permission. Keep loopback service access private
and disable remote forwarding. If a local proxy forwards to the cloud, set Hosted to true on the returned
provider before use. Own client lifetimes and configure deadlines. An optional HttpClient enables controlled
transport testing. The test suite uses captured requests with synthetic responses and no real credentials.
