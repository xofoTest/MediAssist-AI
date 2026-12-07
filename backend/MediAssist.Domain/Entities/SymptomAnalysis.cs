namespace MediAssist.Domain.Entities;

public sealed class SymptomAnalysis : TrackedEntity
{
    public Guid SymptomSessionId { get; set; }
    public string ResponseJson { get; set; } = string.Empty;
    public SymptomSession SymptomSession { get; set; } = null!;
}
