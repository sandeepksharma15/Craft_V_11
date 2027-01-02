using Craft.Search;
using Craft.Search.Advanced;

namespace CraftWorkspace;

/// <summary>Small offline concept vocabulary for the demo. Production hosts supply a trained model.</summary>
internal sealed class ExampleEmbeddings : ISearchEmbedder
{
    private static readonly string[][] Concepts =
    [
        ["travel", "trip", "journey", "flight", "hotel", "receipts", "expenses", "voyage", "trajet"],
        ["technology", "scanner", "computer", "equipment", "hardware"],
        ["repair", "maintenance", "facilities", "locker", "fix"],
        ["order", "work", "tasks", "operations", "training"]
    ];

    public ValueTask<SearchVector> EmbedAsync(string text, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        float[] coordinates = new float[Concepts.Length + 2];
        for (int i = 0; i < Concepts.Length; i++)
            coordinates[i] = Concepts[i].Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)) ? 1 : 0;

        // Keep unknown phrases distinct from the four concepts.
        if (coordinates.All(value => value == 0))
            coordinates[Concepts.Length + (text.Contains('\n') ? 1 : 0)] = 1;
        return ValueTask.FromResult(new SearchVector("workspace-concepts-v1", coordinates));
    }
}
