using MediAssist.Application.Abstractions;
using MediAssist.Application.AI;
using Microsoft.Extensions.Configuration;

namespace MediAssist.Infrastructure.Integrations;

public sealed class OpenAIService(IAiProviderClient provider, IConfiguration configuration) : IOpenAIService
{
    public async Task<AIChatResponse> GetHealthResponseAsync(string prompt, CancellationToken cancellationToken = default)
    {
        var maximumCharacters = int.TryParse(configuration["OpenAI:MaxInputCharacters"], out var configuredLimit)
            ? Math.Clamp(configuredLimit, 2_000, 40_000)
            : 18_000;
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > maximumCharacters)
            throw new AiServiceException("The request is empty or exceeds the configured input limit.", 400);
        var separator = prompt.IndexOf("\n\n", StringComparison.Ordinal);
        if (separator <= 0 || separator > 2_000)
            throw new AiServiceException("The AI request was invalid.", 400);

        var systemPrompt = prompt[..separator];
        var userPrompt = prompt[(separator + 2)..];
        var json = await provider.CompleteAsync(systemPrompt, userPrompt, cancellationToken);
        return AIResponseValidator.ParseAndValidate(json);
    }
}
