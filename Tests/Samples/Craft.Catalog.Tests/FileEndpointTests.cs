using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Craft.Files;

namespace Craft.Catalog.Tests;

public sealed class FileEndpointTests
{
    [Fact]
    public async Task Files_TenantAuthorizedStreamingLifecycle()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        const string path = "/api/v1/catalog/files";
        byte[] bytes = [1, 2, 3];
        using ByteArrayContent content = new(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using HttpResponseMessage upload = await catalog.Client.PostAsync($"{path}?fileName=report.txt", content, token);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.True(upload.Headers.CacheControl?.NoStore);
        FileMetadata metadata = (await upload.Content.ReadFromJsonAsync<FileMetadata>(token))!;
        string filePath = $"{path}/{metadata.Id}";
        Assert.Equal(metadata, await catalog.Client.GetFromJsonAsync<FileMetadata>($"{filePath}/metadata", token));

        using (HttpResponseMessage download = await catalog.Client.GetAsync(filePath, HttpCompletionOption.ResponseHeadersRead, token))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal("application/octet-stream", download.Content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("report.txt", download.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            Assert.True(download.Headers.CacheControl?.NoStore);
            Assert.Equal("nosniff", Assert.Single(download.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync(token));
        }

        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Demo");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Demo", "2");
        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Tenant");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Tenant", "other");

        using HttpResponseMessage deniedDownload = await catalog.Client.GetAsync(filePath, token);
        using HttpResponseMessage deniedMetadata = await catalog.Client.GetAsync($"{filePath}/metadata", token);
        using HttpResponseMessage deniedDelete = await catalog.Client.DeleteAsync(filePath, token);
        Assert.Equal(HttpStatusCode.NotFound, deniedDownload.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deniedMetadata.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deniedDelete.StatusCode);

        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Demo");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Demo", "1");
        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Tenant");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Tenant", "main");
        using HttpResponseMessage deleted = await catalog.Client.DeleteAsync(filePath, token);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using HttpResponseMessage missing = await catalog.Client.GetAsync(filePath, token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Files_RequiresAuthorizationAndRejectsInvalidContent()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession anonymous = await CatalogSession.StartAsync(authenticated: false, cancellationToken: token);
        const string path = "/api/v1/catalog/files";
        using ByteArrayContent body = new([1]);
        using HttpResponseMessage unauthorized = await anonymous.Client.PostAsync($"{path}?fileName=a.txt", body, token);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        using HttpResponseMessage unauthorizedDownload = await anonymous.Client.GetAsync($"{path}/{Guid.NewGuid()}", token);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorizedDownload.StatusCode);

        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        using ByteArrayContent invalid = new([1]);
        using HttpResponseMessage rejected = await catalog.Client.PostAsync($"{path}?fileName=..%2Fa.txt", invalid, token);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains("files.file_name", await rejected.Content.ReadAsStringAsync(token));

        using ByteArrayContent oversized = new(new byte[1024 * 1024 + 1]);
        using HttpResponseMessage tooLarge = await catalog.Client.PostAsync($"{path}?fileName=a.txt", oversized, token);
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);
        Assert.Contains("files.size", await tooLarge.Content.ReadAsStringAsync(token));
    }
}
