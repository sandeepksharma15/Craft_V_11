# CraftStarter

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
| Api | Public read-only GET /api/services and /health/live |
| Domain | ServiceOffering and IServiceCatalog with no hosting dependencies |
| Infrastructure | Sample in-memory catalog implementation. Replace it here to persist business data. |
| ServiceDefaults | Discovery, health checks, OTLP metrics and traces for both web processes |

The protected workspace reads **public sample data** via the named catalog client. The API receives no browser cookies. To run independently, start Api and set `Services__api__http__0=http://localhost:5245` for UI. Configure trusted internal networking and TLS for deployment. Add audience-validated access tokens and endpoint policies before introducing private resources. Never assume a protected page protects its backend. Publish Api and UI separately. AppHost is for development orchestration.
