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
/// Incremental filter for streamed LLM tokens that strips <c>[[guide:&lt;id&gt;]]</c> control tags
/// even when split across multiple token chunks, without flickering raw brackets to the visitor.
/// Normal brackets like <c>[Enter]</c> or <c>[1]</c> are flushed immediately.
/// </summary>
public sealed class GuideTagFilter
{
    private const string Prefix = "[[guide:";
    private const int MaxTagLength = 40;

    private string _buffer = string.Empty;

    public string? GuideId { get; private set; }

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

            // At this point _buffer starts with '['
            if (Prefix.StartsWith(_buffer, StringComparison.OrdinalIgnoreCase))
            {
                // Still a valid prefix of "[[guide:" — wait for more chunks
                break;
            }
            if (_buffer.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                var closeIdx = _buffer.IndexOf("]]", Prefix.Length, StringComparison.Ordinal);
                if (closeIdx < 0)
                {
                    if (_buffer.Length <= MaxTagLength) break; // wait for closing "]]"
                    // Malformed/unclosed tag: emit '[' and continue scanning
                    emit.Append('[');
                    _buffer = _buffer[1..];
                    continue;
                }
                var rawId = _buffer[Prefix.Length..closeIdx];
                if (ChickenGuideIds.Normalize(rawId) is { } valid)
                {
                    GuideId ??= valid;
                }
                _buffer = _buffer[(closeIdx + 2)..];
                continue;
            }

            // Not a guide tag (e.g. "[Enter]", "[1]", "[[other") — emit '[' immediately
            emit.Append('[');
            _buffer = _buffer[1..];
        }

        return emit.ToString();
    }

    public string Flush()
    {
        if (_buffer.Length == 0) return string.Empty;
        // Drop a dangling truncated "[[guide:..." fragment at stream end
        if (_buffer.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            || (Prefix.StartsWith(_buffer, StringComparison.OrdinalIgnoreCase) && _buffer.Length >= 2))
        {
            _buffer = string.Empty;
            return string.Empty;
        }
        var rest = _buffer;
        _buffer = string.Empty;
        return rest;
    }
}
