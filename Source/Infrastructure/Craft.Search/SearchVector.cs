using System.Collections.Immutable;

namespace Craft.Search;

public sealed class SearchVector
{
    public SearchVector(string model, IEnumerable<float> coordinates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (model.Length > 160 || model.Contains('\0'))
            throw new ArgumentException("Invalid model identifier.", nameof(model));

        float[] values = coordinates.Take(16001).ToArray();
        double length = Math.Sqrt(values.Sum(value => (double)value * value));
        if (values.Length is < 1 or > 16000 || length == 0 || !double.IsFinite(length))
            throw new ArgumentException("Use 1 to 16000 finite components with nonzero norm.", nameof(coordinates));

        Model = model;
        Values = [.. values.Select(value => (float)(value / length))];
    }

    public string Model { get; }
    public ImmutableArray<float> Values { get; }

    public double Similarity(SearchVector? other)
    {
        if (other is null || Model != other.Model || Values.Length != other.Values.Length)
            return 0;

        double score = 0;
        for (int i = 0; i < Values.Length; i++)
            score += (double)Values[i] * other.Values[i];
        return Math.Clamp(score, -1, 1);
    }
}
