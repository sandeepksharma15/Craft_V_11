using Domain;

namespace Infrastructure;

public sealed class ServiceCatalog : IServiceCatalog
{
    public IReadOnlyList<ServiceOffering> List() =>
    [
        new("Equipment", "Request a device or replacement accessory."),
        new("Facilities", "Arrange workspace access or report a repair.")
    ];
}
