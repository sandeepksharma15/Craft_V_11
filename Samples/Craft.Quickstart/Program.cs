using Craft.Core.Pagination;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Craft.QuerySpec;
using Craft.Quickstart.Hosting;
using Craft.Quickstart.Models;
using Mapster;
using MapsterMapper;

await using QuickstartHost host = await QuickstartHost.StartAsync();
using HttpClient http = host.CreateClient("Librarian");
IMapper mapper = new Mapper(new TypeAdapterConfig());
IHttpQuerySoftDeleteService<BookDto, BookInput, BookInput> books =
    new HttpQuerySoftDeleteService<BookDto, BookInput, BookInput>(http, "api/books", mapper);

HttpResult<BookDto> created = await books.CreateAsync(new BookInput("A book to read"));
QueryRequest query = new QueryBuilder<BookDto>()
    .Where(book => book.IsRead, false)
    .OrderBy(book => book.Title)
    .Build();
HttpResult<Page<BookDto>> found = await books.SearchAsync(query);
BookDto book = found.Outcome.Value.Items.Single();

HttpResult<BookDto> loaded = await books.GetAsync(book.Id);
HttpResult<BookDto> updated = await books.UpdateAsync(book.Id, new BookInput(book.Title, true), loaded.Response.ETag);
HttpResult deleted = await books.DeleteAsync(book.Id, updated.Response.ETag);
HttpResult<BookDto> restored = await books.RestoreAsync(book.Id, deleted.Response.ETag);

Console.WriteLine($"Created book {created.Outcome.Value.Id}: {book.Title}");
Console.WriteLine($"Read status after update and restoration: {restored.Outcome.Value.IsRead}");
