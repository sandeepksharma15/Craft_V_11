# Craft.Permissions.Generators

Optional Roslyn source generator for the [Craft.Permissions](../Craft.Permissions/README.md)
code-defined permission catalog. Add the runtime contracts and the analyzer at
the same Craft package version. Keep the analyzer private to the compiling project:

```xml
<PackageReference Include="Craft.Permissions" Version="11.0.0-preview.1" />
<PackageReference Include="Craft.Permissions.Generators" Version="11.0.0-preview.1"
                  PrivateAssets="all" />
```

Declare a static partial class with the PermissionResource attribute. The generator
emits canonical permission constants and Craft.Generated.GeneratedPermissionCatalog.
The analyzer does not become a runtime assembly or install storage, administration
or authentication. Consumers may also declare permission definitions directly.
