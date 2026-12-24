using System.Linq.Expressions;
using Craft.Controllers;
using Craft.QuerySpec;
using Craft.Quickstart.Models;
using Craft.Repositories;
using MapsterMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Craft.Quickstart.Controllers;

[Authorize(Roles = "Librarian")]
public sealed class BooksController(IQueryRepository<Book> repository, IOptions<RepositoryOptions> options, IMapper mapper)
    : QuerySoftDeleteEntityController<Book, BookDto, BookInput, BookInput>(repository, options, mapper)
{
    private static readonly QueryPolicy<Book> _policy = new QueryPolicy<Book>()
        .Allow(nameof(BookDto.Title), book => book.Title, true, FilterOperator.Contains, FilterOperator.Equal)
        .Allow(nameof(BookDto.IsRead), book => book.IsRead, false, FilterOperator.Equal);

    protected override QueryPolicy<Book> QueryPolicy => _policy;

    protected override Expression<Func<Book, BookDto>> Projection
        => book => new BookDto(book.Id, book.Title, book.IsRead, null);

    protected override void ApplyUpdate(BookInput model, Book entity)
        => Mapper.Map(model, entity);
}
