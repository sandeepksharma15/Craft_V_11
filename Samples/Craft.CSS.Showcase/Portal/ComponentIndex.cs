using System.Reflection;
using Craft.Blazor.CSS;
using Microsoft.AspNetCore.Components;

namespace CraftDocs;

internal static class ComponentIndex
{
    internal sealed record Input(string Name, string Type, bool Required, string Source);
    internal sealed record Control(string Name, Input[] Inputs)
    {
        internal bool Matches(string query) => Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Inputs.Any(input => input.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || input.Type.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly Assembly Library = typeof(CraftButton).Assembly;

    internal static string Version => Library.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
        .InformationalVersion.Split('+')[0] ?? "11";

    internal static readonly Control[] All = Library.GetExportedTypes()
        .Where(type => !type.IsAbstract && typeof(IComponent).IsAssignableFrom(type))
        .Select(type => new Control(Display(type), type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.IsDefined(typeof(ParameterAttribute), true))
            .Select(property => new Input(property.Name, Display(property.PropertyType),
                property.IsDefined(typeof(EditorRequiredAttribute), true), Display(property.DeclaringType!)))
            .OrderByDescending(input => input.Required)
            .ThenBy(input => input.Name, StringComparer.Ordinal)
            .ToArray()))
        .OrderBy(control => control.Name, StringComparer.Ordinal)
        .ToArray();

    private static string Display(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is Type underlying)
            return Display(underlying) + "?";

        if (type.IsArray)
            return Display(type.GetElementType()!) + "[]";

        if (type.IsGenericType)
            return type.Name.Split('`')[0] + "<" + string.Join(", ", type.GetGenericArguments().Select(Display)) + ">";

        return type.Name;
    }
}
