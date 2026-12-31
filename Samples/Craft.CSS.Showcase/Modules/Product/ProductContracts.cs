using System.ComponentModel.DataAnnotations;
using Craft.Blazor.Application;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using DomainRow = global::CraftModules.Product.Product;

namespace CraftModules.Product;

public sealed record ProductDto(long Id, long Revision, string Name, string Category, decimal UnitPrice, bool Active)
{
    public ProductDraft Edit() => new()
    {
        Name = this.Name,
        Category = this.Category,
        UnitPrice = this.UnitPrice,
        Active = this.Active
    };
}

public sealed class ProductDraft
{
    [Display(AutoGenerateField = true), Required, StringLength(100)]
    public string Name { get; set; } = "";

    [Display(AutoGenerateField = true), Required, StringLength(60)]
    public string Category { get; set; } = "";

    [Display(AutoGenerateField = true), Range(typeof(decimal), "0", "1000000")]
    public decimal UnitPrice { get; set; }

    [Display(AutoGenerateField = true)]
    public bool Active { get; set; }

    public DomainRow ToEntity(long id, long revision) => new()
    {
        Id = id,
        Revision = revision,
        Name = this.Name,
        Category = this.Category,
        UnitPrice = this.UnitPrice,
        Active = this.Active
    };

    public bool Valid() => Validator.TryValidateObject(this, new ValidationContext(this), null, true);
}

internal static class ProductQuery
{
    public static IQueryable<ProductDto> Filter(IQueryable<ProductDto> source, GridRequest request)
    {
        if (request.Page is < 1 or > 1000000 || request.PageSize is < 1 or > 100 || request.Search.Length > 200
            || request.Conditions.Count != 0 || request.Sort.Count > 1)
            throw new ArgumentException("Invalid grid request.");

        string term = request.Search.Trim().ToLowerInvariant();
        if (term.Length > 0)
            source = source.Where(row => row.Name.ToLower().Contains(term) || row.Category.ToLower().Contains(term));

        foreach ((string field, string value) in request.Filters)
        {
            if (value.Length > 200)
                throw new ArgumentException("Filter is too long.");

            string filter = value.Trim().ToLowerInvariant();
            source = field switch
            {
                "Name" => source.Where(row => row.Name.ToLower().Contains(filter)),
                "Category" => source.Where(row => row.Category.ToLower().Contains(filter)),
                _ => throw new ArgumentException("Unknown filter.")
            };
        }

        return source;
    }

    public static IQueryable<ProductDto> Window(IQueryable<ProductDto> source, GridRequest request, PageInfo page)
    {
        var query = new GridQuery<ProductDto>(source);
        foreach (GridSort sort in request.Sort)
        {
            switch (sort.Field)
            {
                case "Name":
                    query.Sort(row => row.Name, sort.Descending);
                    break;
                case "Category":
                    query.Sort(row => row.Category, sort.Descending);
                    break;
                case "Active":
                    query.Sort(row => row.Active, sort.Descending);
                    break;
                default:
                    throw new ArgumentException("Unknown sort field.");
            }
        }

        query.Sort(row => row.Id, descending: true);
        return query.Window(page);
    }
}
