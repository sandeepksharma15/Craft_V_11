using Craft.Core.Pagination;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.QuerySpec;
using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS.Http;

[CascadingTypeParameter(nameof(TEntity))]
public sealed class CraftQueryGrid<TEntity> : CraftGrid<TEntity> where TEntity : class
{
    private IHttpQueryService<TEntity>? _previousService;
    private Action<IQueryBuilder<TEntity>>? _previousBuilder;

    [Parameter, EditorRequired] public IHttpQueryService<TEntity> HttpService { get; set; } = default!;
    [Parameter] public Action<IQueryBuilder<TEntity>>? QueryBuilder { get; set; }

    protected override GridProvider<TEntity> Provider => FetchAsync;

    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(HttpService);
        if (ItemsProvider is not null)
            throw new InvalidOperationException("CraftQueryGrid uses HttpService as the provider.");

        if (!ReferenceEquals(_previousService, HttpService) || _previousBuilder != QueryBuilder)
        {
            _previousService = HttpService;
            _previousBuilder = QueryBuilder;
            InvalidateSource();
        }

        base.OnParametersSet();
    }

    public static QueryRequest BuildQuery(GridRequest request, Action<IQueryBuilder<TEntity>>? configure = null)
    {
        QueryBuilder<TEntity> query = new();
        configure?.Invoke(query);

        if (request.Search.Length > 0 && request.SearchFields.Count > 0)
        {
            query.Group(FilterLogic.Or, group =>
            {
                foreach (string field in request.SearchFields)
                    group.Where(field, request.Search, FilterOperator.Contains);
            });
        }

        foreach ((string field, string value) in request.Filters)
            query.Where(field, value, FilterOperator.Contains);

        if (request.Conditions.Count > 0)
        {
            query.Group(request.MatchAny ? FilterLogic.Or : FilterLogic.And, group =>
            {
                foreach (GridCondition condition in request.Conditions)
                {
                    if (condition.Operator == GridComparison.Between)
                    {
                        group.Group(FilterLogic.And, range =>
                        {
                            range.Where(condition.Field, condition.Value, FilterOperator.GreaterThanOrEqual);
                            range.Where(condition.Field, condition.UpperBound, FilterOperator.LessThanOrEqual);
                        });
                    }
                    else
                        group.Where(condition.Field, condition.Value, Enum.Parse<FilterOperator>(condition.Operator.ToString()));
                }
            });
        }

        foreach (GridSort sort in request.Sort)
            query.OrderBy(sort.Field, sort.Descending);

        return query.SetPage(request.Page, request.PageSize).Build();
    }

    private async Task<Page<TEntity>> FetchAsync(GridRequest request, CancellationToken token)
    {
        HttpResult<Page<TEntity>> result = await HttpService.SearchAsync(BuildQuery(request, QueryBuilder), token);

        if (result.Outcome.IsFailure)
            throw new HttpRequestException("Grid query failed.", null, result.Response.StatusCode);

        return result.Outcome.Value;
    }
}
