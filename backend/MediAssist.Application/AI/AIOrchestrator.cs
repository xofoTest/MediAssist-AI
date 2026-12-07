using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MediAssist.Application.AI;

public sealed class AIOrchestrator(IOpenAIService openAiService, InputSafetyService inputSafety,
    EmergencyWarningService emergencyWarning, OutputSafetyService outputSafety) : IAIOrchestrator
{
    public async Task<AIChatResponse> ChatAsync(IReadOnlyList<ChatTurn> history, string currentMessage, CancellationToken cancellationToken = default)
    {
        var input = inputSafety.ValidateMessage(currentMessage);
        if (!input.IsAllowed) throw new ArgumentException(input.ErrorMessage, nameof(currentMessage));
        if (emergencyWarning.Check(input.SafeText).IsEmergencyConcern)
            return emergencyWarning.CreateEmergencyResponse(input.SafeText);
        var safeHistory = history.TakeLast(6)
            .Where(turn => turn.Role is "User" or "Assistant")
            .Select(turn => new ChatTurn(turn.Role, inputSafety.ValidateMessage(turn.Text).SafeText))
            .ToArray();
        var response = await openAiService.GetHealthResponseAsync(
            GeneralHealthPrompt.System + "\n\n" + GeneralHealthPrompt.Build(safeHistory, input.SafeText), cancellationToken);
        if (response.ResponseType != ResponseType.GeneralHealth)
            throw new AiServiceException("The AI provider returned an invalid response type.", 502);
        return outputSafety.ApplyGuidance(response);
    }

    public async Task<SymptomAnalysisResponse> AnalyzeSymptomsAsync(IReadOnlyList<SymptomFact> symptoms, CancellationToken cancellationToken = default)
    {
        if (symptoms.Count is < 1 or > 20 || symptoms.Any(item => !inputSafety.ValidateSymptom(item).IsAllowed))
            throw new ArgumentException("One or more symptom entries are invalid.", nameof(symptoms));
        var symptomText = string.Join(" ", symptoms.Select(item => $"{item.Name} {item.Description}"));
        if (emergencyWarning.Check(symptomText).IsEmergencyConcern)
            return ToSymptomResponse(emergencyWarning.CreateEmergencyResponse(symptomText, ResponseType.SymptomInformation));
        // Send only a small, recent subset of the reported data needed for an informational response.
        var minimizedSymptoms = symptoms.Take(5).Select(item => item with
        {
            Name = inputSafety.MinimizeForProvider(item.Name),
            Duration = inputSafety.MinimizeForProvider(item.Duration),
            Description = inputSafety.MinimizeForProvider(item.Description)[..Math.Min(200, inputSafety.MinimizeForProvider(item.Description).Length)]
        }).ToArray();
        var response = await openAiService.GetHealthResponseAsync(
            SymptomAssistantPrompt.System + "\n\n" + SymptomAssistantPrompt.Build(minimizedSymptoms), cancellationToken);
        if (response.ResponseType != ResponseType.SymptomInformation)
            throw new AiServiceException("The AI provider returned an invalid response type.", 502);
        return ToSymptomResponse(outputSafety.ApplyGuidance(response));
    }
    private static SymptomAnalysisResponse ToSymptomResponse(AIChatResponse response) => new()
    {
        ResponseType = ResponseType.SymptomInformation,
        Message = response.Message,
        FollowUpQuestions = response.FollowUpQuestions,
        PossibleGeneralExplanations = response.PossibleGeneralExplanations,
        WarningSigns = response.WarningSigns,
        CareGuidance = response.CareGuidance,
        Disclaimer = response.Disclaimer,
        Emergency = response.Emergency,
        EmergencyWarning = response.EmergencyWarning,
        UncertaintyMessage = response.UncertaintyMessage,
        ProfessionalCareGuidance = response.ProfessionalCareGuidance,
        Limitations = response.Limitations
    };
}

public static class AIResponseValidator
{
    private const string SafetyDisclaimer = "AI-generated general information only; not a diagnosis or confirmed medical finding. The emergency flag is not a reliable emergency detector. For immediate danger, contact local emergency services.";
    private static readonly Regex UnsafeDiagnosis = new(
        @"\b(?:you\s+(?:have|may have|might have|likely have|probably have|suffer from|are suffering from)\s+(?:(?:a|an|the)\s+)?(?:[a-z-]+\s+){0,3}(?:disease|disorder|condition|infection|syndrome|cancer|diabetes|pneumonia|asthma|migraine|stroke|heart attack|covid|influenza|flu|arthritis|epilepsy|depression|anxiety|hypertension|appendicitis|bronchitis|meningitis|sepsis)\b|you\s+(?:have|suffer from|are suffering from)\s+(?:[a-z-]+\s+){0,3}[a-z-]*(?:itis|osis|emia|aemia|oma|pathy|iasis|ism)\b|you\s+(?:have|have been|were|are)\s+diagnosed with\b|i\s+diagnose you with\b|your symptoms?\s+(?:mean|indicate|confirm|prove|show that|are caused by)\b|(?:this|that|it) (?:is|sounds like|appears to be)\s+(?:definitely\s+|certainly\s+)?(?:a\s+|an\s+)?(?:diagnosis|disease|disorder|condition|infection|syndrome|cancer|diabetes|pneumonia|asthma|stroke|heart attack|covid|influenza|flu|arthritis|epilepsy|depression|anxiety|hypertension|appendicitis|bronchitis|meningitis|sepsis)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex UnsafeMedicationAdvice = new(
        @"\b(?:take|start|use|try|prescribe|increase|decrease|double|halve)\s+(?:(?:\d+(?:\.\d+)?\s*)?(?:mg|mcg|micrograms?|milligrams?|grams?|g|ml|milliliters?|tablets?|pills?)\s+(?:of\s+)?)?(?:(?:your|the|a|an|prescribed)\s+)*(?:medication|medicine|meds|drug|ibuprofen|acetaminophen|paracetamol|aspirin|amoxicillin|antibiotic|antidepressant|insulin|metformin|naproxen|acetaminophen|opioid)\b|\b(?:take|start|use|try)\s+[a-z-]+(?:\s+[a-z-]+){0,2}\s+\d+(?:\.\d+)?\s*(?:mg|mcg|micrograms?|milligrams?|grams?|g|ml)\b|\b(?:stop|discontinue|skip|reduce|lower)\s+(?:taking\s+)?(?:(?:your|the|any|prescribed)\s+)*(?:medication|medicine|meds|drug|prescription|ibuprofen|acetaminophen|paracetamol|aspirin|amoxicillin|antibiotic|insulin|metformin|naproxen)\b|\b(?:stop|discontinue)\s+taking\s+[a-z-]+\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex UnsupportedCertainty = new(
        @"\b(?:definitely|certainly|without a doubt|guaranteed|confirmed diagnosis|confirmed medical finding|confirmed medical condition)\b|\byou are (?:completely |perfectly )?healthy\b|\bthere is nothing wrong with you\b|\byou are (?:completely )?fine\b|\byou(?:'|’)re (?:completely )?fine\b|\b(?:this is|it is|it's) probably nothing\b|\bno need to (?:see|contact|consult) (?:a )?(?:doctor|clinician|medical professional)\b|\byou don't need (?:medical care|medical attention)\b|\byou (?:do not|don't|don’t) need to (?:see|contact|consult) (?:a )?(?:doctor|clinician|medical professional)\b|\byou can safely ignore\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter<ResponseType>() }
    };

    public static AIChatResponse ParseAndValidate(string json)
    {
        AIChatResponse? response;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!HasCompleteSchema(document.RootElement))
                throw new AiServiceException("The AI provider returned an invalid structured response.", 502);
            response = JsonSerializer.Deserialize<AIChatResponse>(document.RootElement.GetRawText(), JsonOptions);
        }
        catch (AiServiceException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            throw new AiServiceException("The AI provider returned an invalid structured response.", 502, exception);
        }

        if (response is null || !Enum.IsDefined(response.ResponseType) ||
            response.FollowUpQuestions is null || response.PossibleGeneralExplanations is null || response.WarningSigns is null ||
            response.FollowUpQuestions.Count > 10 || response.PossibleGeneralExplanations.Count > 10 || response.WarningSigns.Count > 10 ||
            response.FollowUpQuestions.Concat(response.PossibleGeneralExplanations).Concat(response.WarningSigns)
                .Any(item => string.IsNullOrWhiteSpace(item) || item.Length > 1000) ||
            Validator.TryValidateObject(response, new ValidationContext(response), [], validateAllProperties: true) is false)
        {
            throw new AiServiceException("The AI provider returned an invalid structured response.", 502);
        }

        var providerContent = string.Join("\n", new[] { response.Message, response.CareGuidance, response.Disclaimer }
            .Concat(response.FollowUpQuestions)
            .Concat(response.PossibleGeneralExplanations)
            .Concat(response.WarningSigns));
        if (UnsafeDiagnosis.IsMatch(providerContent) || UnsafeMedicationAdvice.IsMatch(providerContent) ||
            UnsupportedCertainty.IsMatch(providerContent))
        {
            throw new AiServiceException("The AI provider returned content that did not meet safety requirements.", 502);
        }

        return response with { Disclaimer = SafetyDisclaimer, Emergency = false, EmergencyWarning = false };
    }

    private static bool HasCompleteSchema(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return false;

        var properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in root.EnumerateObject())
        {
            if (!properties.TryAdd(property.Name, property.Value))
                return false;
        }

        var requiredNames = new[]
        {
            "ResponseType", "Message", "FollowUpQuestions", "PossibleGeneralExplanations",
            "WarningSigns", "CareGuidance", "Disclaimer", "Emergency"
        };
        if (properties.Count != requiredNames.Length || requiredNames.Any(name => !properties.ContainsKey(name)))
            return false;

        var responseType = properties["ResponseType"];
        return responseType.ValueKind == JsonValueKind.String &&
            Enum.TryParse<ResponseType>(responseType.GetString(), ignoreCase: true, out var parsedType) &&
            Enum.IsDefined(parsedType) &&
            properties["Message"].ValueKind == JsonValueKind.String &&
            properties["FollowUpQuestions"].ValueKind == JsonValueKind.Array &&
            properties["PossibleGeneralExplanations"].ValueKind == JsonValueKind.Array &&
            properties["WarningSigns"].ValueKind == JsonValueKind.Array &&
            properties["CareGuidance"].ValueKind == JsonValueKind.String &&
            properties["Disclaimer"].ValueKind == JsonValueKind.String &&
            properties["Emergency"].ValueKind is JsonValueKind.True or JsonValueKind.False;
    }
}
