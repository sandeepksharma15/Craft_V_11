using CraftDesk;

namespace CraftModules.__Entity__;

internal sealed class __Entity__Client(CatalogClient api)
    : RecordClient<__Entity__Dto, __Entity__Draft>(api, "__Key__");
