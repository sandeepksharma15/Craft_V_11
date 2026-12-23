namespace Craft.Files;

public sealed record FileMetadata(Guid Id, string FileName, string UploadType, long SizeInBytes,
    string Sha256, DateTimeOffset UploadedAt);
