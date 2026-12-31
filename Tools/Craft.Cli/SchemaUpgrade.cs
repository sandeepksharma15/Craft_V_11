using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Craft.Cli;

internal static class SchemaUpgrade
{
    private const string Prefix = "craft-schema-v1 ";

    internal static string Header(Collection[]? tables)
        => tables is null ? "" : Prefix + JsonSerializer.Serialize(tables) + "\n";

    internal static void Verify(string manifest, string inventory, Collection[]? tables, string? previousRules)
    {
        string? json = null;
        if (manifest.StartsWith(Prefix, StringComparison.Ordinal))
        {
            int end = manifest.IndexOf('\n');
            if (end < 0 || tables is null)
                throw new ArgumentException("Invalid schema manifest.");

            json = manifest[Prefix.Length..end];
            manifest = manifest[(end + 1)..];
        }

        if (inventory != manifest)
            throw new ArgumentException("Generated files changed. Preserve edits and reconcile manually.");

        if (tables is null)
            return;

        Collection[] previous = Blueprint.Parse(json ?? LegacySchema(previousRules!));
        foreach (Collection original in previous)
        {
            Collection? next = tables.SingleOrDefault(table => table.Name == original.Name);
            if (next is null || original.Balance != next.Balance || original.Fields[0] != next.Fields[0]
                || original.Fields.Except(next.Fields).Any()
                || next.Fields.Except(original.Fields).Any(field => field.Required))
                throw new ArgumentException($"Incompatible schema change in {original.Name}. " +
                    "Keep existing fields and add only optional fields or new collections. " +
                    "Migrate documents and links separately before deploying breaking changes.");
        }

        Console.WriteLine("Schema compatible with previous generation.");
    }

    // Milestone 22 stored the normalized schema only in the generated Tables initializer.
    private static string LegacySchema(string source)
    {
        var root = SyntaxFactory.ParseCompilationUnit(source);
        VariableDeclaratorSyntax[] variables = root.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .Where(variable => variable.Identifier.ValueText == "Tables").ToArray();

        if (variables is [var tables] && tables.Initializer?.Value is PostfixUnaryExpressionSyntax { Operand: InvocationExpressionSyntax call }
            && call.Expression.ToString() == "JsonSerializer.Deserialize<Collection[]>"
            && call.ArgumentList.Arguments is [{ Expression: LiteralExpressionSyntax literal }]
            && literal.Kind() == SyntaxKind.StringLiteralExpression)
            return literal.Token.ValueText;

        throw new ArgumentException("Cannot verify the legacy schema. Compare generated rules manually.");
    }
}
