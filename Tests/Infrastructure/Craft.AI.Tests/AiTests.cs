using System.Net;
using System.Text;
using System.Text.Json;
using Craft.AI.Documents;
using Craft.AI.OpenAI;
using Craft.AI.Search;
using Craft.Documents.Storage;
using Craft.Files;
using Craft.Search;
using Craft.Search.Advanced;
using Craft.Workflow;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.AI.Tests;

public sealed class AiTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly AiActor Actor = new("west", "Sam", _ => true);

    [Fact]
    public async Task CompatibleEndpointsUseChatAndEmbeddingContracts()
    {
        var transport = new Capture();
        using HttpClient http = new(transport);
        AiProvider local = OpenAiProvider.Create(new("http://127.0.0.1:4444/v1"), "chat", "embed", httpClient: http);
        Assert.False(local.Hosted);
        var ledger = new MemoryAiLedger();
        var session = new AiSession(Actor, local, ledger);
        Assert.Equal("Answer", (await session.ChatAsync("Hello", token: Token)).Text);
        SearchVector vector = await new AiSearchEmbedder(session, "embed-v1").EmbedAsync("Sample", Token);
        Assert.Equal(2, vector.Values.Length);
        Assert.Equal(2, ledger.Read(session.Account).Calls);
        Assert.True(ledger.Read(session.Account).ReportedTokens >= 5);
        Assert.Contains("/v1/chat/completions", transport.Paths);
        Assert.Contains("/v1/embeddings", transport.Paths);
        Assert.Throws<ArgumentException>(() => OpenAiProvider.Create(new("http://remote.test/v1"), "chat"));

        AiProvider cloud = OpenAiProvider.Create(new("https://example.test/v1"), "chat", apiKey: "test", httpClient: http);
        var restricted = new AiSession(Actor with { Can = p => p != "ai.cloud" }, cloud, ledger);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => restricted.ChatAsync("Secret", token: Token));
        AiProvider proxy = OpenAiProvider.CreateHosted(new("http://localhost/v1"), "chat", httpClient: http);
        var forwarded = new AiSession(Actor with { Can = p => p != "ai.cloud" }, proxy, ledger);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => forwarded.ChatAsync("Secret", token: Token));
        Assert.Equal(2, transport.Paths.Count);
        Assert.Equal("Answer", (await new AiSession(Actor, cloud, ledger).ChatAsync("Hi", token: Token)).Text);
    }

    [Theory]
    [InlineData("界")]
    [InlineData("a")]
    [InlineData("ع")]
    [InlineData("🌎")]
    public async Task GroundingAccountsForEncodedMessagesWithoutLosingText(string glyph)
    {
        using var chat = new Chat();
        var ledger = new MemoryAiLedger();
        string text = string.Concat(Enumerable.Repeat(glyph, glyph.Length == 1 ? 4096 : 500));
        AiSource[] sources = [new("west", new("1", new string('T', 200)), text), new("west", new("2", "B"), "Second")];
        var session = new AiSession(Actor, new(chat), ledger);
        AiAnswer answer = await session.GroundAsync("Read", sources, Token);
        Assert.Equal(2, answer.Sources.Count);
        using JsonDocument json = JsonDocument.Parse(chat.Messages[1].Text);
        Assert.Equal(text, json.RootElement[0].GetProperty("Text").GetString());
        int size = chat.Messages.Sum(message => message.Text.Length);
        var exact = new AiSession(Actor, new(chat), ledger, new(MaxInputCharacters: size));
        await exact.GroundAsync("Read", sources, Token);
        AiContextTooLargeException error = await Assert.ThrowsAsync<AiContextTooLargeException>(() =>
            exact.GroundAsync("Read!", sources, Token));
        Assert.Equal(size + 1, error.RequiredCharacters);
        Assert.Equal(2, ledger.Read(session.Account).Calls);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task QuotasAreAtomicAndFailuresCount()
    {
        var ledger = new MemoryAiLedger();
        using var chat = new Chat();
        var session = new AiSession(Actor, new(chat, false), ledger, new(2, 100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ChatAsync("Hello", token: new(true)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.ChatAsync(new string('x', 101), token: Token));
        chat.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => session.ChatAsync("Hello", token: Token));
        chat.Fail = false;
        Task<bool>[] attempts = Enumerable.Range(1, 8).Select(_ => Task.Run(async () =>
        {
            try
            {
                await session.ChatAsync("hello", token: Token);
                return true;
            }
            catch (AiBudgetExceededException)
            {
                return false;
            }
        }, Token)).ToArray();
        Assert.Single(await Task.WhenAll(attempts), accepted => accepted);
        Assert.Equal(new AiUsage(2, 10, 7, 1), ledger.Read(session.Account));
        var other = new AiSession(Actor with { Scope = "east" }, new(chat, false), ledger);
        Assert.Equal(0, ledger.Read(other.Account).Calls);
    }

    [Fact]
    public async Task StructuredOutputRequiresHostValidation()
    {
        using var chat = new Chat { Reply = "{\"days\":30}" };
        var session = new AiSession(Actor, new(chat), new MemoryAiLedger());
        Deadline result = await session.StructuredAsync<Deadline>("When?", value => value.Days > 0, Token);
        Assert.Equal(30, result.Days);
        Assert.NotNull(chat.Options?.ResponseFormat);
        foreach (string invalid in new[] { "{}", "{\"days\":-1}", "{\"days\":1,\"unknown\":2}" })
        {
            chat.Reply = invalid;
            await Assert.ThrowsAsync<JsonException>(() => session.StructuredAsync<Deadline>("When?", value => value.Days > 0, Token));
        }
    }

    [Fact]
    public async Task ToolRequiresCurrentPermissionAndKnownFunction()
    {
        using var chat = new Chat { RequestTool = "count" };
        bool allowed = false;
        int calls = 0;
        var actor = Actor with { Can = p => p != "order.read" || allowed };
        var session = new AiSession(actor, new(chat), new MemoryAiLedger());
        AiTool tool = new(AIFunctionFactory.Create(() => ++calls, "count"), "order.read");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.AskWithToolAsync("Count", tool, Token));
        allowed = true;
        chat.RequestTool = "unknown";
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.AskWithToolAsync("Count", tool, Token));
        Assert.Equal(0, calls);
        chat.RequestTool = "count";
        await session.AskWithToolAsync("Count", tool, Token);
        Assert.Equal(1, calls);
        Assert.Equal(ChatRole.Tool, chat.Messages.Last().Role);
        Assert.Null(chat.Options?.Tools);
    }

    [Fact]
    public async Task RetrievalSkipsRevokedAndMismatchedEvidence()
    {
        using var chat = new Chat();
        var session = new AiSession(Actor, new(chat), new MemoryAiLedger());
        var index = new MemorySearchIndex();
        foreach (string id in new[] { "readable", "stale", "revoked" })
            await index.ApplyAsync(new(new("west", "policy", id), 1, new("Travel", id, "read")), Token);

        var assistant = new SearchAssistant(session, new AdvancedSearch(index, new SearchDictionary()));
        SearchAccess access = new("west", ["read"], (key, _, _) => ValueTask.FromResult(key.Id != "revoked"));
        Task<SearchEvidence?> LoadAsync(SearchHit hit, CancellationToken token)
            => Task.FromResult<SearchEvidence?>(new(hit.Key, hit.Key.Id == "stale" ? 2 : 1, hit.Key.Id));

        AiAnswer answer = await assistant.AskAsync("When?", new(new("travel")), access, LoadAsync, Token);
        Assert.Single(answer.Sources);
        Assert.Contains("readable", chat.Messages[1].Text);
        Assert.DoesNotContain("stale", chat.Messages[1].Text);
        Assert.DoesNotContain("revoked", chat.Messages[1].Text);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => assistant.AskAsync("When?",
            new(new("travel")), access with { Scope = "east" }, LoadAsync, Token));
        Assert.Empty((await assistant.AskAsync("When?", new(new("unknown")), access, LoadAsync, Token)).Sources);
        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task DocumentAssistantRequiresReadableApprovedVersion()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(Token);
            var services = new ServiceCollection();
            services.AddDbContextFactory<Docs>(options => options.UseSqlite(connection));
            services.AddCraftLocalFiles(root, options => options.UploadTypes["documents"] = new() { AllowedExtensions = [".txt"] });
            await using ServiceProvider provider = services.BuildServiceProvider();
            IDbContextFactory<Docs> factory = provider.GetRequiredService<IDbContextFactory<Docs>>();
            await using Docs db = await factory.CreateDbContextAsync(Token);
            await db.Database.EnsureCreatedAsync(Token);
            var store = new DocumentStore<Docs>(factory, provider.GetRequiredService<IFileService>(),
                new(TimeSpan.FromDays(1)), TimeProvider.System);
            WorkflowActor owner = new("west", "Sam", _ => true);
            WorkflowActor reviewer = new("west", "Jo", _ => true);
            using MemoryStream stream = new("Within 30 days"u8.ToArray());
            DocumentInfo draft = await store.SubmitAsync(owner, reviewer, "Travel", "HR", stream, "travel.txt", token: Token);
            using var chat = new Chat();
            var assistant = new DocumentAssistant<Docs>(new(Actor, new(chat), new MemoryAiLedger()), store);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => assistant.SummarizeAsync(owner, draft.Id, 1, Token));
            await store.DecideAsync(reviewer, draft.Id, 1, 1, true, token: Token);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => assistant.SummarizeAsync(reviewer, draft.Id, 1, Token));
            AiAnswer summary = await assistant.SummarizeAsync(owner, draft.Id, 1, Token);
            Assert.Equal("Travel (v1)", Assert.Single(summary.Sources).Title);
            await assistant.AskAsync(owner, draft.Id, 1, "When?", Token);
            Assert.Contains("Within 30 days", chat.Messages[1].Text);
            Assert.Equal(2, chat.Calls);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private sealed class Docs(DbContextOptions<Docs> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ConfigureDocuments();
    }

    private sealed record Deadline(int Days);

    private sealed class Chat : IChatClient
    {
        public bool Fail { get; set; }
        public int Calls { get; private set; }
        public string Reply { get; set; } = "Answer";
        public string? RequestTool { get; set; }
        public ChatOptions? Options { get; private set; }
        public ChatMessage[] Messages { get; private set; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Fail)
                throw new IOException();
            Messages = messages.ToArray();
            Options = options;
            ChatMessage message = RequestTool is not null && options?.Tools is not null
                ? new(ChatRole.Assistant, [new FunctionCallContent("test", RequestTool, null)])
                : new(ChatRole.Assistant, Reply);
            return Task.FromResult(new ChatResponse(message) { Usage = new() { TotalTokenCount = 7 } });
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed class Capture : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            string json = path.EndsWith("embeddings", StringComparison.Ordinal)
                ? """{"object":"list","model":"embed","data":[{"object":"embedding","index":0,"embedding":[1,0]}],"usage":{"prompt_tokens":1,"total_tokens":1}}"""
                : """{"id":"test","object":"chat.completion","created":1,"model":"chat","choices":[{"index":0,"message":{"role":"assistant","content":"Answer"},"finish_reason":"stop"}],"usage":{"prompt_tokens":2,"completion_tokens":3,"total_tokens":5}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
