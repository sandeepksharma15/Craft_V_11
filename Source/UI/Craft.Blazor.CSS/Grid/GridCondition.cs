using System.Globalization;

namespace Craft.Blazor.CSS;

public enum GridComparison
{
    Equal, NotEqual, Contains, StartsWith, EndsWith, GreaterThan, GreaterThanOrEqual,
    LessThan, LessThanOrEqual, IsNull, IsNotNull, Between
}

public sealed record GridCondition(string Field, GridComparison Operator, object? Value)
{
    public object? UpperBound { get; init; }

    public bool Matches(object? actual)
    {
        if (Operator == GridComparison.IsNull)
            return actual is null;

        if (Operator == GridComparison.IsNotNull)
            return actual is not null;

        if (actual is string text && Value is string term)
        {
            const StringComparison comparison = StringComparison.CurrentCultureIgnoreCase;
            return Operator switch
            {
                GridComparison.Contains => text.Contains(term, comparison),
                GridComparison.StartsWith => text.StartsWith(term, comparison),
                GridComparison.EndsWith => text.EndsWith(term, comparison),
                GridComparison.Equal => text.Equals(term, comparison),
                GridComparison.NotEqual => !text.Equals(term, comparison),
                _ => false
            };
        }

        return Operator switch
        {
            GridComparison.Equal => Equals(actual, Value),
            GridComparison.NotEqual => !Equals(actual, Value),
            GridComparison.Between => actual is IComparable number && Value is not null && UpperBound is not null
                && number.CompareTo(Value) >= 0 && number.CompareTo(UpperBound) <= 0,
            GridComparison.GreaterThan => actual is IComparable gt && gt.CompareTo(Value) > 0,
            GridComparison.GreaterThanOrEqual => actual is IComparable ge && ge.CompareTo(Value) >= 0,
            GridComparison.LessThan => actual is IComparable lt && lt.CompareTo(Value) < 0,
            GridComparison.LessThanOrEqual => actual is IComparable le && le.CompareTo(Value) <= 0,
            _ => false
        };
    }

    internal static string Caption(GridComparison op) => op switch
    {
        GridComparison.Between => "between",
        GridComparison.Equal => "equals",
        GridComparison.NotEqual => "does not equal",
        GridComparison.StartsWith => "starts with",
        GridComparison.EndsWith => "ends with",
        GridComparison.GreaterThan => "greater than",
        GridComparison.GreaterThanOrEqual => "at least",
        GridComparison.LessThan => "less than",
        GridComparison.LessThanOrEqual => "at most",
        GridComparison.IsNull => "is null",
        GridComparison.IsNotNull => "is not null",
        _ => "contains"
    };
}

internal static class GridValues
{
    internal static bool IsDate(Type type) => type == typeof(DateTime) || type == typeof(DateOnly);

    internal static bool IsNumber(Type type)
        => !type.IsEnum && Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal;

    internal static IEnumerable<GridComparison> Operators(Type property)
    {
        Type type = Nullable.GetUnderlyingType(property) ?? property;

        if (type == typeof(string))
        {
            yield return GridComparison.Contains;
            yield return GridComparison.StartsWith;
            yield return GridComparison.EndsWith;
        }

        if (type == typeof(string) || type.IsEnum || type == typeof(bool) || type == typeof(Guid)
            || IsNumber(type) || IsDate(type))
        {
            yield return GridComparison.Equal;
            yield return GridComparison.NotEqual;
        }

        if (IsNumber(type) || IsDate(type))
        {
            yield return GridComparison.GreaterThan;
            yield return GridComparison.GreaterThanOrEqual;
            yield return GridComparison.LessThan;
            yield return GridComparison.LessThanOrEqual;
            yield return GridComparison.Between;
        }

        if (!property.IsValueType || Nullable.GetUnderlyingType(property) is not null)
        {
            yield return GridComparison.IsNull;
            yield return GridComparison.IsNotNull;
        }
    }

    internal static bool TryParse(Type type, string text, out object? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        try
        {
            CultureInfo culture = CultureInfo.InvariantCulture;
            if (type.IsEnum)
            {
                if (!Enum.IsDefined(type, text))
                    return false;

                value = Enum.Parse(type, text);
            }
            else if (type == typeof(Guid))
                value = Guid.Parse(text);
            else if (type == typeof(DateOnly))
                value = DateOnly.ParseExact(text, "yyyy-MM-dd", culture);
            else if (type == typeof(DateTime))
                value = DateTime.Parse(text, culture);
            else
                value = Convert.ChangeType(text, type, culture);

            return value switch
            {
                double number => double.IsFinite(number),
                float number => float.IsFinite(number),
                _ => true
            };
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidCastException)
        {
            return false;
        }
    }
}
