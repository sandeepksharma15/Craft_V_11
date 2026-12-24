using Craft.Domain.Abstractions;
using Craft.Repositories;
using Mapster;
using MapsterMapper;
using Craft.Testing.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Controllers.Tests;

public class ContractTests
{
    [Fact]
    public void Construction_ValidatesDependenciesAndSupportsDefaultKeyAliases()
    {
        var options = Options.Create(new RepositoryOptions()); var repository = new Stub();
        Assert.Throws<ArgumentNullException>(() => new Read(null!, options));
        Assert.Throws<ArgumentNullException>(() => new Read(repository, null!));
        Assert.Throws<ArgumentException>(() => new Read(repository, Options.Create(new RepositoryOptions { MaximumPageSize = 0 })));
        Assert.Throws<ArgumentException>(() => new Read(repository, Options.Create(new RepositoryOptions { MaximumBatchSize = 0 })));
        Assert.Throws<ArgumentNullException>(() => new NullMapper(repository, options));
        Assert.NotNull(new Read(repository, options)); Assert.NotNull(new Change(repository, options)); Assert.NotNull(new Soft(repository, options));
        Assert.Throws<ArgumentNullException>(() => ControllerRegistration.AddCraftControllers(null!));
        Assert.Throws<ArgumentNullException>(() => ConcurrencyTags.Get(null!));
        Assert.Throws<InvalidOperationException>(() => ConcurrencyTags.Get(new Item()));
    }

    [Fact]
    public void Registration_WithMappingUsesLocalConfigurationAndScopedMapper()
    {
        ServiceCollection services = new();
        services.AddCraftControllers(mapping => mapping.NewConfig<Input, Item>()
            .IgnoreNonMapped(true).Map(destination => destination.Name, source => source.Name));
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();

        IMapper mapper = first.ServiceProvider.GetRequiredService<IMapper>();
        Assert.Same(mapper, first.ServiceProvider.GetRequiredService<IMapper>());
        Assert.NotSame(mapper, second.ServiceProvider.GetRequiredService<IMapper>());
        Assert.NotSame(TypeAdapterConfig.GlobalSettings, provider.GetRequiredService<TypeAdapterConfig>());
        Item item = mapper.Map<Input, Item>(new Input("allowed") { Id = 23, IsDeleted = true });
        Assert.Equal("allowed", item.Name);
        Assert.Equal(0, item.Id);
        Assert.False(item.IsDeleted);

        Assert.Throws<ArgumentNullException>(() => ControllerRegistration.AddCraftControllers(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCraftControllers(null!));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftControllers(_ => { }));

        ServiceCollection custom = new();
        custom.AddScoped<IMapper>(_ => mapper);
        Assert.Throws<InvalidOperationException>(() => custom.AddCraftControllers(_ => { }));
        Assert.NotNull(custom.AddCraftControllers());
    }

    [Fact]
    public void ExceptionMapper_OnlyClassifiesEfConcurrency()
    {
        ControllerExceptionMapper mapper = new();

        Assert.Null(mapper.Map(new OperationCanceledException()));
        Assert.Equal(412, mapper.Map(new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException())?.Status);
    }

    [Fact]
    public void VersionOnlyEntities_UseOriginalVersionPreconditions()
    {
        var entity = new VersionRow { Version = 42 };
        Assert.Equal("\"v:42\"", ConcurrencyTags.Get(entity));
        Assert.Null(ConcurrencyTags.Validate(entity, "\"v:42\""));
        Assert.Equal(428, ConcurrencyTags.Validate(entity, null));
        Assert.Equal(412, ConcurrencyTags.Validate(entity, "\"v:41\""));
        entity.Version = 0;
        Assert.Throws<InvalidOperationException>(() => ConcurrencyTags.Get(entity));
    }

    [NonController]
    private sealed class NullMapper(IReadRepository<Row> repository, IOptions<RepositoryOptions> options)
        : EntityReadController<Row, string>(repository, options, null!);

    private sealed class VersionRow : IHasVersion { public long Version { get; set; } }
    private sealed class Row : IEntity, ISoftDelete { public KeyType Id { get; set; } public bool IsDeleted { get; set; } }
    private sealed class Stub : RepositoryStub<Row>;
    [NonController]
    private sealed class Read(IReadRepository<Row> repository, IOptions<RepositoryOptions> options) : EntityReadController<Row, string>(repository, options, new Mapper(new TypeAdapterConfig()))
    { protected override string MapResponse(Row entity) => "row"; }
    [NonController]
    private sealed class Change(IRepository<Row> repository, IOptions<RepositoryOptions> options) : EntityController<Row, string, Input, Input>(repository, options, new Mapper(new TypeAdapterConfig()))
    {
        protected override string MapResponse(Row entity) => "row";
        protected override Row CreateEntity(Input model) => new();
        protected override void ApplyUpdate(Input model, Row entity) { }
    }
    [NonController]
    private sealed class Soft(IRepository<Row> repository, IOptions<RepositoryOptions> options) : SoftDeleteEntityController<Row, string, Input, Input>(repository, options, new Mapper(new TypeAdapterConfig()))
    {
        protected override string MapResponse(Row entity) => "row";
        protected override Row CreateEntity(Input model) => new();
        protected override void ApplyUpdate(Input model, Row entity) { }
    }
}
