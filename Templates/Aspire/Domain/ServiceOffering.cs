namespace Domain;

public sealed record ServiceOffering(string Name, string Description);

public interface IServiceCatalog
{
    IReadOnlyList<ServiceOffering> List();
}
