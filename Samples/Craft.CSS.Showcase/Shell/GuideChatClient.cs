using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CraftWorkspace;

// Offline sample for the three-message grounded request. Never transmits workspace data.
internal sealed class GuideChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ChatMessage[] input = messages.ToArray();
        using JsonDocument evidence = JsonDocument.Parse(input[1].Text);
        bool summary = input[^1].Text.StartsWith("Summarize", StringComparison.OrdinalIgnoreCase);
        List<string> excerpts = [];
        foreach (JsonElement item in evidence.RootElement.EnumerateArray())
        {
            string text = item.GetProperty("Text").GetString()!;
            if (summary)
                text = text.Split(". ", 2)[0].TrimEnd('.') + ".";
            excerpts.Add($"{text} [{item.GetProperty("Number").GetInt32()}]");
        }

        string answer = string.Join("\n", excerpts);
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}
