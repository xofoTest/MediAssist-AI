namespace MediAssist.Domain.Entities;

public sealed class Conversation : TrackedEntity
{
    public Guid UserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public ICollection<Message> Messages { get; set; } = new List<Message>();
}
