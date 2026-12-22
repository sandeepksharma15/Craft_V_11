# Craft.Utilities

Independent .NET 11 helpers for password generation, timing, retries, file operations,
text similarity, random selection, builders, observers and URL validation.

Register the password generator with `services.AddPasswordGeneratorService()` and inject
`IPasswordGeneratorService`. It generates cryptographically random passwords with a minimum
length of six and default length of eight; choose a suitable length for the application.

See [helper contracts](Helpers/README.md) for details and testing. Document extraction and
CommonMark-to-RTF conversion now live in optional [Craft.Documents](../../Infrastructure/Craft.Documents/README.md),
with their existing public namespaces. Ordinary utilities no longer reference document libraries.
Caching and file upload services are not shipped here; they are deferred infrastructure modules.
The legacy KeySafe service is retained for compatibility and needs a separate cryptography review;
do not adopt the configured-IV scheme for new designs.
