using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MediAssist.Application.AI;

public sealed class AIOrchestrator(IOpenAIService openAiService) : IAIOrchestrator
{
    public async Task<AIChatResponse> ChatAsync(IReadOnlyList<ChatTurn> history, string currentMessage, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(currentMessage) || currentMessage.Length > 10_000)
            throw new ArgumentException("Message must contain 1 to 10000 characters.", nameof(currentMessage));
        var response = await openAiService.GetHealthResponseAsync(
            GeneralHealthPrompt.System + "\n\n" + GeneralHealthPrompt.Build(history, currentMessage), cancellationToken);
        if (response.ResponseType != ResponseType.GeneralHealth)
            throw new AiServiceException("The AI provider returned an invalid response type.", 502);
        return response;
    }

    public async Task<SymptomAnalysisResponse> AnalyzeSymptomsAsync(IReadOnlyList<SymptomFact> symptoms, CancellationToken cancellationToken = default)
    {
        if (symptoms.Count is < 1 or > 20)
            throw new ArgumentException("Provide between 1 and 20 symptom entries.", nameof(symptoms));
        var response = await openAiService.GetHealthResponseAsync(
            SymptomAssistantPrompt.System + "\n\n" + SymptomAssistantPrompt.Build(symptoms), cancellationToken);
        if (response.ResponseType != ResponseType.SymptomInformation)
            throw new AiServiceException("The AI provider returned an invalid response type.", 502);
        return new SymptomAnalysisResponse
        {
            ResponseType = response.ResponseType,
            Message = response.Message,
            FollowUpQuestions = response.FollowUpQuestions,
            PossibleGeneralExplanations = response.PossibleGeneralExplanations,
            WarningSigns = response.WarningSigns,
            CareGuidance = response.CareGuidance,
            Disclaimer = response.Disclaimer,
            Emergency = response.Emergency
        };
    }
}

public static class AIResponseValidator
{
    private const string SafetyDisclaimer = "AI-generated general information only; not a diagnosis or confirmed medical finding. The emergency flag is not a reliable emergency detector. For immediate danger, contact local emergency services.";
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

        return response with { Disclaimer = SafetyDisclaimer };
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
