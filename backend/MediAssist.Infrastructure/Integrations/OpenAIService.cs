using System.Text;
using MediAssist.Application.Abstractions;
using MediAssist.Application.AI;
using Microsoft.Extensions.Configuration;

namespace MediAssist.Infrastructure.Integrations;

public sealed class OpenAIService(IAiProviderClient provider, IConfiguration configuration, OutputSafetyService? outputSafety = null) : IOpenAIService
{
    public async Task<AIChatResponse> GetHealthResponseAsync(string prompt, CancellationToken cancellationToken = default)
    {
        var maximumCharacters = int.TryParse(configuration["OpenAI:MaxInputCharacters"], out var configuredLimit)
            ? Math.Clamp(configuredLimit, 2_000, 40_000)
            : 18_000;
        var maximumTokens = int.TryParse(configuration["OpenAI:MaxInputTokens"], out var configuredTokenLimit)
            ? Math.Clamp(configuredTokenLimit, 128, 40_000)
            : 6_000;
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > maximumCharacters)
            throw new AiServiceException("The request is empty or exceeds the configured input limit.", 400);
        // UTF-8 bytes are a conservative upper bound for BPE token counts, including non-Latin text.
        // Add headroom for the provider's message framing so the configured cap cannot be exceeded.
        if (Encoding.UTF8.GetByteCount(prompt) + 16 > maximumTokens)
            throw new AiServiceException("The request exceeds the configured input token limit.", 400);
        var separator = prompt.IndexOf("\n\n", StringComparison.Ordinal);
        if (separator <= 0 || separator > 2_000)
            throw new AiServiceException("The AI request was invalid.", 400);

        var systemPrompt = prompt[..separator];
        var userPrompt = prompt[(separator + 2)..];
        var json = await provider.CompleteAsync(systemPrompt, userPrompt, cancellationToken);
        return (outputSafety ?? new OutputSafetyService()).ValidateJson(json);
    }
}
