namespace JJ.JewelCad.Customer;

public sealed class ConversationMessageViewModel
{
    public ConversationMessageViewModel(string role, string text, bool isUser, DateTimeOffset createdAt, string? providerId = null, string? modelId = null)
    {
        ProviderId = providerId;
        ModelId = modelId;
        Role = string.IsNullOrWhiteSpace(role) ? throw new ArgumentException("A message role is required.", nameof(role)) : role;
        Text = string.IsNullOrWhiteSpace(text) ? throw new ArgumentException("A message body is required.", nameof(text)) : text;
        IsUser = isUser;
        CreatedAt = createdAt.ToLocalTime();
    }

    public string? ProviderId { get; }
    public string? ModelId { get; }
    public string Role { get; }
    public string Text { get; }
    public bool IsUser { get; }
    public string TimeLabel => CreatedAt.ToString("t");
    public DateTimeOffset CreatedAt { get; }
}
