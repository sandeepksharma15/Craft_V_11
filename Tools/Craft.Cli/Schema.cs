using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

namespace Craft.Cli;

internal sealed record Field(string Name, string Type, string Validation, int? Length = null)
{
    public bool Text => Type == "string";
    public string SqlType => Type is "string" or "decimal" or "DateOnly" or "DateTime" ? "TEXT" : "INTEGER";
}

internal sealed record Schema(string Name, string Namespace, Field[] Fields)
{
    public static void CheckName(string name)
    {
        if (!Regex.IsMatch(name, @"\A[A-Z][A-Za-z0-9]{0,47}\z")
            || Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new ArgumentException($"Invalid name '{name}'. Use a PascalCase identifier of at most 48 characters.");
    }

    public static Schema Parse(string name, string source, bool persistence = false)
    {
        CheckName(name);
        CompilationUnitSyntax root = SyntaxFactory.ParseCompilationUnit(source);
        if (root.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)
            || root.Members is not [BaseNamespaceDeclarationSyntax space]
            || space.Members is not [ClassDeclarationSyntax entity]
            || entity.Identifier.Text != name || !entity.Modifiers.Any(SyntaxKind.PublicKeyword)
            || entity.TypeParameterList is not null || entity.ParameterList is not null
            || entity.Modifiers.Any(SyntaxKind.AbstractKeyword) || entity.BaseList is not null
            || entity.Members.Any(member => member is not PropertyDeclarationSyntax))
            throw new ArgumentException($"Expected one namespaced public {name} class containing auto-properties.");

        if (persistence && (entity.AttributeLists.Count != 0 || entity.Modifiers.Any(SyntaxKind.PartialKeyword)))
            throw new ArgumentException("Use a single persistent entity without class-level mapping attributes.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<Field> fields = [];
        foreach (PropertyDeclarationSyntax property in entity.Members.Cast<PropertyDeclarationSyntax>())
        {
            string key = property.Identifier.Text;
            CheckName(key);
            string type = property.Type.ToString();
            if (!names.Add(key) || property.Modifiers is not [{ Text: "public" }]
                || property.AccessorList?.Accessors is not [{ Keyword.Text: "get" }, { Keyword.Text: "set" }]
                || property.AccessorList.Accessors.Any(a => a.Modifiers.Count > 0 || a.Body is not null || a.ExpressionBody is not null))
                throw new ArgumentException($"Expected a unique public get/set property for {key}.");

            if (persistence && (key.ToLowerInvariant() is "scope" or "account" or "parentid" or "requestkey"
                || key is not ("Id" or "Revision") && key.ToLowerInvariant() is "id" or "revision"))
                throw new ArgumentException($"Reserved persistence property {key}.");

            if (key is "Id" or "Revision")
            {
                if (type != "long" || persistence && property.AttributeLists.Count != 0)
                    throw new ArgumentException($"{key} must be long.");

                continue;
            }

            AttributeSyntax[] attributes = property.AttributeLists.SelectMany(list => list.Attributes).ToArray();
            if (!attributes.Any(a => a.Name.ToString() == "Display" && a.ArgumentList?.Arguments.Any(arg =>
                arg.NameEquals?.Name.Identifier.Text == "AutoGenerateField" && arg.Expression.IsKind(SyntaxKind.TrueLiteralExpression)) == true))
            {
                if (persistence)
                    throw new ArgumentException($"Use a dedicated persistent model with Display(AutoGenerateField = true) on {key}.");

                continue;
            }

            if (key is "Edit" or "ToEntity" or "Valid" || key == name + "Dto" || key == name + "Draft")
                throw new ArgumentException($"Field {key} conflicts with a generated member.");

            if (type is not ("string" or "int" or "long" or "bool" or "decimal" or "DateOnly" or "DateTime"))
                throw new ArgumentException($"Unsupported field type for {key}.");

            foreach (AttributeSyntax attribute in attributes)
            {
                if (attribute.Name.ToString() is not ("Display" or "Required" or "StringLength" or "Range" or "EmailAddress" or "AllowedValues")
                    || attribute.ArgumentList?.Arguments.Any(a => a.Expression is not LiteralExpressionSyntax
                        && !(attribute.Name.ToString() == "Range" && a.Expression is TypeOfExpressionSyntax operand
                            && operand.Type.ToString() == type)) == true)
                    throw new ArgumentException($"Use supported annotations with literal arguments on {key}.");
            }

            if (type == "string" && (!attributes.Any(a => a.Name.ToString() == "Required")
                || !attributes.Any(a => a.Name.ToString() == "StringLength")))
                throw new ArgumentException($"Specify Required and StringLength on {key}.");

            int? length = null;
            if (persistence && type == "string")
            {
                AttributeSyntax limit = attributes.First(a => a.Name.ToString() == "StringLength");
                if (limit.ArgumentList?.Arguments.FirstOrDefault()?.Expression is not LiteralExpressionSyntax literal
                    || literal.Token.Value is not int size || size < 1)
                    throw new ArgumentException($"Specify a positive integer length for {key}.");

                length = size;
            }

            string validation = string.Join(", ", attributes.Select(a => a.WithoutTrivia().ToString()));
            fields.Add(new Field(key, type, validation, length));
        }

        if (!entity.Members.OfType<PropertyDeclarationSyntax>().Any(p => p.Identifier.Text == "Id")
            || !entity.Members.OfType<PropertyDeclarationSyntax>().Any(p => p.Identifier.Text == "Revision")
            || fields.Count > 32 || !fields.Any(field => field.Text))
            throw new ArgumentException("Use long Id and Revision plus 1–32 opted-in fields including a string.");

        return new Schema(name, space.Name.ToString(), fields.ToArray());
    }
}
