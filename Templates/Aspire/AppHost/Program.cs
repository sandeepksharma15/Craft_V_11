var builder = DistributedApplication.CreateBuilder(args);
var api = builder.AddDotnetProject("api", "../Api/Api.csproj")
    .WithHttpHealthCheck("/health/live");

builder.AddDotnetProject("ui", "../UI/UI.csproj")
    .WithExternalHttpEndpoints()
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();
