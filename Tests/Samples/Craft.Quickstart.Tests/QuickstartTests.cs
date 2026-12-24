using System.Net;
using System.Net.Http.Json;
using Craft.Core.Pagination;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Craft.QuerySpec;
using Craft.Quickstart.Hosting;
using Craft.Quickstart.Models;
using Mapster;
using MapsterMapper;

namespace Craft.Quickstart.Tests;

public sealed class QuickstartTests
{
    [Fact]
    public async Task Library_UsesRealTypedCrudSearchConcurrencyAndRestore()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using QuickstartHost host = await QuickstartHost.StartAsync(token);
        using HttpClient http = host.CreateClient("Librarian");
        IHttpQuerySoftDeleteService<BookDto, BookInput, BookInput> books = CreateService(http);

        HttpResult<BookDto> created = await books.CreateAsync(new("Architecture"), token);
        Assert.Equal(HttpStatusCode.Created, created.Response.StatusCode);
        BookDto book = created.Outcome.Value;
        Assert.True(book.Id > 0);
        Assert.NotNull(created.Response.ETag);

        _ = await books.CreateAsync(new("Photography", true), token);

        QueryRequest query = new QueryBuilder<BookDto>()
            .Where(row => row.IsRead, false)
            .OrderBy(row => row.Title)
            .SetPage(1, 1)
            .Build();
        HttpResult<Page<BookDto>> page = await books.SearchAsync(query, token);
        Assert.Equal(book.Id, Assert.Single(page.Outcome.Value.Items).Id);
        Assert.Equal(1, (await books.QueryCountAsync(query, token)).Outcome.Value);

        HttpResult<BookDto> loaded = await books.GetAsync(book.Id, cancellationToken: token);
        HttpResult<BookDto> updated = await books.UpdateAsync(book.Id, new("Architecture", true), loaded.Response.ETag, token);
        Assert.True(updated.Outcome.Value.IsRead);
        Assert.NotEqual(loaded.Response.ETag, updated.Response.ETag);
        Assert.Equal(HttpStatusCode.PreconditionFailed,
            (await books.DeleteAsync(book.Id, loaded.Response.ETag, token)).Response.StatusCode);

        HttpResult deleted = await books.DeleteAsync(book.Id, updated.Response.ETag, token);
        Assert.Equal(HttpStatusCode.NoContent, deleted.Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await books.GetAsync(book.Id, cancellationToken: token)).Response.StatusCode);

        HttpResult<BookDto> restored = await books.RestoreAsync(book.Id, deleted.Response.ETag, token);
        Assert.Equal(book.Id, restored.Outcome.Value.Id);
        Assert.True(restored.Outcome.Value.IsRead);

        string html = await http.GetStringAsync("library", token);
        Assert.Contains("<h1>My Library</h1>", html);
        Assert.Contains("<li>Architecture</li>", html);
    }

    [Fact]
    public async Task NativeRoleGate_ProtectsReadQueryAndWriteWithoutPermissionPackage()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using QuickstartHost host = await QuickstartHost.StartAsync(token);
        using HttpClient anonymous = host.CreateClient();
        using HttpClient reader = host.CreateClient("Reader");
        using HttpClient librarian = host.CreateClient("Librarian");

        Assert.Equal(HttpStatusCode.Unauthorized, (await CreateService(anonymous).SearchAsync(new QueryRequest(), token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateService(reader).GetPageAsync(cancellationToken: token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateService(reader).CreateAsync(new("Denied"), token)).Response.StatusCode);
        Assert.Empty((await CreateService(librarian).SearchAsync(new QueryRequest(), token)).Outcome.Value.Items);
        using HttpResponseMessage anonymousPage = await anonymous.GetAsync("library", token);
        using HttpResponseMessage readerPage = await reader.GetAsync("library", token);
        using HttpResponseMessage librarianPage = await librarian.GetAsync("library", token);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousPage.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, readerPage.StatusCode);
        Assert.Equal(HttpStatusCode.OK, librarianPage.StatusCode);

        using HttpResponseMessage invalid = await librarian.PostAsJsonAsync("api/books", new BookInput(""), token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private static IHttpQuerySoftDeleteService<BookDto, BookInput, BookInput> CreateService(HttpClient client)
        => new HttpQuerySoftDeleteService<BookDto, BookInput, BookInput>(client, "api/books", new Mapper(new TypeAdapterConfig()));
}
