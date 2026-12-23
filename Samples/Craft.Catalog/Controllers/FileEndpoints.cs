using Craft.AspNetCore.Results;
using Craft.Core.Results;
using Craft.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Craft.Catalog.Controllers;

internal static class FileEndpoints
{
    internal static void MapCatalogFiles(this IEndpointRouteBuilder endpoints, string prefix = "/api/v1/catalog/files")
    {
        RouteGroupBuilder group = endpoints.MapGroup(prefix);
        group.RequireTenant();
        group.MapPost("/", UploadAsync)
            .Accepts<Stream>("application/octet-stream")
            .Produces<FileMetadata>(StatusCodes.Status201Created)
            .ProducesValidationProblem();
        group.MapGet("/{id:guid}/metadata", MetadataAsync)
            .Produces<FileMetadata>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/{id:guid}", DownloadAsync)
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Microsoft.AspNetCore.Http.IResult> UploadAsync(string fileName, HttpContext context,
        IFileService files, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        Result<FileMetadata> result = await files.UploadAsync(context.Request.Body, fileName, "documents", cancellationToken);

        return result.IsFailure ? result.ToHttpResult()
            : Results.Created($"{context.Request.Path.Value!.TrimEnd('/')}/{result.Value.Id}/metadata", result.Value);
    }

    private static async Task<Microsoft.AspNetCore.Http.IResult> MetadataAsync(Guid id, HttpContext context,
        IFileService files, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        return (await files.GetMetadataAsync(id, cancellationToken)).ToHttpResult();
    }

    private static async Task<Microsoft.AspNetCore.Http.IResult> DownloadAsync(Guid id, HttpContext context,
        IFileService files, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        Result<FileDownload> result = await files.OpenReadAsync(id, cancellationToken);
        if (result.IsFailure)
            return result.ToHttpResult();

        FileDownload download = result.Value;
        return Results.Stream(download.Content, "application/octet-stream", download.Metadata.FileName);
    }

    private static async Task<Microsoft.AspNetCore.Http.IResult> DeleteAsync(Guid id, HttpContext context,
        IFileService files, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        return (await files.DeleteAsync(id, cancellationToken)).ToHttpResult();
    }
}
