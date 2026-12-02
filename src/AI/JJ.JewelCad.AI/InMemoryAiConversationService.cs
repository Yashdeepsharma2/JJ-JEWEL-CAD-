using System.Collections.Concurrent;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.AI;

public sealed class InMemoryAiConversationService : IAiConversationService
{
    private readonly ConcurrentDictionary<string, AiConversation> _conversations = new(StringComparer.Ordinal);

    public Task<AiConversation> AddMessageAsync(string conversationId, AiMessage message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(conversationId)) throw new ArgumentException("Conversation ID is required.", nameof(conversationId));
        if (message is null) throw new ArgumentNullException(nameof(message));
        var result = _conversations.AddOrUpdate(
            conversationId,
            _ => new AiConversation(conversationId, "unselected", "unselected", new[] { message }),
            (_, existing) => new AiConversation(existing.ConversationId, existing.ProviderId, existing.ModelId, existing.Messages.Concat(new[] { message }).TakeLast(500)));
        return Task.FromResult(result);
    }

    public Task<AiConversation?> GetAsync(string conversationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _conversations.TryGetValue(conversationId, out var conversation);
        return Task.FromResult(conversation);
    }
}
