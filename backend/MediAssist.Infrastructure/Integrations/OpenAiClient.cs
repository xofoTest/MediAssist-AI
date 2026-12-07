using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MediAssist.Application.Abstractions;
using MediAssist.Application.AI;
using Microsoft.Extensions.Configuration;

namespace MediAssist.Infrastructure.Integrations;

public sealed class OpenAiClient(HttpClient httpClient, IConfiguration configuration) : IAiProviderClient
{
    private static readonly object ResponseSchema = new
    {
        type = "object",
        properties = new Dictionary<string, object>
        {
            ["ResponseType"] = new { type = "string", @enum = new[] { "GeneralHealth", "SymptomInformation" } },
            ["Message"] = new { type = "string" },
            ["FollowUpQuestions"] = new { type = "array", items = new { type = "string" } },
            ["PossibleGeneralExplanations"] = new { type = "array", items = new { type = "string" } },
            ["WarningSigns"] = new { type = "array", items = new { type = "string" } },
            ["CareGuidance"] = new { type = "string" },
            ["Disclaimer"] = new { type = "string" },
            ["Emergency"] = new { type = "boolean" }
        },
        required = new[] { "ResponseType", "Message", "FollowUpQuestions", "PossibleGeneralExplanations", "WarningSigns", "CareGuidance", "Disclaimer", "Emergency" },
        additionalProperties = false
    };

    public async Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken = default)
    {
        var apiKey = configuration["OpenAI:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new AiServiceException("OpenAI is not configured on the backend.", 503);

        var maxOutputTokens = ReadBoundedSetting("OpenAI:MaxOutputTokens", 1200, 128, 4000);
        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            model = configuration["OpenAI:Model"] ?? "gpt-4o-mini",
            messages = new[] { new { role = "system", content = systemPrompt }, new { role = "user", content = userPrompt } },
            max_completion_tokens = maxOutputTokens,
            response_format = new { type = "json_schema", json_schema = new { name = "mediassist_health_response", strict = true, schema = ResponseSchema } }
        }), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiServiceException("The AI provider request timed out.", 503, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new AiServiceException("The AI provider is unavailable. Please try again later.", 503, exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var mappedStatus = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500 ? 503 : 502;
                throw new AiServiceException("The AI provider could not complete the request. Please try again later.", mappedStatus);
            }

            try
            {
                await using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var result = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
                var choice = result.RootElement.GetProperty("choices")[0];
                if (choice.TryGetProperty("finish_reason", out var reason) && reason.GetString() == "length")
                    throw new AiServiceException("The AI provider response exceeded its output limit.", 502);
                return choice.GetProperty("message").GetProperty("content").GetString()
                    ?? throw new AiServiceException("The AI provider returned an empty response.", 502);
            }
            catch (AiServiceException) { throw; }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
            {
                throw new AiServiceException("The AI provider returned an invalid response.", 502, exception);
            }
        }
    }

    private int ReadBoundedSetting(string key, int fallback, int minimum, int maximum)
    {
        var configured = configuration[key];
        if (!int.TryParse(configured, out var value)) value = fallback;
        return Math.Clamp(value, minimum, maximum);
    }
}
