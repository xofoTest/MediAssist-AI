using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MediAssist.Application.Abstractions;
using Microsoft.Extensions.Configuration;

namespace MediAssist.Infrastructure.Integrations;

public sealed class OpenAiClient(HttpClient httpClient, IConfiguration configuration) : IAiProviderClient
{
    public async Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default)
    {
        var apiKey = configuration["OpenAI:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("Configure OpenAI:ApiKey on the backend before making AI requests.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(
            JsonSerializer.Serialize(new
            {
                model = configuration["OpenAI:Model"] ?? "gpt-4o-mini",
                messages = new[] { new { role = "user", content = prompt } }
            }),
            Encoding.UTF8,
            "application/json");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var result = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);

        return result.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;
    }
}
