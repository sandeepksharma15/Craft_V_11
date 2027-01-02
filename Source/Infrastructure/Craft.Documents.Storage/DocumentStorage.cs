using System.Text.Json;
using Craft.Documents.Management;
using Microsoft.EntityFrameworkCore;

namespace Craft.Documents.Storage;

public sealed record DocumentRetention(TimeSpan MinimumAge);

public sealed record PendingPurge(Guid Id, int Number, int Revision);

public sealed record DocumentInfo(Guid Id, DocumentVersion Version, string FileName, long Bytes, string Sha256,
    int Revision, bool OnHold);

internal sealed class DocumentRow
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public required string Scope { get; set; }
    public required string Snapshot { get; set; }
    public Guid FileId { get; set; }
    public int Revision { get; set; } = 1;
    public bool Deleting { get; set; }
    public bool Deleted { get; set; }

    public DocumentInfo Read() => JsonSerializer.Deserialize<DocumentInfo>(Snapshot)!;

    public void Update(DocumentInfo next)
    {
        Revision++;
        Snapshot = JsonSerializer.Serialize(next with { Revision = Revision });
    }
}

public static class DocumentStorage
{
    public static void ConfigureDocuments(this ModelBuilder model)
    {
        model.Entity<DocumentRow>().HasKey(row => new { row.Id, row.Number });
        model.Entity<DocumentRow>().Property(row => row.Revision).IsConcurrencyToken();
    }
}
