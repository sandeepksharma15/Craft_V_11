using System.Globalization;

namespace Craft.Blazor.CSS;

public sealed record ChartPoint(string Label, decimal Value);

public enum ChartKind { Line, Area, Bar, Donut }

internal sealed class ChartScale
{
    private readonly double _minimum;
    private readonly double _maximum;
    private readonly int _count;

    internal ChartScale(IReadOnlyList<decimal> values, bool includeZero)
    {
        _count = values.Count;
        if (_count == 0)
            return;

        _minimum = (double)values.Min();
        _maximum = (double)values.Max();
        if (includeZero)
        {
            _minimum = Math.Min(0, _minimum);
            _maximum = Math.Max(0, _maximum);
        }
    }

    internal static string Svg(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    internal double Slot => 600d / Math.Max(1, _count);
    internal double X(int index) => Slot * (index + .5);

    internal double Y(decimal value) => _maximum == _minimum
        ? 110 : 204 - ((double)value - _minimum) * 188 / (_maximum - _minimum);

    internal string Points(IReadOnlyList<decimal> values)
        => string.Join(' ', values.Select((value, index) => $"{Svg(X(index))},{Svg(Y(value))}"));
}
