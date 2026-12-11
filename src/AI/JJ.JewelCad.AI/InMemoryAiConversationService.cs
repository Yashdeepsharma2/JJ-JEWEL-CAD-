using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.AI;

/// <summary>Legacy unscoped session API. New project-aware consumers use ProjectConversationWorkspace.</summary>
public sealed class InMemoryAiConversationService : IAiConversationService
{
    private readonly object _gate = new();
    private readonly Dictionary<string, AiConversation> _conversations = new(StringComparer.Ordinal);

    public Task<AiConversation> AddMessageAsync(string conversationId, AiMessage message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateIdentity(conversationId);
        if (message is null) throw new ArgumentNullException(nameof(message));
        lock (_gate)
        {
            _conversations.TryGetValue(conversationId, out var existing);
            if (existing is null && _conversations.Count >= 64) throw new DomainValidationException("Session conversation capacity exceeded.");
            var messages = (existing?.Messages ?? Array.Empty<AiMessage>()).Append(message).ToArray();
            if (messages.Length > 200 || messages.Sum(m => m.Content.Length) > 256000) throw new DomainValidationException("Session message budget exceeded; history is not silently truncated.");
            var result = new AiConversation(conversationId, existing?.ProviderId ?? "unselected", existing?.ModelId ?? "unselected", messages);
            _conversations[conversationId] = result;
            return Task.FromResult(result);
        }
    }

    public Task<AiConversation?> GetAsync(string conversationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested(); ValidateIdentity(conversationId);
        lock (_gate) { _conversations.TryGetValue(conversationId, out var conversation); return Task.FromResult(conversation); }
    }
    private static void ValidateIdentity(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 160 || value.Any(char.IsControl) || value != value.Trim())
            throw new ArgumentException("Bounded conversation ID is required.", nameof(value));
    }
}
