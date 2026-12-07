namespace MediAssist.Domain.Entities;

public sealed class SymptomEntry : TrackedEntity
{
    public Guid SymptomSessionId { get; set; }
    public string SymptomName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Severity { get; set; }
    public DateTimeOffset Onset { get; set; }
    public string Duration { get; set; } = string.Empty;
    public SymptomSession SymptomSession { get; set; } = null!;
}
