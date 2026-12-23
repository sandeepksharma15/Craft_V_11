namespace Craft.Files;

/// <summary>The caller owns Content and must dispose it or transfer ownership to the HTTP response.</summary>
public sealed record FileDownload(FileMetadata Metadata, Stream Content) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
