using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace MediAssist.Application.AI;

[JsonConverter(typeof(JsonStringEnumConverter<ResponseType>))]
public enum ResponseType
{
    GeneralHealth,
    SymptomInformation
}

public record AIChatResponse
{
    public ResponseType ResponseType { get; init; }
    [Required, StringLength(10000, MinimumLength = 1)] public string Message { get; init; } = string.Empty;
    [Required] public IReadOnlyList<string> FollowUpQuestions { get; init; } = [];
    [Required] public IReadOnlyList<string> PossibleGeneralExplanations { get; init; } = [];
    [Required] public IReadOnlyList<string> WarningSigns { get; init; } = [];
    [Required, StringLength(4000, MinimumLength = 1)] public string CareGuidance { get; init; } = string.Empty;
    [Required, StringLength(1000, MinimumLength = 1)] public string Disclaimer { get; init; } = string.Empty;
    public bool Emergency { get; init; }
    public bool EmergencyWarning { get; init; }
    public string UncertaintyMessage { get; init; } = "There may be important uncertainty or missing context.";
    public string ProfessionalCareGuidance { get; init; } = "Consult a qualified health professional when appropriate.";
    public string Limitations { get; init; } = "This service cannot diagnose conditions or identify every emergency.";
}

public sealed record SymptomAnalysisResponse : AIChatResponse;

public sealed record SymptomAnalysisRecordResponse(Guid Id, Guid SessionId, SymptomAnalysisResponse Analysis, DateTimeOffset CreatedAt);

public sealed class AiServiceException(string message, int statusCode, Exception? innerException = null) : Exception(message, innerException)
{
    public int StatusCode { get; } = statusCode;
}

public interface IOpenAIService
{
    Task<AIChatResponse> GetHealthResponseAsync(string prompt, CancellationToken cancellationToken = default);
}

public interface IAIOrchestrator
{
    Task<AIChatResponse> ChatAsync(IReadOnlyList<ChatTurn> history, string currentMessage, CancellationToken cancellationToken = default);
    Task<SymptomAnalysisResponse> AnalyzeSymptomsAsync(IReadOnlyList<SymptomFact> symptoms, CancellationToken cancellationToken = default);
}

public sealed record ChatTurn(string Role, string Text);
public sealed record SymptomFact(string Name, string Duration, int Severity, string Description);
