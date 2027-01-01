# CraftStarter

## Local developer portal

Run the UI in Development and open `/docs` at the UI address. The portal includes live Razor examples,
a theme editor, setup guides, service recipes and a searchable reference for the installed Craft.Blazor.CSS assembly.
Try `/docs/reference?q=OnMouseEnter` or `/docs/design`. Download craft.config.css to the UI's wwwroot and link it
after Craft.CSS in App.razor. Review any brand.css overrides. Preview changes are temporary.

The portal uses the application's existing Blazor circuit. Its content and navigation link are gated by the Development
environment. The source is included in Portal for customization. Keep production hosts in Production.

Install .NET 11, trust the local HTTPS certificate and run from this directory.

```sh
dotnet dev-certs https --trust
dotnet build
dotnet run --project AppHost
```

Open the dashboard link printed by Aspire. Keep the dashboard token private. Open the UI HTTPS endpoint, register and follow [UI account setup](UI/README.md). The API and UI also run as local processes without a container runtime. Open CraftStarter.slnx in Visual Studio and choose AppHost as startup project to use the IDE.

| Project | Responsibility |
| --- | --- |
| AppHost | Local orchestration, dashboard, API readiness and service references |
| UI | Blazor Server, Craft.CSS, Identity and account storage |
| Api | Authorized GET /api/services and public /health/live |
| Domain | ServiceOffering and IServiceCatalog with no hosting dependencies |
| Infrastructure | Sample in-memory catalog implementation. Replace it here to persist business data. |
| ServiceDefaults | Discovery, health checks, OTLP metrics and traces for both web processes |

## API trust boundary

The Blazor server checks the current account and catalog permission before issuing a one-minute, RS256-signed access token. It sends the token only to the named catalog client. The API checks the public key, issuer, audience, token type, expiry, permission and scope. A token can remain usable for up to 65 seconds including clock tolerance. No browser cookie or signing key is forwarded. The example uses one trusted issuer and one resource server. Use a dedicated authorization server and key rotation for a broader service ecosystem.

AppHost creates an ephemeral key pair for local development. Restarting it replaces the keys. Keep the dashboard and process environment private. See [UI administration](UI/README.md#administration) for operator commands and optional tenant configuration.

## Independent hosting

Publish Api and UI separately. Use a secure secret store to supply a base64-encoded PKCS#8 RSA private key to UI via `Catalog__SigningKey` and the matching base64-encoded DER SubjectPublicKeyInfo to Api via `Catalog__PublicKey`. Use a distinct key pair per deployment and at least 2048 bits. Configure both hosts with the same optional Tenant value. Keep private keys out of the API, source control and logs.

Set `Services__api__https__0` on the production UI to the trusted HTTPS API origin. Expose the API only behind HTTPS and restrict ingress to trusted services. Development uses loopback HTTP with `Services__api__http__0=http://localhost:5245` when running independently. Check /health/live and verify /api/services returns 401 without credentials, then sign in and verify Workspace loads the catalog.

The [enterprise workspace](UI/README.md#enterprise-workspace) stores personal orders, inbox messages and preferences in the UI's Identity database. Application settings are scoped to the deployment or tenant. The catalog remains a separate authenticated service. The work-order module demonstrates a server-side Blazor data boundary and does not expose an additional HTTP API.
