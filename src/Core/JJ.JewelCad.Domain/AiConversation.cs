namespace JJ.JewelCad.Domain;

public enum AiMessageRole
{
    System,
    User,
    Assistant
}

public sealed class AiMessage
{
    public AiMessage(AiMessageRole role, string content, DateTimeOffset createdAt)
    {
        if (!Enum.IsDefined(typeof(AiMessageRole), role))
        {
            throw new DomainValidationException("Message role is invalid.", nameof(role));
        }

        Role = role;
        Content = Guard.Required(content, nameof(content), 64_000);
        CreatedAt = createdAt.ToUniversalTime();
    }

    public AiMessageRole Role { get; }
    public string Content { get; }
    public DateTimeOffset CreatedAt { get; }
}

public sealed class AiConversation
{
    private readonly List<AiMessage> _messages;

    public AiConversation(string conversationId, string providerId, string modelId, IEnumerable<AiMessage> messages)
    {
        ConversationId = Guard.Required(conversationId, nameof(conversationId), 160);
        ProviderId = Guard.Required(providerId, nameof(providerId), 120);
        ModelId = Guard.Required(modelId, nameof(modelId), 160);
        _messages = messages?.ToList() ?? throw new ArgumentNullException(nameof(messages));
        if (_messages.Any(m => m is null) || _messages.Count > 200 || _messages.Sum(m => (long)m.Content.Length) > 256000)
        {
            throw new DomainValidationException("Conversation contains null messages or exceeds the supported message/content budget.", nameof(messages));
        }
    }

    public string ConversationId { get; }
    public string ProviderId { get; }
    public string ModelId { get; }
    public IReadOnlyList<AiMessage> Messages => _messages.AsReadOnly();
}
