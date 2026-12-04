using System.Linq.Expressions;
using Craft.QuerySpec;
using Microsoft.EntityFrameworkCore;

namespace Craft.Repositories;

internal sealed class QueryLikeTranslator : ExpressionVisitor
{
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Method.DeclaringType != typeof(QueryFunctions))
            return base.VisitMethodCall(node);

        Expression functions = Expression.Property(null, typeof(EF), nameof(EF.Functions));
        Expression value = Visit(node.Arguments[0]);
        Expression pattern = Visit(node.Arguments[1]);
        Expression escape = Visit(node.Arguments[2]);

        return Expression.Call(typeof(DbFunctionsExtensions), nameof(DbFunctionsExtensions.Like), Type.EmptyTypes,
            functions, value, pattern, Expression.Coalesce(escape, Expression.Constant("\\")));
    }
}
