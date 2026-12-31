using System.ComponentModel.DataAnnotations;
using Craft.Blazor.Application;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using DomainRow = global::__Namespace__.__Entity__;

namespace CraftModules.__Entity__;

public sealed record __Entity__Dto(long Id, long Revision, __Parameters__)
{
    public __Entity__Draft Edit() => new()
    {
__Copy__
    };
}

public sealed class __Entity__Draft
{
__Fields__

    public DomainRow ToEntity(long id, long revision) => new()
    {
        Id = id,
        Revision = revision,
__Copy__
    };

    public bool Valid() => Validator.TryValidateObject(this, new ValidationContext(this), null, true);
}

internal static class __Entity__Query
{
    public static IQueryable<__Entity__Dto> Filter(IQueryable<__Entity__Dto> source, GridRequest request)
    {
        if (request.Page is < 1 or > 1000000 || request.PageSize is < 1 or > 100 || request.Search.Length > 200
            || request.Conditions.Count != 0 || request.Sort.Count > 1)
            throw new ArgumentException("Invalid grid request.");

        string term = request.Search.Trim().ToLowerInvariant();
        if (term.Length > 0)
            source = source.Where(row => __Search__);

        foreach ((string field, string value) in request.Filters)
        {
            if (value.Length > 200)
                throw new ArgumentException("Filter is too long.");

            string filter = value.Trim().ToLowerInvariant();
            source = field switch
            {
__Filters__
                _ => throw new ArgumentException("Unknown filter.")
            };
        }

        return source;
    }

    public static IQueryable<__Entity__Dto> Window(IQueryable<__Entity__Dto> source, GridRequest request, PageInfo page)
    {
        var query = new GridQuery<__Entity__Dto>(source);
        foreach (GridSort sort in request.Sort)
        {
            switch (sort.Field)
            {
__Sort__
                default:
                    throw new ArgumentException("Unknown sort field.");
            }
        }

        query.Sort(row => row.Id, descending: true);
        return query.Window(page);
    }
}
