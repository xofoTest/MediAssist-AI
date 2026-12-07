using System.Text.RegularExpressions;

namespace MediAssist.Application.AI;

public sealed record EmergencyWarningResult(bool IsEmergencyConcern, string? Message);

/// <summary>Independent keyword/phrase warning rules, not a diagnostic or complete triage system.</summary>
public sealed class EmergencyWarningService
{
    private static readonly Regex[] WarningPatterns =
    [
        new(@"\b(?:severe|crushing|heavy|intense)\s+(?:chest|chest-area)\s+(?:pain|pressure|tightness)\b|\b(?:chest pain|chest pressure)\b.{0,60}\b(?:severe|crushing|right now|difficulty breathing|shortness of breath)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\b(?:difficulty|trouble|struggling)\s+(?:breathing|to breathe)\b|\b(?:cannot|can't|unable to)\s+breathe\b|\bsevere shortness of breath\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\b(?:sudden|new)\s+(?:weakness|numbness)(?:\s+(?:on|in)\s+(?:one|the|my)\s+side)?\b|\bsuddenly\s+(?:have|feel|develop(?:ed)?)\s+(?:new\s+)?(?:weakness|numbness)\b|\b(?:face drooping|difficulty speaking|slurred speech|suddenly cannot speak)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\b(?:unconscious|unresponsive|lost consciousness|loss of consciousness|fainted|passed out and (?:won't|will not|cannot) wake|not waking up)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\b(?:severe|uncontrolled|heavy)\s+(?:bleeding|blood loss)\b|\bbleeding (?:will not|won't|cannot) stop\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        new(@"\b(?:severe allergic reaction|anaphylaxis|throat (?:is )?closing|tongue (?:is )?swelling|face (?:is )?swelling).{0,60}\b(?:allerg|breath|swelling|reaction)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
    ];

    public EmergencyWarningResult Check(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return new(false, null);
        if (!WarningPatterns.Any(pattern => pattern.IsMatch(description))) return new(false, null);
        return new(true, "A description may indicate an emergency. Seek emergency help now; do not wait for this service. In India, call 112. Elsewhere, call your local emergency number. If possible, ask someone nearby to stay with you. Automated warnings may miss emergencies; if you are unsure, seek urgent professional help.");
    }

    public AIChatResponse CreateEmergencyResponse(string? description, ResponseType responseType = ResponseType.GeneralHealth)
    {
        var result = Check(description);
        if (!result.IsEmergencyConcern) throw new InvalidOperationException("An emergency response requires a detected warning phrase.");
        return new AIChatResponse
        {
            ResponseType = responseType,
            Message = "I’m concerned by what you described. Please seek emergency help now—do not wait for a response here.",
            FollowUpQuestions = [],
            PossibleGeneralExplanations = [],
            WarningSigns = [result.Message!],
            CareGuidance = result.Message!,
            Disclaimer = OutputSafetyService.StandardDisclaimer,
            Emergency = true,
            EmergencyWarning = true,
            UncertaintyMessage = "This warning is based only on the description shared and cannot identify every emergency.",
            ProfessionalCareGuidance = "Contact emergency services now rather than continuing the chat.",
            Limitations = OutputSafetyService.StandardLimitations
        };
    }
}
