using Craft.Core.Pagination;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Blazor.Application.Tests;

public sealed class ApplicationTests
{
    private static readonly WorkspaceSnapshot Data = new(new WorkspaceSettings("Test"), new Appearance(),
        [new InboxItem(3, "Local", false), new InboxItem(7, "Read", true)], ["read"]);

    [Fact]
    public void RegisteredPagesRespectPermissionsBeforeConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Workspace:Navigation:custom:Position"] = "1",
            ["Workspace:Navigation:custom:Title"] = "Custom",
            ["Workspace:Navigation:settings:Title"] = "Public",
            ["Workspace:Translations:ar:Custom"] = "خاص",
            ["Workspace:Language"] = "ar-EG"
        }).Build();
        var text = new ApplicationText(configuration);
        WorkspaceMenu menu = new ApplicationBuilder().AddModule<TestModule>().Build();
        Destination[] pages = menu.Visible(Data, configuration, text);

        Assert.Equal(typeof(ApplicationActions), pages[0].Component);
        Assert.Equal("خاص", pages[0].Title);
        Assert.Equal("rtl", text.Direction);
        Assert.DoesNotContain(pages, page => page.Section == "settings");
        Assert.False(Data.Can("READ"));
        text.UseCulture("en");
        Assert.Equal("ltr", text.Direction);
        Assert.Equal("Custom", menu.Visible(Data, configuration, text)[0].Title);
    }

    [Theory]
    [InlineData("https://example.org")]
    [InlineData("//example.org")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/root")]
    public void LinksStayWithinApplication(string href)
        => Assert.Throws<ArgumentException>(() => new ApplicationBuilder().AddLink("external", "Group", "Page", href));

    [Fact]
    public void DuplicateSectionsAndRegistrationsFailAtStartup()
    {
        Assert.Throws<ArgumentException>(() => new ApplicationBuilder().AddLink("Overview", "Group", "Page", "page"));
        IServiceCollection services = new ServiceCollection().AddCraftApplication<TestStore>();
        Assert.Throws<InvalidOperationException>(() => services.AddCraftApplication<TestStore>());
    }

    [Fact]
    public void WindowsRequireStableOrderAndBoundedSize()
    {
        var query = new GridQuery<int>(new[] { 6, 1, 2, 5, 4, 3 }.AsQueryable());
        var page = new PageInfo(2, 2, 6);
        Assert.Throws<InvalidOperationException>(() => query.Window(page));
        query.Sort(value => value % 2);
        query.Sort(value => value, descending: true);
        Assert.Equal([2, 5], query.Window(page).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => query.Window(new PageInfo(1, 251, 300)));
    }

    [Fact]
    public async Task NotificationsUseIndependentReadCursors()
    {
        var store = new TestStore();
        var source = new TestSource();
        var session = new WorkspaceSession(store, [source]);
        WorkspaceSnapshot? snapshot = await session.LoadAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(snapshot);
        Assert.Equal("extra", snapshot.Inbox.Last().Source);
        Assert.True(await session.MarkReadAsync(snapshot, TestContext.Current.CancellationToken));
        Assert.Equal(new MarkRead(3), store.Change);
        Assert.Equal(12, source.Through);
    }

    [Fact]
    public async Task PagedInboxMarksHiddenUnreadThroughSnapshotAndKeepsSourceCursorsIndependent()
    {
        var store = new TestStore();
        var source = new TestSource();
        var session = new WorkspaceSession(store, [source]);
        WorkspaceSnapshot snapshot = Data with
        {
            Inbox = [new InboxItem(5, "Older", true), new InboxItem(12, "External", false) { Source = "extra" }],
            Window = new InboxWindow(9, 30, null)
        };
        Assert.Equal(31, snapshot.UnreadCount);
        Assert.True(await session.MarkReadAsync(snapshot, TestContext.Current.CancellationToken));
        Assert.Equal(new MarkRead(9), store.Change);
        Assert.Equal(12, source.Through);
    }

    [Fact]
    public async Task DeniedWorkspaceDoesNotQueryAdditionalSources()
    {
        var source = new TestSource();
        var session = new WorkspaceSession(new TestStore { Allowed = false }, [source]);
        Assert.Null(await session.LoadAsync(TestContext.Current.CancellationToken));
        Assert.False(source.Loaded);
        Assert.Throws<ArgumentException>(() => new WorkspaceSession(new TestStore(), [source, source]));
    }

    private sealed class TestModule : IApplicationModule
    {
        public void Register(ApplicationBuilder builder)
            => builder.AddPage<ApplicationActions>("custom", "Work", "Test", permission: "read");
    }

    private sealed class TestStore : IWorkspaceStore
    {
        public bool Allowed { get; init; } = true;
        public WorkspaceChange? Change { get; private set; }

        public Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token)
            => Task.FromResult(Allowed ? Data : null);

        public Task<bool> ApplyAsync(WorkspaceChange change, CancellationToken token)
        {
            Change = change;
            return Task.FromResult(true);
        }
    }

    private sealed class TestSource : INotificationSource
    {
        public string Name => "extra";
        public bool Loaded { get; private set; }
        public long Through { get; private set; }

        public Task<IReadOnlyList<InboxItem>> LoadAsync(CancellationToken token)
        {
            Loaded = true;
            return Task.FromResult<IReadOnlyList<InboxItem>>([new InboxItem(12, "External", false)]);
        }

        public Task MarkReadAsync(long through, CancellationToken token)
        {
            Through = through;
            return Task.CompletedTask;
        }
    }
}
