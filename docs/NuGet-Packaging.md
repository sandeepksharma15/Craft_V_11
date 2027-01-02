# P4.1 — Package-based consumption

For ready-to-run Blazor projects, see the [starter kit](../Templates/README.md). The package job uses the same version to produce a separate `craft-starters` artifact with Visual Studio ZIPs and a .NET template package.

Craft remains a set of independently selectable libraries, not an umbrella package.
The 64 source projects produce packages with their existing project IDs. Samples,
test projects and test doubles are not shipped. All packages in one build use the
same version; the current provisional local version is `11.0.0-preview.1`. CI
uses a unique prerelease version per run/attempt and uploads an ordinary workflow
artifact after verification. Nothing in this workflow publishes to a NuGet feed,
creates a release, requires package-write credentials or signs packages.

## Pack from source for local use

Use a fresh checkout with the supported .NET 11 SDK (CI pins 11.0.101) and Python 3.
From its root:

```sh
dotnet build Craft_V_11.slnx --configuration Release -p:Version=11.0.0-preview.1
dotnet pack Craft_V_11.slnx --configuration Release --no-build --no-restore -p:Version=11.0.0-preview.1 -p:PackageOutputPath="$PWD/artifacts/packages"
python3 .github/scripts/verify-packages.py artifacts/packages 11.0.0-preview.1
python3 .github/scripts/verify-package-consumer.py artifacts/packages 11.0.0-preview.1
```

For PowerShell use `$PWD/artifacts/packages` inside double quotes as above, or use an
absolute directory. Use a fresh feed or a new prerelease version for each
different build. Never reuse the same ID and version for materially different
binaries; NuGet caches by package ID and version. If switching key configurations,
use a clean checkout (or remove previous build outputs and rebuild every project)
before packaging. The pack command's no-build path assumes the matching build.

## Start a consuming app

Use the packages from the validated local directory or the downloaded CI artifact.
In your application's own directory, pin the chosen version in normal package
references. For example:

```xml
<ItemGroup>
  <PackageReference Include="Craft.Controllers" Version="11.0.0-preview.1" />
  <PackageReference Include="Craft.HttpServices" Version="11.0.0-preview.1" />
  <PackageReference Include="Craft.Blazor.Primitives" Version="11.0.0-preview.1" />
</ItemGroup>
```

A data-only consumer instead needs Craft.Data and the relevant EF provider.
For a Blazor-only application, reference Craft.Blazor.Primitives with no service
registration. Ordinary native roles do not need Craft.Permissions.

Supply an app-local NuGet.Config with an absolute directory for the downloaded
packages and ordinary NuGet.org dependencies. Source mapping keeps Craft IDs
on the selected local feed; it also prevents accidental resolution from a
similarly named package on a public source:

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="craft-local" value="/absolute/path/to/craft-packages" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="craft-local">
      <package pattern="Craft.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

Restore using `dotnet restore --configfile NuGet.Config` and build normally.
When consuming a CI artifact, substitute the actual version from its filenames
for the local version shown above. Keep all directly referenced Craft packages
on the same release train. Applications choose their own host, database provider,
authentication, feature registrations and migrations as usual. See the
[Quickstart](../Samples/Craft.Quickstart/README.md) for the application source.

## Package verification

- Package zip and nuspec validation checks the complete source project set,
  package version, authors, repository, project README, existing license file,
  runtime assembly and declared dependency graph. The permission generator is
  an opt-in private analyzer in `analyzers/dotnet/cs`, not a runtime library.
- A fresh temporary directory outside the checkout receives the unchanged
  Quickstart source and xUnit v3 tests, replacing only its three direct Craft
  project references with exact package references. It uses a separate NuGet
  package cache, maps all Craft IDs to the local feed and verifies the resolved
  assets graph before running the two integration tests and executable.
- A separate opt-in probe verifies permission source generation, the existing
  transitive expression global usings via Craft.Data.Extensions and the
  Craft.Blazor browser asset in a published application. No analyzer assembly
  should appear in published runtime output.
- Package builds use the default compiled `long` key. The pack target rejects
  alternate `CraftDefaultKeyType` values; explicitly generic Guid and other
  supported contracts remain available. A consumer cannot change a compiled
  non-generic contract by setting a property in its project. Source builds
  with a different key configuration remain supported but cannot use the same
  package identity.

The source solution's independent tests continue to validate both hosting modes
and the optional infrastructure. The package-only Quickstart validates static SSR
and selected data/HTTP behavior; the probe verifies publish assets, not interactive
browser execution or every provider against every package. It is not a production
deployment, signing, public package feed or Native AOT validation.

Before public distribution, confirm the package namespace/ownership, the [MIT license](../LICENSE.txt)
and copyright in the packed output, [stable dependency checks](Readiness-Review.md#3-resolve-the-pdf-dependency-before-stable-publication), release
version, README links as rendered on the chosen feed, dependency advisories,
package signing and release policy. Keep secrets and deployment configuration
out of packages. Templates and scaffolding follow a validated package contract.

## Phase K stable rehearsal

CI also packs the solution with a stable version and promotes NU5104 to an error.
Reporting, Documents and the test fixtures use PdfPig 0.1.16. Keep stable rehearsal
output separate from the preview feed. For an actual release, build with the final
version in a clean checkout, verify the packages and run verify-package-consumer.py
against that same feed. Review advisory results, license and provenance, sign with
the release owner's approved identity and verify signatures before distribution.
A successful rehearsal does not publish packages or provide a signing identity.
