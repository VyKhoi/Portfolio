using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Portfolio.API.Controllers;
using Portfolio.API.Data;
using Portfolio.API.Entities;
using Portfolio.API.Features.Chat;
using Xunit;

namespace Portfolio.API.Tests;

public class ChatServiceTests
{
    private const string SessionId = "11111111-2222-3333-4444-555555555555";

    private sealed class FakeLlm : ILlmClient
    {
        public List<IReadOnlyList<LlmMessage>> Calls { get; } = new();
        public List<LlmRequestOptions?> RequestOptions { get; } = new();
        public string[] Tokens { get; set; } = { "Hello", " there" };
        public Exception? Failure { get; set; }

        public IAsyncEnumerable<string> StreamAsync(
            IReadOnlyList<LlmMessage> messages,
            CancellationToken cancellationToken)
            => StreamAsync(messages, null, cancellationToken);

        public async IAsyncEnumerable<string> StreamAsync(
            IReadOnlyList<LlmMessage> messages,
            LlmRequestOptions? requestOptions,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Calls.Add(messages);
            RequestOptions.Add(requestOptions);
            await Task.Yield();
            if (Failure != null) throw Failure;
            foreach (var token in Tokens) yield return token;
        }

        public Task WarmUpAsync(string systemPrompt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class RecordingOutput : IChatOutput
    {
        public string Tokens { get; private set; } = string.Empty;
        public List<string> Notices { get; } = new();
        public List<string> Guides { get; } = new();
        public List<IReadOnlyList<string>> Choices { get; } = new();

        public Task TokenAsync(string text, CancellationToken cancellationToken)
        {
            Tokens += text;
            return Task.CompletedTask;
        }

        public Task NoticeAsync(string text, CancellationToken cancellationToken)
        {
            Notices.Add(text);
            return Task.CompletedTask;
        }

        public Task GuideAsync(string guideId, CancellationToken cancellationToken)
        {
            Guides.Add(guideId);
            return Task.CompletedTask;
        }

        public Task ChoicesAsync(IReadOnlyList<string> choices, CancellationToken cancellationToken)
        {
            Choices.Add(choices);
            return Task.CompletedTask;
        }
    }

    private sealed class Harness
    {
        public PortfolioDbContext Db { get; }
        public FakeLlm Llm { get; } = new();
        public RecordingOutput Output { get; } = new();
        public ChatAssets Assets { get; }
        public ChatNotificationChannel Notifications { get; } = new();
        public ChatService Service { get; }

        public Harness(ChatOptions? chatOptions = null)
        {
            var options = Options.Create(chatOptions ?? new ChatOptions());
            Db = new PortfolioDbContext(new DbContextOptionsBuilder<PortfolioDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
            Db.AssistantFacts.AddRange(
                new AssistantFact { Key = "email", Label = "Email", ValueVi = "a@b.c", ValueEn = "a@b.c", Order = 1 },
                new AssistantFact { Key = "phone", Label = "Phone", ValueVi = "0123", ValueEn = "0123", Order = 2 },
                new AssistantFact { Key = "hidden", Label = "Secret", ValueVi = "x", ValueEn = "hidden value", Order = 3, Enabled = false });
            Db.Profiles.Add(new Profile { Title = "Kỹ sư", TitleEn = "Engineer", GithubLink = "gh", LinkedinLink = "li" });
            Db.Skills.Add(new Skill { Name = "C#", Order = 1 });
            Db.Experiences.Add(new Experience
            {
                Role = "Dev",
                Company = "Team độc lập",
                CompanyEn = "Independent Team",
                Period = "2024",
                HighlightsEn = new() { "First", "Second", "Third", "Fourth" },
                Order = 1,
            });
            Db.SaveChanges();

            Assets = new ChatAssets(options);
            Service = new ChatService(
                Db,
                Assets,
                new ChatQuota(new MemoryCache(new MemoryCacheOptions()), options),
                new ChatPromptBuilder(Db, Assets, options),
                Llm,
                new GenerationGate(options),
                Notifications,
                options,
                NullLogger<ChatService>.Instance);
        }

        public Task SendAsync(string message, string language = "en", string? trap = null)
            => Service.HandleAsync(new ChatTurn(SessionId, message, language, trap, "1.1.1.1"), Output, CancellationToken.None);
    }

    [Fact]
    public async Task Model_reply_is_streamed_and_stored_with_timing()
    {
        var harness = new Harness();

        await harness.SendAsync("Does Khoi like long walks on the beach?");

        Assert.Equal("Hello there", harness.Output.Tokens);
        var reply = await harness.Db.ChatMessages.SingleAsync(m => m.Role == "assistant");
        Assert.Equal("Hello there", reply.Content);
        Assert.Equal(ChatService.SourceModel, reply.Source);
        Assert.NotNull(reply.TotalMs);
    }

    [Fact]
    public async Task Failed_model_shows_a_notice_in_the_page_language_and_stores_no_reply()
    {
        var harness = new Harness();
        harness.Llm.Failure = new LlmUnavailableException("down");

        await harness.SendAsync("Does he surf?", "vi");

        Assert.Equal(harness.Assets.Reply("unavailable", "vi"), Assert.Single(harness.Output.Notices));
        Assert.False(await harness.Db.ChatMessages.AnyAsync(m => m.Role == "assistant"));
    }

    [Fact]
    public async Task Honeypot_is_answered_without_saving_or_calling_the_model()
    {
        var harness = new Harness();

        await harness.SendAsync("buy pills", trap: "filled");

        Assert.Single(harness.Output.Notices);
        Assert.Empty(harness.Llm.Calls);
        Assert.False(await harness.Db.ChatMessages.AnyAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Empty_message_is_refused(string message)
    {
        var harness = new Harness();

        await harness.SendAsync(message);

        Assert.Equal(harness.Assets.Reply("empty", "en"), Assert.Single(harness.Output.Notices));
    }

    [Fact]
    public async Task Message_over_the_limit_is_refused()
    {
        var harness = new Harness();

        await harness.SendAsync(new string('x', 351));

        Assert.Equal(harness.Assets.Reply("tooLong", "en"), Assert.Single(harness.Output.Notices));
        Assert.Empty(harness.Llm.Calls);
    }

    [Fact]
    public async Task Quota_stops_a_visitor_even_with_new_sessions()
    {
        var harness = new Harness(new ChatOptions { QuotaMessages = 1 });

        await harness.Service.HandleAsync(new ChatTurn("session-one", "a question", "en", null, "9.9.9.9"), harness.Output, default);
        await harness.Service.HandleAsync(new ChatTurn("session-two", "a question", "en", null, "9.9.9.9"), harness.Output, default);

        Assert.Equal(harness.Assets.Reply("quota", "en"), Assert.Single(harness.Output.Notices));
        Assert.Single(harness.Llm.Calls);
    }

    [Fact]
    public async Task Admin_test_questions_skip_the_quota_and_are_marked()
    {
        var harness = new Harness(new ChatOptions { QuotaMessages = 1 });

        await harness.Service.HandleAsync(new ChatTurn("test-session-1", "a question", "en", null, "9.9.9.9", IsTest: true), harness.Output, default);
        await harness.Service.HandleAsync(new ChatTurn("test-session-1", "another question", "en", null, "9.9.9.9", IsTest: true), harness.Output, default);

        Assert.Empty(harness.Output.Notices);
        Assert.Equal(2, harness.Llm.Calls.Count);
        Assert.True(Assert.Single(harness.Db.ChatSessions).IsTest);
    }

    [Fact]
    public async Task Model_gets_the_prompt_and_recent_history()
    {
        var harness = new Harness(new ChatOptions { HistoryMessages = 2 });
        await harness.SendAsync("first question here");
        await harness.SendAsync("second question here");
        await harness.SendAsync("third question here");

        var messages = harness.Llm.Calls.Last();

        Assert.Equal("system", messages[0].Role);
        Assert.Equal(new[] { "second question here", "Hello there" }, messages.Skip(1).Take(2).Select(m => m.Content));
        Assert.Equal("third question here\n\n" + harness.Assets.Reply("replyLanguage", "en"), messages.Last().Content);
    }

    [Fact]
    public async Task Prompt_uses_enabled_facts_and_english_values_and_is_stable()
    {
        var harness = new Harness();
        var builder = new ChatPromptBuilder(harness.Db, harness.Assets, Options.Create(new ChatOptions()));

        var first = await builder.BuildAsync(CancellationToken.None);
        var second = await builder.BuildAsync(CancellationToken.None);

        Assert.Equal(first, second);
        Assert.StartsWith(harness.Assets.Persona, first);
        Assert.Contains("- Email: a@b.c", first);
        Assert.Contains("Dev at Independent Team", first);
        Assert.Contains("First Second Third", first);
        Assert.DoesNotContain("Fourth", first);
        Assert.DoesNotContain("hidden value", first);
    }

    [Fact]
    public async Task Fact_edit_reaches_the_next_prompt()
    {
        var harness = new Harness();
        var builder = new ChatPromptBuilder(harness.Db, harness.Assets, Options.Create(new ChatOptions()));

        var fact = await harness.Db.AssistantFacts.SingleAsync(f => f.Key == "email");
        fact.ValueEn = "new@mail.com";
        await harness.Db.SaveChangesAsync();

        Assert.Contains("new@mail.com", await builder.BuildAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Finished_turn_publishes_one_notification()
    {
        var harness = new Harness();

        await harness.SendAsync("Does he surf?");

        Assert.True(harness.Notifications.Reader.TryRead(out var turn));
        Assert.Equal("model", turn.Source);
        // The visitor's words must not leave the server through Telegram
        Assert.DoesNotContain("surf", turn.ToString());
        Assert.False(harness.Notifications.Reader.TryRead(out _));
    }

    [Theory]
    [InlineData("Liên hệ thế nào vậy em?")]
    [InlineData("hello")]
    [InlineData("Who is Khoi?")]
    public async Task Every_question_is_answered_by_the_model(string message)
    {
        var harness = new Harness();

        await harness.SendAsync(message);

        Assert.Single(harness.Llm.Calls);
        Assert.Equal("Hello there", harness.Output.Tokens);
    }

    [Theory]
    [InlineData("Anh Khôi học trường nào?", "en", "vi")]
    [InlineData("đi đâu", "en", "vi")]
    [InlineData("Where did he study?", "en", "en")]
    [InlineData("khoi hoc truong nao", "vi", "vi")]
    public void Reply_language_follows_vietnamese_marks_then_the_page(string message, string page, string expected)
        => Assert.Equal(expected, ChatLanguage.ForReply(message, page));

    [Theory]
    [InlineData("11111111-2222", true)]
    [InlineData("short", false)]
    [InlineData("has spaces in it", false)]
    public void Session_ids_are_validated(string id, bool valid)
        => Assert.Equal(valid, ChatSessionId.IsValid(id));

    [Fact]
    public async Task Chicken_prompt_uses_persona_knowledge_and_only_chicken_facts()
    {
        var harness = new Harness();
        harness.Db.AssistantFacts.AddRange(
            new AssistantFact { Key = "chicken_tip", Label = "Hot tip", ValueVi = "Meo", ValueEn = "Use Ctrl+B", Order = 10, Enabled = true },
            new AssistantFact { Key = "chicken_off", Label = "Off", ValueVi = "Off", ValueEn = "hidden chicken fact", Order = 11, Enabled = false });
        await harness.Db.SaveChangesAsync();

        var builder = new ChatPromptBuilder(harness.Db, harness.Assets, Options.Create(new ChatOptions()));
        var chickenPrompt = await builder.BuildAsync(ChatBotIds.Chicken, CancellationToken.None);
        var sigmaPrompt = await builder.BuildAsync(ChatBotIds.Sigma, CancellationToken.None);

        Assert.StartsWith(harness.Assets.PersonaFor(ChatBotIds.Chicken), chickenPrompt);
        Assert.Contains("Use Ctrl+B", chickenPrompt);
        Assert.DoesNotContain("hidden chicken fact", chickenPrompt);
        Assert.DoesNotContain("a@b.c", chickenPrompt);
        Assert.DoesNotContain("Dev at Independent Team", chickenPrompt);

        Assert.DoesNotContain("Use Ctrl+B", sigmaPrompt);
    }

    [Fact]
    public async Task Chicken_turn_persists_bot_workspace_code_and_uses_higher_limits()
    {
        var harness = new Harness();
        var longQuestion = new string('q', 450);

        await harness.Service.HandleAsync(
            new ChatTurn("chick-sess-0001", longQuestion, "es", null, "2.2.2.2", Bot: ChatBotIds.Chicken, WorkspaceCode: "TestRoom"),
            harness.Output,
            CancellationToken.None);

        Assert.Empty(harness.Output.Notices);
        Assert.Equal("Hello there", harness.Output.Tokens);
        var session = await harness.Db.ChatSessions.SingleAsync();
        Assert.Equal(ChatBotIds.Chicken, session.Bot);
        Assert.Equal("testroom", session.WorkspaceCode);
        var reqOpts = Assert.Single(harness.Llm.RequestOptions);
        Assert.NotNull(reqOpts);
        Assert.Equal(2048, reqOpts!.NumCtx);
        Assert.Equal(100, reqOpts.NumPredict);
        Assert.True(harness.Notifications.Reader.TryRead(out var note));
        Assert.Equal(ChatBotIds.Chicken, note.Bot);
        Assert.Equal("testroom", note.WorkspaceCode);
        Assert.DoesNotContain("qqqq", note.ToString());
    }

    [Theory]
    [InlineData("¿Cómo exportar PDF?", "es", "es")]
    [InlineData("Não consigo colar imagem", "pt", "pt")]
    [InlineData("Tô đậm chữ thì bấm sao?", "en", "vi")]
    [InlineData("PDFを書き出す方法は？", "en", "ja")]
    [InlineData("PDF कैसे सेव करें?", "en", "hi")]
    [InlineData("How do I bold text?", "en", "en")]
    [InlineData("cach xuat pdf", "vi", "vi")]
    public void Chicken_language_detection_handles_all_six_languages(string message, string page, string expected)
        => Assert.Equal(expected, ChatLanguage.ForReplyForBot(ChatBotIds.Chicken, message, page));

    [Fact]
    public async Task Cross_bot_session_id_collision_does_not_mix_messages()
    {
        var harness = new Harness();

        await harness.Service.HandleAsync(new ChatTurn(SessionId, "Sigma question", "en", null, "1.1.1.1", Bot: ChatBotIds.Sigma), harness.Output, default);
        await harness.Service.HandleAsync(new ChatTurn(SessionId, "Chicken question", "en", null, "1.1.1.1", Bot: ChatBotIds.Chicken, WorkspaceCode: "room1"), harness.Output, default);

        var sessions = await harness.Db.ChatSessions.AsNoTracking().ToListAsync();
        Assert.Equal(2, sessions.Count);
        var sigma = Assert.Single(sessions, s => s.Bot == ChatBotIds.Sigma);
        var chicken = Assert.Single(sessions, s => s.Bot == ChatBotIds.Chicken);
        Assert.Equal(SessionId, sigma.SessionId);
        Assert.NotEqual(SessionId, chicken.SessionId);
        Assert.Equal(new[] { "Sigma question", "Hello there" },
            await harness.Db.ChatMessages.Where(m => m.SessionId == sigma.SessionId).OrderBy(m => m.Id).Select(m => m.Content).ToListAsync());
        Assert.Equal(new[] { "Chicken question", "Hello there" },
            await harness.Db.ChatMessages.Where(m => m.SessionId == chicken.SessionId).OrderBy(m => m.Id).Select(m => m.Content).ToListAsync());
    }

    [Fact]
    public async Task ChickenAIController_enforces_key_env_fallback_and_isolates_history()
    {
        var prevEnv = Environment.GetEnvironmentVariable("CHICKEN_AI_KEY");
        try
        {
            Environment.SetEnvironmentVariable("CHICKEN_AI_KEY", null);
            var harness = new Harness();
            var unconfigured = new ChickenAIController(harness.Db, harness.Service, Options.Create(new ChickenAIOptions()))
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
            };
            var res503 = await unconfigured.GetHistory("chicken-123456", CancellationToken.None);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, Assert.IsType<ObjectResult>(res503).StatusCode);

            // Env var fallback must work even though ChickenAIOptions.ApiKey defaults to string.Empty
            Environment.SetEnvironmentVariable("CHICKEN_AI_KEY", "test-bridge-secret");
            var wrongCtx = new DefaultHttpContext();
            wrongCtx.Request.Headers[ChickenAIController.KeyHeader] = "wrong-key";
            var controller = new ChickenAIController(harness.Db, harness.Service, Options.Create(new ChickenAIOptions()))
            {
                ControllerContext = new ControllerContext { HttpContext = wrongCtx },
            };
            Assert.IsType<UnauthorizedObjectResult>(await controller.GetHistory("chicken-123456", CancellationToken.None));

            var okCtx = new DefaultHttpContext();
            okCtx.Request.Headers[ChickenAIController.KeyHeader] = "test-bridge-secret";
            okCtx.Response.Body = new MemoryStream();
            controller.ControllerContext = new ControllerContext { HttpContext = okCtx };
            await controller.ChatStream(
                new ChickenAIController.ChickenChatRequest("chicken-123456", "demo1", "How do I bold?", "en", null, "5.5.5.5"),
                CancellationToken.None);

            okCtx.Response.Body.Position = 0;
            var sse = await new StreamReader(okCtx.Response.Body).ReadToEndAsync();
            Assert.Contains("\"token\":\"Hello\"", sse);
            Assert.Contains("\"token\":\" there\"", sse);
            Assert.Contains("data: [DONE]", sse);

            // Chicken history visible via bridge key, hidden from public Portfolio history endpoint
            var histOk = Assert.IsType<OkObjectResult>(await controller.GetHistory("chicken-123456", CancellationToken.None));
            var histJson = JsonSerializer.Serialize(histOk.Value);
            Assert.Contains("How do I bold?", histJson);

            var publicAi = new AIController(harness.Db, harness.Service);
            var publicHist = Assert.IsType<OkObjectResult>(await publicAi.GetVisitorHistory("chicken-123456"));
            Assert.Equal("[]", JsonSerializer.Serialize(publicHist.Value));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CHICKEN_AI_KEY", prevEnv);
        }
    }

    [Fact]
    public async Task AdminController_separates_sigma_and_chicken_chat_summaries()
    {
        var harness = new Harness();
        var now = DateTime.UtcNow;
        harness.Db.ChatSessions.AddRange(
            new ChatSession { SessionId = "sigma-sess-0001", Bot = ChatBotIds.Sigma, StartedAt = now, LastMessageAt = now },
            new ChatSession { SessionId = "chick-sess-0002", Bot = ChatBotIds.Chicken, WorkspaceCode = "alpha", StartedAt = now, LastMessageAt = now });
        harness.Db.ChatMessages.AddRange(
            new ChatMessage { SessionId = "sigma-sess-0001", Role = "assistant", Content = "s1", Source = "model", TotalMs = 500, FirstTokenMs = 100, CreatedAt = now },
            new ChatMessage { SessionId = "chick-sess-0002", Role = "assistant", Content = "c1", Source = "model", TotalMs = 800, FirstTokenMs = 200, CreatedAt = now },
            new ChatMessage { SessionId = "chick-sess-0002", Role = "assistant", Content = "c2", Source = "model", TotalMs = 900, FirstTokenMs = 250, CreatedAt = now });
        await harness.Db.SaveChangesAsync();

        var controller = new AdminController(
            harness.Db,
            new ChatQuota(new MemoryCache(new MemoryCacheOptions()), Options.Create(new ChatOptions())),
            Options.Create(new OllamaOptions { BaseUrl = "http://127.0.0.1:1" }),
            new EmptyHttpClientFactory());

        var result = Assert.IsType<OkObjectResult>(await controller.GetStatus(CancellationToken.None));
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(result.Value));
        Assert.Equal(1, doc.RootElement.GetProperty("chat").GetProperty("sessions7d").GetInt32());
        Assert.Equal(1, doc.RootElement.GetProperty("chat").GetProperty("replies7d").GetInt32());
        Assert.Equal(1, doc.RootElement.GetProperty("chickenChat").GetProperty("sessions7d").GetInt32());
        Assert.Equal(2, doc.RootElement.GetProperty("chickenChat").GetProperty("replies7d").GetInt32());
    }

    [Fact]
    public async Task Chicken_guide_tag_is_stripped_across_split_chunks_and_emitted_separately()
    {
        var harness = new Harness();
        harness.Llm.Tokens = new[] { "Click **▾ More → 🎨 Page BG**. ", "[[gui", "de:pa", "ge-bg]]" };

        await harness.Service.HandleAsync(
            new ChatTurn("guide-sess-0001", "Change background?", "en", null, "4.4.4.4", Bot: ChatBotIds.Chicken, WorkspaceCode: "demo1"),
            harness.Output,
            CancellationToken.None);

        Assert.Equal("Click **▾ More → 🎨 Page BG**. ", harness.Output.Tokens);
        Assert.Equal(new[] { "page-bg" }, harness.Output.Guides);
        var saved = await harness.Db.ChatMessages.SingleAsync(m => m.Role == "assistant");
        Assert.Equal("Click **▾ More → 🎨 Page BG**.", saved.Content);
        Assert.DoesNotContain("[[guide", saved.Content);
    }

    [Fact]
    public async Task Chicken_invalid_guide_tag_is_dropped_and_normal_brackets_pass_through()
    {
        var harness = new Harness();
        harness.Llm.Tokens = new[] { "Press [Enter] to exit. ", "[[guide:does-not-exist]]" };

        await harness.Service.HandleAsync(
            new ChatTurn("guide-sess-0002", "Exit list?", "en", null, "4.4.4.4", Bot: ChatBotIds.Chicken, WorkspaceCode: "demo1"),
            harness.Output,
            CancellationToken.None);

        Assert.Equal("Press [Enter] to exit. ", harness.Output.Tokens);
        Assert.Empty(harness.Output.Guides);

        // Controller SSE emission test
        var prevEnv = Environment.GetEnvironmentVariable("CHICKEN_AI_KEY");
        try
        {
            Environment.SetEnvironmentVariable("CHICKEN_AI_KEY", "sse-guide-key");
            harness.Llm.Tokens = new[] { "Use **B** [[guide:bold]]" };
            var ctx = new DefaultHttpContext();
            ctx.Request.Headers[ChickenAIController.KeyHeader] = "sse-guide-key";
            ctx.Response.Body = new MemoryStream();
            var ctrl = new ChickenAIController(harness.Db, harness.Service, Options.Create(new ChickenAIOptions()))
            {
                ControllerContext = new ControllerContext { HttpContext = ctx },
            };
            await ctrl.ChatStream(
                new ChickenAIController.ChickenChatRequest("guide-sess-0003", "demo1", "Bold?", "en", null, "4.4.4.5"),
                CancellationToken.None);
            ctx.Response.Body.Position = 0;
            var sse = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
            Assert.Contains("\"guide\":\"bold\"", sse);
            Assert.DoesNotContain("[[guide", sse);
            Assert.True(sse.IndexOf("\"guide\":\"bold\"", StringComparison.Ordinal) < sse.IndexOf("[DONE]", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CHICKEN_AI_KEY", prevEnv);
        }
    }

    [Fact]
    public async Task Chicken_ask_tag_strips_choices_suppresses_guide_and_streams_sse()
    {
        var harness = new Harness();
        harness.Llm.Tokens = new[]
        {
            "Bạn muốn tô màu gì? ",
            "[[as",
            "k:Màu chữ|Tô sáng|Nền trang|Vẽ tay|ExtraIgnored|<b>XSS</b>]]",
            " [[guide:text-color]]"
        };

        await harness.Service.HandleAsync(
            new ChatTurn("ask-sess-0001", "tô màu sao?", "vi", null, "4.4.4.6", Bot: ChatBotIds.Chicken, WorkspaceCode: "demo1", Device: "mobile"),
            harness.Output,
            CancellationToken.None);

        Assert.Equal("Bạn muốn tô màu gì?  ", harness.Output.Tokens);
        Assert.Empty(harness.Output.Guides); // clarifying turn must NOT show Show me prematurely
        var choices = Assert.Single(harness.Output.Choices);
        Assert.Equal(new[] { "Màu chữ", "Tô sáng", "Nền trang", "Vẽ tay" }, choices);
        Assert.EndsWith("[on mobile]", harness.Llm.Calls.Last().Last().Content);
        var saved = await harness.Db.ChatMessages.SingleAsync(m => m.Role == "assistant");
        Assert.DoesNotContain("[[ask", saved.Content);
        Assert.DoesNotContain("[[guide", saved.Content);

        // Invalid device hint is ignored cleanly
        harness.Llm.Tokens = new[] { "Tap **B** [[guide:bold]]" };
        await harness.Service.HandleAsync(
            new ChatTurn("ask-sess-0002", "bold?", "en", null, "4.4.4.7", Bot: ChatBotIds.Chicken, WorkspaceCode: "demo1", Device: "evil-inject"),
            harness.Output,
            CancellationToken.None);
        Assert.DoesNotContain("evil-inject", harness.Llm.Calls.Last().Last().Content);
        Assert.DoesNotContain("[on ", harness.Llm.Calls.Last().Last().Content);
    }

    [Fact]
    public async Task Chicken_uses_six_message_history_window()
    {
        var harness = new Harness();
        for (int i = 1; i <= 4; i++)
        {
            await harness.Service.HandleAsync(
                new ChatTurn("hist-sess-0001", $"q{i}", "en", null, "4.4.4.8", Bot: ChatBotIds.Chicken, WorkspaceCode: "demo1"),
                harness.Output,
                CancellationToken.None);
        }
        // System + 6 prior messages (q1,a1,q2,a2,q3,a3) + current user turn q4 = 8 messages
        Assert.Equal(8, harness.Llm.Calls.Last().Count);
    }

    private sealed class EmptyHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMilliseconds(200) };
    }
}
