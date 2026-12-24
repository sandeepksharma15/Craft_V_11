using Craft.Data;
using Craft.Quickstart.Models;
using Microsoft.EntityFrameworkCore;

namespace Craft.Quickstart.Data;

public sealed class LibraryContext(DbContextOptions<LibraryContext> options) : CraftDbContext(options)
{
    public DbSet<Book> Books => Set<Book>();
}
