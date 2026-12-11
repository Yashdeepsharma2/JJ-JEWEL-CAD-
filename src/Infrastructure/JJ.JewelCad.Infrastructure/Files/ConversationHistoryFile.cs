using System.Text.Json;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record HistoricalDisplayMessage(string Role, string Text, bool IsUser, DateTimeOffset CreatedAt, string? ProviderId, string? ModelId);
public sealed record HistoricalConversation(IReadOnlyList<HistoricalDisplayMessage> Messages, int OmittedMessages);

/// <summary>Strict reader for explicit Customer display exports, not provider messages, plans or CAD checkpoints.</summary>
public static class ConversationHistoryFile
{
    public const int MaximumBytes = 2 * 1024 * 1024;
    public static HistoricalConversation Read(byte[] bytes)
    {
        if (bytes is null || bytes.Length is < 2 or > MaximumBytes) throw new InvalidDataException("Conversation file exceeds bounds.");
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        var root = json.RootElement;
        Keys(root, new[] { "schemaVersion", "notice", "omittedDisplayMessages", "retentionNotice", "messages" });
        if (root.GetProperty("schemaVersion").GetInt32() != 1) throw new InvalidDataException("Unsupported historical display schema.");
        var omitted = root.TryGetProperty("omittedDisplayMessages", out var o) ? o.GetInt32() : 0;
        if (omitted < 0) throw new InvalidDataException("Invalid historical omission count.");
        var rows = root.GetProperty("messages");
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 200) throw new InvalidDataException("Historical display message count exceeds bounds.");
        var result = new List<HistoricalDisplayMessage>(); long characters = 0;
        foreach (var row in rows.EnumerateArray())
        {
            Keys(row, new[] { "Role", "Text", "IsUser", "CreatedAt", "ProviderId", "ModelId" });
            var role = Text(row.GetProperty("Role"), 120);
            var text = Text(row.GetProperty("Text"), 64100, multiline: true);
            var user = row.GetProperty("IsUser").GetBoolean();
            var created = row.GetProperty("CreatedAt").GetDateTimeOffset();
            string? Optional(string key, int max) => !row.TryGetProperty(key, out var p) || p.ValueKind == JsonValueKind.Null ? null : Text(p, max);
            var provider = Optional("ProviderId", 120); var model = Optional("ModelId", 160);
            if ((provider is null) != (model is null) || user && provider is not null || (characters += text.Length) > 256000)
                throw new InvalidDataException("Historical attribution/content budget is invalid.");
            result.Add(new(role, text, user, created, provider, model));
        }
        return new(result.AsReadOnly(), omitted);
    }
    private static string Text(JsonElement element, int maximum, bool multiline = false)
    {
        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum || (!multiline && value.Any(char.IsControl)))
            throw new InvalidDataException("Invalid historical display text.");
        return value;
    }
    private static void Keys(JsonElement element, string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Historical display object required.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in element.EnumerateObject())
            if (!seen.Add(p.Name) || !allowed.Contains(p.Name, StringComparer.Ordinal)) throw new InvalidDataException("Unknown/ambiguous historical display field.");
    }
}
