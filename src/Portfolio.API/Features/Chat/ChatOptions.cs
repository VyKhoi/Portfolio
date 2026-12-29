namespace Portfolio.API.Features.Chat;

public class ChatOptions
{
    public const string Section = "Chat";

    public string AssetsPath { get; set; } = "ai";
    public int MaxMessageLength { get; set; } = 350;
    public int ChickenMaxMessageLength { get; set; } = 600;
    public int HistoryMessages { get; set; } = 4;
    public int ChickenHistoryMessages { get; set; } = 6;
    public int QuotaMessages { get; set; } = 15;
    public int QuotaWindowMinutes { get; set; } = 10;
    public int MaxConcurrentGenerations { get; set; } = 2;
    public int GenerationWaitSeconds { get; set; } = 15;
    public int MaxHighlightsPerJob { get; set; } = 3;
    public int ChickenNumCtx { get; set; } = 2048;
    public int ChickenNumPredict { get; set; } = 100;
}

public class ChickenAIOptions
{
    public const string Section = "ChickenAI";

    public string ApiKey { get; set; } = string.Empty;
}

public class OllamaOptions
{
    public const string Section = "Ollama";

    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "qwen3:4b-instruct";
    public string KeepAlive { get; set; } = "-1m";
    public int FirstByteTimeoutSeconds { get; set; } = 90;
    public double Temperature { get; set; } = 0.3;
    public double TopP { get; set; } = 0.9;
    public int TopK { get; set; } = 40;
    public double RepeatPenalty { get; set; } = 1.05;
    public int NumPredict { get; set; } = 120;
    public int NumCtx { get; set; } = 2048;
    public int NumThread { get; set; } = 4;

    /// <summary>Layers to put on the GPU. Null lets Ollama decide, which is very cautious on a 2 GB card.</summary>
    public int? NumGpu { get; set; }
}
