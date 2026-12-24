using Craft.Controllers;
using Craft.Data;
using Craft.Quickstart.Controllers;
using Craft.Quickstart.Data;
using Craft.Quickstart.Models;
using Craft.Repositories;
using Mapster;
using Microsoft.EntityFrameworkCore;

namespace Craft.Quickstart.Hosting;

public static class LibraryRegistration
{
    public static IMvcBuilder AddLibrary(this IServiceCollection services, Action<DbContextOptionsBuilder> configureProvider)
    {
        services.AddCraftDbContext<LibraryContext>(configureProvider, features => features.UseSoftDelete().UseConcurrency());
        services.AddCraftRepositories<LibraryContext>(repositories => repositories.AddQuery<Book>());

        return services.AddCraftControllers(mapping =>
        {
            mapping.NewConfig<BookInput, Book>()
                .IgnoreNonMapped(true)
                .Map(book => book.Title, input => input.Title)
                .Map(book => book.IsRead, input => input.IsRead);
            mapping.NewConfig<Book, BookDto>()
                .Map(dto => dto.ETag, book => ConcurrencyTags.Get(book));
        }).AddApplicationPart(typeof(BooksController).Assembly);
    }
}
