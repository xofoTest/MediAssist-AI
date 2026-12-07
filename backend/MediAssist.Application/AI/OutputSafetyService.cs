namespace MediAssist.Application.AI;

/// <summary>Validates structured AI output and attaches mandatory user-facing safety metadata.</summary>
public sealed class OutputSafetyService
{
    public const string StandardDisclaimer = "MediAssist provides general health information only, not a diagnosis, treatment plan, or substitute for professional care. AI can make mistakes.";
    public const string StandardLimitations = "This service cannot examine you or diagnose conditions, verify information, or identify every emergency. Do not rely on it for urgent decisions.";

    public AIChatResponse ValidateJson(string json) => ApplyGuidance(AIResponseValidator.ParseAndValidate(json));

    public AIChatResponse ApplyGuidance(AIChatResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (string.IsNullOrWhiteSpace(response.Message) || response.Message.Length > 10_000 ||
            string.IsNullOrWhiteSpace(response.CareGuidance) || response.CareGuidance.Length > 4_000 ||
            response.FollowUpQuestions is null || response.PossibleGeneralExplanations is null || response.WarningSigns is null ||
            response.FollowUpQuestions.Count > 10 || response.PossibleGeneralExplanations.Count > 10 || response.WarningSigns.Count > 10)
            throw new AiServiceException("The AI provider returned an invalid structured response.", 502);

        // The provider's emergency flag is never trusted as a detector; only the independent rules can set it.
        return response with
        {
            Emergency = false,
            EmergencyWarning = false,
            Disclaimer = StandardDisclaimer,
            UncertaintyMessage = "There may be important uncertainty or missing context. This response is general information, not a diagnosis.",
            ProfessionalCareGuidance = response.CareGuidance,
            Limitations = StandardLimitations
        };
    }
}
