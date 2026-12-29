using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Portfolio.API.Data;
using Portfolio.API.Features.Chat;

namespace Portfolio.API.Controllers;

/// <summary>
/// Internal bridge for ChickenNote's Go backend to reuse the home server's Ollama + GenerationGate core.
/// Authenticated via shared secret header <c>X-Chicken-AI-Key</c> (server-managed in ~/.config/portfolio/chicken_ai_key).
/// Never called directly by visitor browsers.
/// </summary>
[ApiController]
[Route("api/ai/chicken")]
public class ChickenAIController : ControllerBase
{
    public const string KeyHeader = "X-Chicken-AI-Key";

    private readonly PortfolioDbContext _db;
    private readonly ChatService _chat;
    private readonly string _apiKey;

    public ChickenAIController(PortfolioDbContext db, ChatService chat, IOptions<ChickenAIOptions> options)
    {
        _db = db;
        _chat = chat;
        _apiKey = (string.IsNullOrWhiteSpace(options.Value.ApiKey)
            ? Environment.GetEnvironmentVariable("CHICKEN_AI_KEY") ?? string.Empty
            : options.Value.ApiKey).Trim();
    }

    public record ChickenChatRequest(string? SessionId, string? WorkspaceCode, string? Message, string? Lang, string? WebsiteTrap, string? ClientIp, string? Device = null);

    private IActionResult? AuthorizeBridge()
    {
        if (_apiKey.Length == 0)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Chicken Friend bridge is not configured." });
        }
        var provided = Request.Headers[KeyHeader].ToString().Trim();
        if (provided.Length == 0)
        {
            return Unauthorized(new { error = "Missing bridge key." });
        }
        var expectedBytes = Encoding.UTF8.GetBytes(_apiKey);
        var actualBytes = Encoding.UTF8.GetBytes(provided);
        if (!CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
        {
            return Unauthorized(new { error = "Invalid bridge key." });
        }
        return null;
    }

    [HttpPost("chat/stream")]
    public async Task ChatStream([FromBody] ChickenChatRequest request, CancellationToken cancellationToken)
    {
        if (AuthorizeBridge() is { } denied)
        {
            await denied.ExecuteResultAsync(ControllerContext);
            return;
        }

        Response.ContentType = "text/event-stream; charset=utf-8";
        Response.Headers.CacheControl = "no-cache";

        var clientIp = !string.IsNullOrWhiteSpace(request.ClientIp)
            ? request.ClientIp.Trim()
            : HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        var isTest = User.Identity?.IsAuthenticated == true && Request.Headers["X-Admin-Test"] == "1";
        var turn = new ChatTurn(
            request.SessionId,
            request.Message,
            request.Lang,
            request.WebsiteTrap,
            clientIp,
            IsTest: isTest,
            Bot: ChatBotIds.Chicken,
            WorkspaceCode: request.WorkspaceCode,
            Device: request.Device);

        await _chat.HandleAsync(turn, new SseChickenOutput(Response), cancellationToken);

        if (!cancellationToken.IsCancellationRequested)
        {
            await SseChickenOutput.WriteAsync(Response, "[DONE]", cancellationToken);
        }
    }

    [HttpGet("history/{sessionId}")]
    public async Task<IActionResult> GetHistory(string sessionId, CancellationToken cancellationToken)
    {
        if (AuthorizeBridge() is { } denied) return denied;
        if (!ChatSessionId.IsValid(sessionId)) return Ok(Array.Empty<object>());

        var owned = await _db.ChatSessions.AsNoTracking()
            .AnyAsync(s => s.SessionId == sessionId && s.Bot == ChatBotIds.Chicken, cancellationToken);
        if (!owned) return Ok(Array.Empty<object>());

        var messages = await _db.ChatMessages.AsNoTracking()
            .Where(m => m.SessionId == sessionId)
            .OrderBy(m => m.Id)
            .Select(m => new { role = m.Role, content = m.Content })
            .ToListAsync(cancellationToken);
        return Ok(messages);
    }

    private sealed class SseChickenOutput : IChatOutput
    {
        private readonly HttpResponse _response;

        public SseChickenOutput(HttpResponse response) => _response = response;

        public Task TokenAsync(string text, CancellationToken cancellationToken)
            => WriteAsync(_response, JsonSerializer.Serialize(new { token = text }), cancellationToken);

        public Task NoticeAsync(string text, CancellationToken cancellationToken)
            => WriteAsync(_response, JsonSerializer.Serialize(new { notice = text }), cancellationToken);

        public Task GuideAsync(string guideId, CancellationToken cancellationToken)
            => WriteAsync(_response, JsonSerializer.Serialize(new { guide = guideId }), cancellationToken);

        public Task ChoicesAsync(IReadOnlyList<string> choices, CancellationToken cancellationToken)
            => WriteAsync(_response, JsonSerializer.Serialize(new { choices }), cancellationToken);

        public static async Task WriteAsync(HttpResponse response, string data, CancellationToken cancellationToken)
        {
            await response.Body.WriteAsync(Encoding.UTF8.GetBytes($"data: {data}\n\n"), cancellationToken);
            await response.Body.FlushAsync(cancellationToken);
        }
    }
}
