using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IAiConversationService
{
    public Task<AiConversation> AddMessageAsync(string conversationId, AiMessage message, CancellationToken cancellationToken);
    public Task<AiConversation?> GetAsync(string conversationId, CancellationToken cancellationToken);
}
