using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Portfolio.API.Data;
using Portfolio.API.Entities;

namespace Portfolio.API.Features.Chat;

/// <param name="IsTest">Asked from the admin console ("Hỏi thử"): no quota, no Telegram, left out of the stats.</param>
public record ChatTurn(
    string? SessionId,
    string? Message,
    string? Language,
    string? WebsiteTrap,
    string ClientIp,
    bool IsTest = false,
    string Bot = ChatBotIds.Sigma,
    string? WorkspaceCode = null,
    string? Device = null);

/// <summary>Where a reply goes. Tokens are the answer; notices are system messages that are never stored.</summary>
public interface IChatOutput
{
    Task TokenAsync(string text, CancellationToken cancellationToken);
    Task NoticeAsync(string text, CancellationToken cancellationToken);
    Task GuideAsync(string guideId, CancellationToken cancellationToken) => Task.CompletedTask;
    Task ChoicesAsync(IReadOnlyList<string> choices, CancellationToken cancellationToken) => Task.CompletedTask;
}

public class ChatService
{
    public const string SourceModel = "model";

    private readonly PortfolioDbContext _db;
    private readonly ChatAssets _assets;
    private readonly ChatQuota _quota;
    private readonly ChatPromptBuilder _prompt;
    private readonly ILlmClient _llm;
    private readonly GenerationGate _gate;
    private readonly ChatNotificationChannel _notifications;
    private readonly ChatOptions _options;
    private readonly ILogger<ChatService> _logger;

    public ChatService(
        PortfolioDbContext db,
        ChatAssets assets,
        ChatQuota quota,
        ChatPromptBuilder prompt,
        ILlmClient llm,
        GenerationGate gate,
        ChatNotificationChannel notifications,
        IOptions<ChatOptions> options,
        ILogger<ChatService> logger)
    {
        _db = db;
        _assets = assets;
        _quota = quota;
        _prompt = prompt;
        _llm = llm;
        _gate = gate;
        _notifications = notifications;
        _options = options.Value;
        _logger = logger;
    }

    public async Task HandleAsync(ChatTurn turn, IChatOutput output, CancellationToken cancellationToken)
    {
        var bot = ChatBotIds.Normalize(turn.Bot);
        var language = ChatLanguage.NormalizeForBot(bot, turn.Language);
        var message = turn.Message?.Trim() ?? string.Empty;
        var maxLen = bot == ChatBotIds.Chicken ? _options.ChickenMaxMessageLength : _options.MaxMessageLength;

        // Bots fill the hidden field: answer politely and spend nothing on them
        var refusal = !string.IsNullOrEmpty(turn.WebsiteTrap) ? "honeypot"
            : message.Length == 0 ? "empty"
            : message.Length > maxLen ? "tooLong"
            : !turn.IsTest && !_quota.TryConsume(turn.ClientIp) ? "quota"
            : null;
        if (refusal != null)
        {
            await output.NoticeAsync(_assets.Reply(bot, refusal, language), cancellationToken);
            return;
        }

        var sessionId = ChatSessionId.Normalize(turn.SessionId);
        var workspaceCode = NormalizeWorkspaceCode(turn.WorkspaceCode);
        var (effectiveSessionId, userMessage) = await SaveUserMessageAsync(sessionId, bot, workspaceCode, message, turn.IsTest);
        var clock = Stopwatch.StartNew();

        var device = NormalizeDevice(turn.Device);
        var result = await StreamModelAsync(effectiveSessionId, bot, userMessage, language, device, output, clock, cancellationToken);

        if (result.Text.Length == 0) return;

        await SaveReplyAsync(effectiveSessionId, result, clock.ElapsedMilliseconds);
        if (!turn.IsTest) _notifications.Publish(new ChatNotification(effectiveSessionId, result.Source, bot, workspaceCode));
        _logger.LogInformation("Chat reply bot={Bot} source={Source} firstTokenMs={FirstTokenMs} totalMs={TotalMs}",
            bot, result.Source, result.FirstTokenMs, clock.ElapsedMilliseconds);
    }

    private static string? NormalizeWorkspaceCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Trim().ToLowerInvariant();
        if (clean.Length > 64) clean = clean[..64];
        return clean;
    }

    private static string? NormalizeDevice(string? raw)
        => raw?.Trim().ToLowerInvariant() switch
        {
            "mobile" => "mobile",
            "desktop" => "desktop",
            _ => null,
        };

    private sealed record ReplyResult(string Text, string Source, int? FirstTokenMs);

    private async Task<ReplyResult> StreamModelAsync(
        string sessionId, string bot, ChatMessage userMessage, string language, string? device, IChatOutput output, Stopwatch clock, CancellationToken cancellationToken)
    {
        var messages = await BuildMessagesAsync(sessionId, bot, userMessage, language, device, cancellationToken);
        var reqOptions = bot == ChatBotIds.Chicken
            ? new LlmRequestOptions(_options.ChickenNumCtx, _options.ChickenNumPredict)
            : null;

        if (!await _gate.TryEnterAsync(cancellationToken))
        {
            await output.NoticeAsync(_assets.Reply(bot, "busy", language), cancellationToken);
            return new ReplyResult(string.Empty, SourceModel, null);
        }

        var reply = new StringBuilder();
        var guideFilter = bot == ChatBotIds.Chicken ? new GuideTagFilter() : null;
        int? firstTokenMs = null;
        try
        {
            await foreach (var token in _llm.StreamAsync(messages, reqOptions, cancellationToken))
            {
                firstTokenMs ??= (int)clock.ElapsedMilliseconds;
                if (guideFilter == null)
                {
                    reply.Append(token);
                    await output.TokenAsync(token, cancellationToken);
                }
                else
                {
                    var visible = guideFilter.Push(token);
                    if (visible.Length > 0)
                    {
                        reply.Append(visible);
                        await output.TokenAsync(visible, cancellationToken);
                    }
                }
            }
            if (guideFilter != null)
            {
                var tail = guideFilter.Flush();
                if (tail.Length > 0)
                {
                    reply.Append(tail);
                    await output.TokenAsync(tail, cancellationToken);
                }
                if (guideFilter.Choices.Count >= 2)
                {
                    await output.ChoicesAsync(guideFilter.Choices, cancellationToken);
                }
                else if (guideFilter.GuideId is { } guideId)
                {
                    await output.GuideAsync(guideId, cancellationToken);
                }
            }
        }
        catch (LlmUnavailableException ex)
        {
            _logger.LogError(ex, "{Bot} could not get a reply from the model.", bot);
            await output.NoticeAsync(_assets.Reply(bot, "unavailable", language), cancellationToken);
            return new ReplyResult(string.Empty, SourceModel, null);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The visitor left: keep whatever was generated so the admin log still shows the turn
            _logger.LogInformation("Visitor left during a reply.");
        }
        finally
        {
            _gate.Exit();
        }

        return new ReplyResult(reply.ToString().Trim(), SourceModel, firstTokenMs);
    }

    private async Task<List<LlmMessage>> BuildMessagesAsync(string sessionId, string bot, ChatMessage userMessage, string pageLanguage, string? device, CancellationToken cancellationToken)
    {
        var historyLimit = bot == ChatBotIds.Chicken ? _options.ChickenHistoryMessages : _options.HistoryMessages;
        var history = await _db.ChatMessages.AsNoTracking()
            .Where(m => m.SessionId == sessionId && m.Id != userMessage.Id)
            .OrderByDescending(m => m.Id)
            .Take(historyLimit)
            .OrderBy(m => m.Id)
            .Select(m => new LlmMessage(m.Role, m.Content))
            .ToListAsync(cancellationToken);

        var messages = new List<LlmMessage> { new("system", await _prompt.BuildAsync(bot, cancellationToken)) };
        messages.AddRange(history);
        // Goes after the message so the long system prompt stays identical and cached
        var replyLanguage = _assets.Reply(bot, "replyLanguage", ChatLanguage.ForReplyForBot(bot, userMessage.Content, pageLanguage));
        var hint = bot == ChatBotIds.Chicken && device != null ? $" [on {device}]" : string.Empty;
        messages.Add(new LlmMessage("user", $"{userMessage.Content}\n\n{replyLanguage}{hint}"));
        return messages;
    }

    private async Task<(string SessionId, ChatMessage Message)> SaveUserMessageAsync(string sessionId, string bot, string? workspaceCode, string text, bool isTest)
    {
        var now = DateTime.UtcNow;
        var session = await _db.ChatSessions.FirstOrDefaultAsync(s => s.SessionId == sessionId);
        // Never mix messages between Sigma Cat and Chicken Friend if a session id collides
        if (session != null && session.Bot != bot)
        {
            sessionId = Guid.NewGuid().ToString();
            session = null;
        }
        if (session == null)
        {
            _db.ChatSessions.Add(new ChatSession
            {
                SessionId = sessionId,
                Bot = bot,
                WorkspaceCode = workspaceCode,
                StartedAt = now,
                LastMessageAt = now,
                IsTest = isTest,
            });
        }
        else
        {
            session.LastMessageAt = now;
            if (!string.IsNullOrEmpty(workspaceCode) && string.IsNullOrEmpty(session.WorkspaceCode))
            {
                session.WorkspaceCode = workspaceCode;
            }
        }

        var message = new ChatMessage { SessionId = sessionId, Role = "user", Content = text, CreatedAt = now };
        _db.ChatMessages.Add(message);
        await _db.SaveChangesAsync();
        return (sessionId, message);
    }

    private async Task SaveReplyAsync(string sessionId, ReplyResult result, long totalMs)
    {
        _db.ChatMessages.Add(new ChatMessage
        {
            SessionId = sessionId,
            Role = "assistant",
            Content = result.Text,
            Source = result.Source,
            FirstTokenMs = result.FirstTokenMs,
            TotalMs = (int)totalMs,
            CreatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
    }
}
