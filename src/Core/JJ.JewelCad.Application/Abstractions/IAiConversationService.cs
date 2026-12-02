using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IAiConversationService
{
    Task<AiConversation> AddMessageAsync(string conversationId, AiMessage message, CancellationToken cancellationToken);
    Task<AiConversation?> GetAsync(string conversationId, CancellationToken cancellationToken);
}
