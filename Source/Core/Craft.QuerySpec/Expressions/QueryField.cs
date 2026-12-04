using System.Linq.Expressions;

namespace Craft.QuerySpec;

internal static class QueryField
{
    internal static string Path<T, TValue>(Expression<Func<T, TValue>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        Expression? expression = selector.Body;
        if (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion)
            expression = conversion.Operand;

        Stack<string> members = new();
        while (expression is MemberExpression member)
        {
            members.Push(member.Member.Name);
            expression = member.Expression;
        }

        if (expression != selector.Parameters[0] || members.Count == 0)
            throw new ArgumentException("Select a member path rooted in the query parameter.", nameof(selector));

        return string.Join('.', members);
    }
}
