namespace MediAssist.Domain.Entities;

public sealed class SymptomSession : TrackedEntity
{
    public Guid UserId { get; set; }
    public ICollection<SymptomEntry> Entries { get; set; } = new List<SymptomEntry>();
}
