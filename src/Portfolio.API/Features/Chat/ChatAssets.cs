using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Portfolio.API.Features.Chat;

public static class ChatBotIds
{
    public const string Sigma = "sigma";
    public const string Chicken = "chicken";
    public const string ChickenFactPrefix = "chicken_";

    public static string Normalize(string? raw)
        => string.Equals(raw?.Trim(), Chicken, StringComparison.OrdinalIgnoreCase) ? Chicken : Sigma;
}

/// <summary>Personas, guides, and system notices live in src/Portfolio.AI, copied next to the app at build time.</summary>
public class ChatAssets
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record BotAsset(string Persona, string Knowledge, Dictionary<string, Dictionary<string, string>> Replies);

    private readonly Dictionary<string, BotAsset> _bots;

    public ChatAssets(IOptions<ChatOptions> options)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, options.Value.AssetsPath);
        _bots = new Dictionary<string, BotAsset>(StringComparer.OrdinalIgnoreCase)
        {
            [ChatBotIds.Sigma] = new(
                File.ReadAllText(Path.Combine(folder, "persona.md")).Trim(),
                string.Empty,
                Read<Dictionary<string, Dictionary<string, string>>>(Path.Combine(folder, "replies.json"))),
            [ChatBotIds.Chicken] = LoadChicken(Path.Combine(folder, "bots", "chicken")),
        };
    }

    public string Persona => _bots[ChatBotIds.Sigma].Persona;

    public string PersonaFor(string bot) => _bots[ChatBotIds.Normalize(bot)].Persona;

    public string KnowledgeFor(string bot) => _bots[ChatBotIds.Normalize(bot)].Knowledge;

    public string Reply(string key, string language) => Reply(ChatBotIds.Sigma, key, language);

    public string Reply(string bot, string key, string language)
    {
        var replies = _bots[ChatBotIds.Normalize(bot)].Replies[key];
        return replies.TryGetValue(language, out var text) ? text : replies["en"];
    }

    private static BotAsset LoadChicken(string folder)
    {
        var personaPath = Path.Combine(folder, "persona.md");
        var knowledgePath = Path.Combine(folder, "knowledge.md");
        var repliesPath = Path.Combine(folder, "replies.json");
        if (!File.Exists(personaPath) || !File.Exists(repliesPath))
        {
            throw new InvalidOperationException($"Chicken Friend assets missing under {folder}.");
        }
        return new BotAsset(
            File.ReadAllText(personaPath).Trim(),
            File.Exists(knowledgePath) ? File.ReadAllText(knowledgePath).Trim() : string.Empty,
            Read<Dictionary<string, Dictionary<string, string>>>(repliesPath));
    }

    private static T Read<T>(string path)
        => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
           ?? throw new InvalidOperationException($"{path} is empty.");
}
