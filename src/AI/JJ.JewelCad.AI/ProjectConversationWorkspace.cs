using System.Text.Json;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.AI;

public sealed record AttributedConversationMessage(AiMessage Message, string? ProviderId, string? ModelId);
public sealed record ProjectConversationSnapshot(string ProjectId, string ConversationId, string Title, bool Archived,
    IReadOnlyList<AttributedConversationMessage> Messages);
public sealed record ConversationContext(IReadOnlyList<AttributedConversationMessage> Messages, int OmittedMessages, int Characters, string Notice);

/// <summary>Session-only, bounded, explicit project-scoped state. No remote summarization or provider request by this service.</summary>
public sealed class ProjectConversationWorkspace
{
    private readonly object _gate = new();
    private readonly Dictionary<(string Project, string Conversation), ProjectConversationSnapshot> _items = new();
    public ProjectConversationSnapshot Create(string projectId, string title)
    {
        projectId = Key(projectId, 160); title = Key(title, 200);
        lock (_gate)
        {
            if (_items.Count >= 64) throw new DomainValidationException("Session conversation limit reached; explicitly delete history first.");
            var result = new ProjectConversationSnapshot(projectId, Guid.NewGuid().ToString("N"), title, false, Array.Empty<AttributedConversationMessage>());
            _items.Add((projectId, result.ConversationId), result); return result;
        }
    }
    public ProjectConversationSnapshot Get(string projectId, string conversationId)
    {
        lock (_gate) return Find(projectId, conversationId);
    }
    public void Rename(string projectId, string conversationId, string title)
    {
        title = Key(title, 200);
        lock (_gate) { var item = Find(projectId, conversationId); _items[(projectId, conversationId)] = item with { Title = title }; }
    }
    public void Archive(string projectId, string conversationId, bool archived)
    {
        lock (_gate) { var item = Find(projectId, conversationId); _items[(projectId, conversationId)] = item with { Archived = archived }; }
    }
    public void Delete(string projectId, string conversationId)
    {
        lock (_gate) { _ = Find(projectId, conversationId); _items.Remove((projectId, conversationId)); }
    }
    public void ClearSession() { lock (_gate) _items.Clear(); }
    public void Append(string projectId, string conversationId, AiMessage message, string? providerId = null, string? modelId = null)
    {
        if (message is null) throw new ArgumentNullException(nameof(message));
        if (message.Role == AiMessageRole.Assistant) { providerId = Key(providerId, 120); modelId = Key(modelId, 160); }
        else if (providerId is not null || modelId is not null) throw new DomainValidationException("Only actual assistant responses carry provider/model attribution.");
        lock (_gate)
        {
            var item = Find(projectId, conversationId);
            if (item.Archived) throw new DomainValidationException("Archived conversation is read-only.");
            if (item.Messages.Count >= 200 || item.Messages.Sum(m => m.Message.Content.Length) + message.Content.Length > 256000)
                throw new DomainValidationException("Conversation memory budget exceeded; export/delete explicitly. No silent history truncation.");
            _items[(projectId, conversationId)] = item with { Messages = Array.AsReadOnly(item.Messages.Append(new AttributedConversationMessage(message, providerId, modelId)).ToArray()) };
        }
    }
    public ConversationContext BuildContext(string projectId, string conversationId, int maximumCharacters)
    {
        if (maximumCharacters is < 1 or > 128000) throw new DomainValidationException("Context character budget outside bounds.");
        lock (_gate)
        {
            var item = Find(projectId, conversationId); var selected = new List<AttributedConversationMessage>(); var count = 0;
            // Keep only contiguous complete user+assistant turns. Never start with orphan assistant or silently cut a message.
            var end = item.Messages.Count;
            if (end > 0 && item.Messages[end - 1].Message.Role == AiMessageRole.User) end--;
            while (end >= 2)
            {
                var user = item.Messages[end - 2]; var assistant = item.Messages[end - 1];
                if (user.Message.Role != AiMessageRole.User || assistant.Message.Role != AiMessageRole.Assistant) break;
                var cost = user.Message.Content.Length + assistant.Message.Content.Length;
                if (count + cost > maximumCharacters) break;
                selected.Insert(0, assistant); selected.Insert(0, user); count += cost; end -= 2;
            }
            return new(selected.AsReadOnly(), item.Messages.Count - selected.Count, count,
                "Whole-turn character budget, NOT tokenizer/context-window certification. Omission is explicit, no generated summary. Current pending user prompt/system rules must be budgeted separately; no automatic provider send.");
        }
    }
    public string ExportJson(string projectId, string conversationId)
    {
        lock (_gate) return JsonSerializer.Serialize(new { schemaVersion = 1, retention = "session-only; explicit export may contain private design text", conversation = Find(projectId, conversationId) });
    }
    private ProjectConversationSnapshot Find(string projectId, string conversationId)
    {
        _ = Key(projectId, 160); _ = Key(conversationId, 160);
        return _items.TryGetValue((projectId, conversationId), out var item) ? item : throw new DomainValidationException("Conversation not found in this project; no cross-project fallback.");
    }
    private static string Key(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) && value.Length <= maximum && !value.Any(char.IsControl) && value == value.Trim()
        ? value : throw new DomainValidationException("Bounded project/conversation/title/provider/model identity required.");
}
