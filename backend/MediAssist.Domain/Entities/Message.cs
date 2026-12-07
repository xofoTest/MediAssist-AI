namespace MediAssist.Domain.Entities;

public sealed class Message : TrackedEntity
{
    public Guid ConversationId { get; set; }
    public string Role { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public int Sequence { get; set; }
    public string? StructuredResponseJson { get; set; }
    public Conversation Conversation { get; set; } = null!;
}
