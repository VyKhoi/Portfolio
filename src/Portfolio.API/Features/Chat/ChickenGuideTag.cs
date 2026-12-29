namespace Portfolio.API.Features.Chat;

/// <summary>
/// Allowlist of ChickenNote interactive tour guide IDs that Chicken Friend may emit via <c>[[guide:&lt;id&gt;]]</c>.
/// Validated server-side so the model can never inject arbitrary selectors or actions.
/// </summary>
public static class ChickenGuideIds
{
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        // Row 1 & mobile bottom bar
        "paste", "log", "image", "draw", "copy-all", "undo", "heading",
        "bold", "italic", "underline", "strike", "highlight", "clear-format",
        "lists", "indent", "json", "pdf", "more", "clear-note",
        // Row 2 (under ▾ More / Thêm)
        "font", "size", "text-color", "hl-color", "sub-sup", "h3", "quote",
        "checklist", "align", "spacing", "table", "hr", "callout", "link",
        "timestamp", "case", "find", "page-bg",
        // Top bar
        "switch-code", "code-lock", "qr", "sync", "usage", "whats-new", "support",
        // Sidebar (≡)
        "new-note", "group", "search", "trash",
        // Settings (⚙️) / Mobile Options (⋮)
        "ttl", "theme", "lang", "paste-mode", "free-click", "wide-page",
        "share-page", "history", "shortcuts", "clear-offline",
    };

    public static string? Normalize(string? raw)
    {
        var clean = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        return All.Contains(clean) ? clean : null;
    }
}

/// <summary>
/// Incremental filter for streamed LLM tokens that strips <c>[[guide:&lt;id&gt;]]</c> and
/// <c>[[ask:Opt1|Opt2|...]]</c> control tags even when split across multiple token chunks,
/// without flickering raw brackets to the visitor. Normal brackets like <c>[Enter]</c> pass through.
/// </summary>
public sealed class GuideTagFilter
{
    private const string GuidePrefix = "[[guide:";
    private const string AskPrefix = "[[ask:";
    private const int MaxGuideTagLength = 40;
    private const int MaxAskTagLength = 160;
    private const int MaxChoices = 4;
    private const int MaxChoiceLength = 32;

    private string _buffer = string.Empty;
    private readonly List<string> _choices = new();

    public string? GuideId { get; private set; }
    public IReadOnlyList<string> Choices => _choices;

    public string Push(string chunk)
    {
        if (string.IsNullOrEmpty(chunk)) return string.Empty;
        _buffer += chunk;
        var emit = new System.Text.StringBuilder();

        while (_buffer.Length > 0)
        {
            var openIdx = _buffer.IndexOf('[');
            if (openIdx < 0)
            {
                emit.Append(_buffer);
                _buffer = string.Empty;
                break;
            }
            if (openIdx > 0)
            {
                emit.Append(_buffer, 0, openIdx);
                _buffer = _buffer[openIdx..];
            }

            // Waiting on a partial prefix of "[[guide:" or "[[ask:"
            if (GuidePrefix.StartsWith(_buffer, StringComparison.OrdinalIgnoreCase)
                || AskPrefix.StartsWith(_buffer, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (_buffer.StartsWith(GuidePrefix, StringComparison.OrdinalIgnoreCase))
            {
                var closeIdx = _buffer.IndexOf("]]", GuidePrefix.Length, StringComparison.Ordinal);
                if (closeIdx < 0)
                {
                    if (_buffer.Length <= MaxGuideTagLength) break;
                    emit.Append('[');
                    _buffer = _buffer[1..];
                    continue;
                }
                var rawId = _buffer[GuidePrefix.Length..closeIdx];
                if (ChickenGuideIds.Normalize(rawId) is { } valid)
                {
                    GuideId ??= valid;
                }
                _buffer = _buffer[(closeIdx + 2)..];
                continue;
            }

            if (_buffer.StartsWith(AskPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var closeIdx = _buffer.IndexOf("]]", AskPrefix.Length, StringComparison.Ordinal);
                if (closeIdx < 0)
                {
                    if (_buffer.Length <= MaxAskTagLength) break;
                    emit.Append('[');
                    _buffer = _buffer[1..];
                    continue;
                }
                if (_choices.Count == 0)
                {
                    ParseChoices(_buffer[AskPrefix.Length..closeIdx]);
                }
                _buffer = _buffer[(closeIdx + 2)..];
                continue;
            }

            // Not a control tag (e.g. "[Enter]", "[1]", "[[other") — emit '[' immediately
            emit.Append('[');
            _buffer = _buffer[1..];
        }

        return emit.ToString();
    }

    public string Flush()
    {
        if (_buffer.Length == 0) return string.Empty;
        if (_buffer.StartsWith(GuidePrefix, StringComparison.OrdinalIgnoreCase)
            || _buffer.StartsWith(AskPrefix, StringComparison.OrdinalIgnoreCase)
            || ((GuidePrefix.StartsWith(_buffer, StringComparison.OrdinalIgnoreCase)
                 || AskPrefix.StartsWith(_buffer, StringComparison.OrdinalIgnoreCase)) && _buffer.Length >= 2))
        {
            _buffer = string.Empty;
            return string.Empty;
        }
        var rest = _buffer;
        _buffer = string.Empty;
        return rest;
    }

    private void ParseChoices(string raw)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (_choices.Count >= MaxChoices) break;
            var clean = part.Replace("\r", " ").Replace("\n", " ").Replace("<", "").Replace(">", "").Trim();
            if (clean.Length is 0 or > MaxChoiceLength) continue;
            if (seen.Add(clean)) _choices.Add(clean);
        }
    }
}
