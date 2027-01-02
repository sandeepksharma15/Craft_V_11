using System.Text;
using Craft.Core.Results;
using Craft.Documents.Management;
using Craft.Documents.Storage;
using Craft.Files;
using Craft.Workflow;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Documents.Tests;

public sealed class DocumentTests : IDisposable
{
    #region Fields

    private static readonly WorkflowActor Owner = new("west", "Sam", p => p == "documents.write");
    private static readonly WorkflowActor Reviewer = new("west", "Jo", p => p == "documents.review");
    private static readonly WorkflowActor Reader = new("west", "Pat", p => p == "documents.read");
    private static readonly WorkflowActor Manager = new("west", "Lee", p => p == "documents.retain");
    private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Clock _clock = new();
    private readonly ServiceProvider _provider;
    private readonly DocumentStore<Database> _store;
    private readonly FaultingFiles _files;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    #endregion

    #region Constructors

    public DocumentTests()
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContextFactory<Database>(options => options.UseSqlite(_connection));
        services.AddCraftLocalFiles(_root, options => options.UploadTypes["documents"] = new()
        {
            AllowedExtensions = [".txt", ".md"],
            MaximumBytes = 10000
        });
        _provider = services.BuildServiceProvider();
        IDbContextFactory<Database> factory = _provider.GetRequiredService<IDbContextFactory<Database>>();
        using Database db = factory.CreateDbContext();
        db.Database.EnsureCreated();
        _files = new(_provider.GetRequiredService<IFileService>());
        _store = new(factory, _files, new(TimeSpan.FromDays(30)), _clock);
    }

    #endregion

    #region Methods

    [Fact]
    public async Task ApprovalIsBoundToOneImmutableFile()
    {
        DocumentInfo first = await SubmitAsync("one");
        Assert.Empty(await _store.ListVersionsAsync(Reader, first.Id, Token));
        Assert.Equal("one", (await _store.PreviewAsync(Reviewer, first.Id, 1, Token)).Text);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.OpenAsync(Reader, first.Id, 1, Token));
        await _store.DecideAsync(Reviewer, first.Id, 1, 1, true, token: Token);
        DocumentInfo next = await SubmitAsync("two", first.Id, 1);
        Assert.NotEqual(first.Sha256, next.Sha256);
        Assert.Equal(1, Assert.Single(await _store.ListVersionsAsync(Reader, first.Id, Token)).Version.Number);
        Assert.Equal("one", (await _store.PreviewAsync(Reader, first.Id, 1, Token)).Text);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => SubmitAsync("stale", first.Id, 1));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.DecideAsync(Reviewer, first.Id, 2, 1, false, " ", Token));
        await _store.DecideAsync(Reviewer, first.Id, 2, 1, false, "Missing date", Token);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.OpenAsync(Reader, first.Id, 2, Token));
        IReadOnlyList<DocumentInfo> versions = await _store.ListVersionsAsync(Owner, first.Id, Token);
        Assert.Equal(2, versions.Count);
        Assert.Equal("Missing date", versions[0].Version.Current.Reason);
    }

    [Fact]
    public async Task AccessIsRecheckedAndVersionsCannotBypassReview()
    {
        DocumentInfo first = await SubmitAsync("secret");
        foreach (WorkflowActor actor in new[] { Reviewer with { Scope = "east" }, Reviewer with { Can = _ => false },
            Reviewer with { Id = "other" }, Owner with { Can = _ => false } })
        {
            Assert.Empty(await _store.ListVersionsAsync(actor, first.Id, Token));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.OpenAsync(actor, first.Id, 1, Token));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.DecideAsync(actor, first.Id, 1, 1, true, token: Token));
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => SubmitAsync("replace", first.Id, 1));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.PurgeAsync(Owner, first.Id, 1, 1, Token));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.OpenAsync(Manager, first.Id, 1, Token));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.SubmitAsync(Owner,
            Reviewer with { Id = Owner.Id }, "title", "type", Stream.Null, "self.txt", token: Token));
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.SubmitAsync(Owner,
            Reviewer, "title", "type", Stream.Null, "test.html", token: Token));
    }

    [Fact]
    public async Task ReconciliationOnlyReportsOldUnlinkedFilesInTheTrustedPartition()
    {
        DocumentInfo held = await SubmitAsync("retained");
        Guid linked = _files.UploadId;
        await _store.DecideAsync(Reviewer, held.Id, 1, 1, true, token: Token);
        await _store.SetHoldAsync(Manager, held.Id, 1, 2, true, Token);

        // Simulate interruption after the storage provider commits but before the metadata transaction.
        using MemoryStream stream = new("pending"u8.ToArray());
        Guid pending = (await _files.UploadAsync(stream, "pending.txt", "documents", Token)).Value.Id;
        Guid[] inventory = [linked, pending, pending];
        TimeSpan grace = TimeSpan.FromHours(1);
        Assert.Empty(await _store.FindUnlinkedUploadsAsync(Manager, "west", inventory, grace, Token));
        _clock.Now = _clock.Now.AddDays(2);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _store.FindUnlinkedUploadsAsync(Reader, "west", inventory, grace, Token));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _store.FindUnlinkedUploadsAsync(Manager, "east", inventory, grace, Token));
        Assert.Equal([pending], await _store.FindUnlinkedUploadsAsync(Manager, "west", inventory, grace, Token));
        Assert.False((await _files.GetMetadataAsync(pending, Token)).IsFailure);
        Assert.False((await _files.GetMetadataAsync(linked, Token)).IsFailure);
    }

    [Fact]
    public async Task HoldsProtectExpiredFilesAndInterruptedPurgeCanResume()
    {
        DocumentInfo first = await SubmitAsync("retained");
        Guid id = first.Id;
        await _store.DecideAsync(Reviewer, id, 1, 1, true, token: Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.PurgeAsync(Manager, id, 1, 2, Token));
        await _store.SetHoldAsync(Manager, id, 1, 2, true, Token);
        _clock.Now = first.Version.RetainUntil;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _store.PurgeAsync(Manager, id, 1, 2, Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.PurgeAsync(Manager, id, 1, 3, Token));
        await _store.SetHoldAsync(Manager, id, 1, 3, false, Token);
        _files.Offline = true;
        await Assert.ThrowsAsync<IOException>(() => _store.PurgeAsync(Manager, id, 1, 4, Token));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _store.OpenAsync(Owner, id, 1, Token));
        PendingPurge pending = Assert.Single(await _store.ListPendingPurgesAsync(Manager, Token));
        Assert.Equal(new PendingPurge(id, 1, 4), pending);
        Assert.Empty(await _store.ListPendingPurgesAsync(Manager with { Scope = "east" }, Token));
        _files.Offline = false;
        await _store.PurgeAsync(Manager, id, 1, 4, Token);
        await _store.PurgeAsync(Manager, id, 1, 4, Token);
        Assert.Empty(await _store.ListPendingPurgesAsync(Manager, Token));
        Assert.True((await _files.GetMetadataAsync(_files.LastId, Token)).IsFailure);
        Assert.Empty(await _store.ListVersionsAsync(Manager, id, Token));
    }

    [Fact]
    public async Task PreviewIsBoundedAndDoesNotInterpretMarkup()
    {
        string body = "<script>" + new string('x', 4087) + "😀";
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(body));
        DocumentPreview preview = await DocumentPreview.ReadAsync(stream, "Notes.MD", Token);
        Assert.True(preview.Truncated);
        Assert.Equal(body[..4095], preview.Text);
        Assert.True(stream.CanRead);
        await Assert.ThrowsAsync<NotSupportedException>(() => DocumentPreview.ReadAsync(stream, "test.html", Token));
        using MemoryStream invalid = new([255]);
        await Assert.ThrowsAsync<DecoderFallbackException>(() => DocumentPreview.ReadAsync(invalid, "test.txt", Token));
    }

    private async Task<DocumentInfo> SubmitAsync(string text, Guid? id = null, int previous = 0)
    {
        using MemoryStream content = new(Encoding.UTF8.GetBytes(text));
        return await _store.SubmitAsync(Owner, Reviewer, "Travel policy", "Policy", content, "travel.txt", id, previous, Token);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }

    #endregion

    private sealed class Database(DbContextOptions<Database> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder builder) => builder.ConfigureDocuments();
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FaultingFiles(IFileService files) : IFileService
    {
        public bool Offline { get; set; }
        public Guid LastId { get; private set; }

        public Guid UploadId { get; private set; }

        public async Task<Result<FileMetadata>> UploadAsync(Stream content, string fileName, string uploadType,
            CancellationToken cancellationToken = default)
        {
            Result<FileMetadata> result = await files.UploadAsync(content, fileName, uploadType, cancellationToken);
            if (!result.IsFailure)
                UploadId = result.Value.Id;
            return result;
        }

        public Task<Result<FileMetadata>> GetMetadataAsync(Guid id, CancellationToken cancellationToken = default)
            => files.GetMetadataAsync(id, cancellationToken);

        public Task<Result<FileDownload>> OpenReadAsync(Guid id, CancellationToken cancellationToken = default)
            => files.OpenReadAsync(id, cancellationToken);

        public Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            LastId = id;
            return Offline ? throw new IOException() : files.DeleteAsync(id, cancellationToken);
        }
    }
}
