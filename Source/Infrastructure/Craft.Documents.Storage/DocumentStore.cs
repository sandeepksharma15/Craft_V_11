using System.Text.Json;
using Craft.Core.Results;
using Craft.Documents.Management;
using Craft.Files;
using Craft.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Craft.Documents.Storage;

/// <summary>Each command owns its context. Supply the trusted actor and matching file partition per operation.</summary>
public sealed class DocumentStore<TContext>(IDbContextFactory<TContext> factory, IFileService files,
    DocumentRetention retention, TimeProvider clock) where TContext : DbContext
{
    #region Methods

    public async Task<DocumentInfo> SubmitAsync(WorkflowActor owner, WorkflowActor reviewer,
        string title, string category, Stream content, string fileName, Guid? id = null,
        int previousNumber = 0, CancellationToken token = default)
    {
        await using TContext db = await factory.CreateDbContextAsync(token);
        DocumentVersion? previous = null;
        if (id.HasValue)
        {
            DocumentRow row = await FindAsync(db, owner, id.Value, previousNumber, token);
            previous = row.Read().Version;
        }
        else if (previousNumber != 0)
            throw new ArgumentException("A new document has no previous version.", nameof(previousNumber));

        DocumentVersion version = DocumentVersion.Submit(owner, reviewer, title, category,
            clock.GetUtcNow(), retention.MinimumAge, previous);
        Guid documentId = id ?? Guid.NewGuid();
        if (await db.Set<DocumentRow>().AnyAsync(r => r.Id == documentId && r.Number >= version.Number, token))
            throw new DbUpdateConcurrencyException("Reload the latest version.");

        Result<FileMetadata> uploaded = await files.UploadAsync(content, fileName, "documents", token);
        if (uploaded.IsFailure)
            throw new InvalidDataException(uploaded.Errors[0].Message);

        FileMetadata file = uploaded.Value;
        DocumentInfo info = new(documentId, version, file.FileName, file.SizeInBytes, file.Sha256, 1, false);
        db.Set<DocumentRow>().Add(new DocumentRow
        {
            Id = documentId,
            Number = version.Number,
            Scope = owner.Scope,
            FileId = file.Id,
            Snapshot = JsonSerializer.Serialize(info)
        });

        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException)
        {
            // A racing upload can win the version key. Never remove a possibly committed file.
            await using TContext check = await factory.CreateDbContextAsync(CancellationToken.None);
            if (!await check.Set<DocumentRow>().AnyAsync(r => r.FileId == file.Id, CancellationToken.None))
                await files.DeleteAsync(file.Id, CancellationToken.None);
            throw;
        }

        return info;
    }

    public async Task<DocumentInfo> DecideAsync(WorkflowActor reviewer, Guid id, int number,
        int revision, bool approve, string? reason = null, CancellationToken token = default)
    {
        await using TContext db = await factory.CreateDbContextAsync(token);
        DocumentRow row = await FindAsync(db, reviewer, id, number, token);
        DocumentInfo info = row.Read();
        DocumentVersion next = info.Version.Decide(reviewer, approve, clock.GetUtcNow(), reason);
        CheckRevision(row, revision);
        row.Update(info with { Version = next });
        await db.SaveChangesAsync(token);
        return row.Read();
    }

    public async Task<IReadOnlyList<DocumentInfo>> ListVersionsAsync(WorkflowActor actor, Guid id,
        CancellationToken token = default)
    {
        await using TContext db = await factory.CreateDbContextAsync(token);
        DocumentRow[] rows = await db.Set<DocumentRow>().AsNoTracking()
            .Where(r => r.Id == id && r.Scope == actor.Scope && !r.Deleting)
            .OrderByDescending(r => r.Number).ToArrayAsync(token);
        return rows.Where(r => r.Scope == actor.Scope).Select(r => r.Read())
            .Where(info => info.Version.CanRead(actor) || CanManage(actor)).ToArray();
    }

    public async Task<FileDownload> OpenAsync(WorkflowActor actor, Guid id, int number, CancellationToken token = default)
    {
        await using TContext db = await factory.CreateDbContextAsync(token);
        DocumentRow row = await FindAsync(db, actor, id, number, token);
        if (!row.Read().Version.CanRead(actor))
            throw new UnauthorizedAccessException();

        Result<FileDownload> result = await files.OpenReadAsync(row.FileId, token);
        return result.IsSuccess ? result.Value : throw new FileNotFoundException();
    }

    public async Task<DocumentPreview> PreviewAsync(WorkflowActor actor, Guid id, int number, CancellationToken token = default)
    {
        await using FileDownload file = await OpenAsync(actor, id, number, token);
        return await DocumentPreview.ReadAsync(file.Content, file.Metadata.FileName, token);
    }

    public async Task<DocumentInfo> SetHoldAsync(WorkflowActor actor, Guid id, int number, int revision,
        bool onHold, CancellationToken token = default)
    {
        if (!CanManage(actor))
            throw new UnauthorizedAccessException();

        await using TContext db = await factory.CreateDbContextAsync(token);
        DocumentRow row = await FindAsync(db, actor, id, number, token);
        CheckRevision(row, revision);
        row.Update(row.Read() with { OnHold = onHold });
        await db.SaveChangesAsync(token);
        return row.Read();
    }

    /// <summary>Review one trusted inventory page from the current file partition. Never removes objects.</summary>
    public async Task<IReadOnlyList<Guid>> FindUnlinkedUploadsAsync(WorkflowActor actor, string inventoryScope,
        IReadOnlyCollection<Guid> fileIds, TimeSpan grace, CancellationToken token = default)
    {
        if (!CanManage(actor) || string.IsNullOrWhiteSpace(inventoryScope) || actor.Scope != inventoryScope)
            throw new UnauthorizedAccessException();
        if (fileIds.Count > 100 || fileIds.Contains(Guid.Empty))
            throw new ArgumentException("Supply up to 100 valid file IDs.", nameof(fileIds));
        if (grace <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(grace));

        DateTimeOffset cutoff = clock.GetUtcNow() - grace;
        List<Guid> candidates = [];
        foreach (Guid id in fileIds.Distinct())
        {
            Result<FileMetadata> result = await files.GetMetadataAsync(id, token);
            if (result.IsFailure)
            {
                if (result.Errors.Any(error => error.Kind != ErrorKind.NotFound))
                    throw new IOException("Cannot verify upload metadata.");
                continue;
            }

            FileMetadata item = result.Value;
            if (item.Id == id && item.UploadType == "documents" && item.UploadedAt <= cutoff)
                candidates.Add(id);
        }

        if (candidates.Count == 0)
            return [];

        await using TContext db = await factory.CreateDbContextAsync(token);
        Guid[] linked = await db.Set<DocumentRow>().AsNoTracking()
            .Where(row => row.Scope == actor.Scope && candidates.Contains(row.FileId))
            .Select(row => row.FileId).ToArrayAsync(token);
        return candidates.Except(linked).ToArray();
    }

    public async Task<IReadOnlyList<PendingPurge>> ListPendingPurgesAsync(WorkflowActor actor,
        CancellationToken token = default)
    {
        if (!CanManage(actor))
            throw new UnauthorizedAccessException();

        await using TContext db = await factory.CreateDbContextAsync(token);
        var pending = await db.Set<DocumentRow>().AsNoTracking()
            .Where(r => r.Scope == actor.Scope && r.Deleting && !r.Deleted)
            .Select(r => new { r.Id, r.Number, r.Scope, r.Revision }).ToArrayAsync(token);
        return pending.Where(r => r.Scope == actor.Scope)
            .Select(r => new PendingPurge(r.Id, r.Number, r.Revision - 1)).ToArray();
    }

    /// <summary>Commit a tombstone before deleting content. Retry the original command after provider failure.</summary>
    public async Task PurgeAsync(WorkflowActor actor, Guid id, int number, int revision, CancellationToken token = default)
    {
        if (!CanManage(actor))
            throw new UnauthorizedAccessException();

        await using TContext db = await factory.CreateDbContextAsync(token);
        DocumentRow row = await FindAsync(db, actor, id, number, token, includeDeleting: true);
        if (row.Deleted)
            return;

        if (!row.Deleting)
        {
            CheckRevision(row, revision);
            DocumentInfo info = row.Read();
            if (info.OnHold || info.Version.Current.Assignee is not null || info.Version.RetainUntil > clock.GetUtcNow())
                throw new InvalidOperationException("This version is still protected.");

            row.Deleting = true;
            row.Revision++;
            await db.SaveChangesAsync(token);
        }

        Result result = await files.DeleteAsync(row.FileId, token);
        if (result.IsFailure && result.Errors.Any(error => error.Kind != ErrorKind.NotFound))
            throw new IOException("File deletion failed. Retry this purge.");

        row.Deleted = true;
        row.Revision++;
        await db.SaveChangesAsync(token);
    }

    private static bool CanManage(WorkflowActor actor)
        => !string.IsNullOrWhiteSpace(actor.Id) && actor.Can("documents.retain");

    private static void CheckRevision(DocumentRow row, int revision)
    {
        if (row.Revision != revision)
            throw new DbUpdateConcurrencyException("Reload the current document version.");
    }

    private static async Task<DocumentRow> FindAsync(TContext db, WorkflowActor actor, Guid id, int number,
        CancellationToken token, bool includeDeleting = false)
    {
        DocumentRow? row = await db.Set<DocumentRow>().SingleOrDefaultAsync(
            r => r.Id == id && r.Number == number && r.Scope == actor.Scope, token);
        if (row is null || row.Scope != actor.Scope || (row.Deleting && !includeDeleting))
            throw new UnauthorizedAccessException();

        return row;
    }

    #endregion
}
