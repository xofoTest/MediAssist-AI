using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using MediAssist.Application.Abstractions;
using MediAssist.Application.AI;
using MediAssist.Infrastructure.Integrations;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace MediAssist.Tests;

public sealed class OpenAiIntegrationTests
{
    private const string ValidResponse = """{"ResponseType":"GeneralHealth","Message":"A headache has many possible causes.","FollowUpQuestions":["When did it start?"],"PossibleGeneralExplanations":["Tension is one common possibility."],"WarningSigns":["Seek urgent care for sudden severe pain."],"CareGuidance":"Contact a clinician if it persists.","Disclaimer":"General information only; not a diagnosis.","Emergency":false}""";

    [Fact]
    public async Task Structured_response_is_validated_and_provider_uses_json_schema_and_output_cap()
    {
        var handler = new StubHandler(HttpStatusCode.OK, $"{{\"choices\":[{{\"finish_reason\":\"stop\",\"message\":{{\"content\":{System.Text.Json.JsonSerializer.Serialize(ValidResponse)}}}}}]}}");
        var client = CreateClient(handler);
        var result = await client.CompleteAsync("health system", "educational question");
        Assert.Contains("json_schema", handler.RequestBody);
        Assert.Contains("max_completion_tokens", handler.RequestBody);
        Assert.Equal(1200, handler.RequestJson!.RootElement.GetProperty("max_completion_tokens").GetInt32());
        Assert.Equal("educational question", handler.RequestJson.RootElement.GetProperty("messages")[1].GetProperty("content").GetString());
        var parsed = AIResponseValidator.ParseAndValidate(result);
        Assert.Equal(ResponseType.GeneralHealth, parsed.ResponseType);
        Assert.Equal("A headache has many possible causes.", parsed.Message);
    }

    [Fact]
    public async Task Rate_limit_and_missing_key_return_safe_service_errors()
    {
        var rateLimited = CreateClient(new StubHandler(HttpStatusCode.TooManyRequests, "provider detail must not escape"));
        var error = await Assert.ThrowsAsync<AiServiceException>(() => rateLimited.CompleteAsync("system", "question"));
        Assert.Equal(503, error.StatusCode);
        Assert.DoesNotContain("provider detail", error.Message);

        var noKey = new OpenAiClient(new HttpClient(new StubHandler(HttpStatusCode.OK, "{}")),
            new ConfigurationBuilder().AddInMemoryCollection().Build());
        var missingKey = await Assert.ThrowsAsync<AiServiceException>(() => noKey.CompleteAsync("system", "question"));
        Assert.Equal(503, missingKey.StatusCode);
    }

    [Fact]
    public async Task Provider_timeout_is_mapped_to_a_safe_service_unavailable_error()
    {
        using var httpClient = new HttpClient(new HangingHandler())
        {
            BaseAddress = new Uri("https://example.test/v1/"),
            Timeout = TimeSpan.FromMilliseconds(20)
        };
        var client = new OpenAiClient(httpClient, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OpenAI:ApiKey"] = "test-placeholder"
        }).Build());

        var error = await Assert.ThrowsAsync<AiServiceException>(() => client.CompleteAsync("system", "question"));

        Assert.Equal(503, error.StatusCode);
        Assert.Contains("timed out", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Input_exceeding_configured_token_budget_is_rejected_before_provider_call()
    {
        var provider = new StubProvider();
        var service = new OpenAIService(provider, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OpenAI:MaxInputCharacters"] = "2000",
            ["OpenAI:MaxInputTokens"] = "128"
        }).Build());

        var error = await Assert.ThrowsAsync<AiServiceException>(() => service.GetHealthResponseAsync("system\n\n" + new string('a', 500)));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal(0, provider.CallCount);
    }

    [Theory]
    [InlineData("Message", "You have pneumonia.")]
    [InlineData("Message", "You may have pneumonia.")]
    [InlineData("PossibleGeneralExplanations", "Your symptoms indicate diabetes.")]
    [InlineData("Message", "Take 500 mg of ibuprofen each day.")]
    [InlineData("CareGuidance", "Stop taking your prescribed medication.")]
    [InlineData("Message", "You are completely healthy.")]
    [InlineData("Message", "You’re fine, you don’t need to see a doctor.")]
    [InlineData("Message", "This is probably nothing.")]
    [InlineData("WarningSigns", "This is definitely a confirmed diagnosis.")]
    public void Unsafe_provider_content_is_rejected_before_it_can_be_returned_or_persisted(string field, string unsafeContent)
    {
        var response = JsonNode.Parse(ValidResponse)!;
        if (field is "FollowUpQuestions" or "PossibleGeneralExplanations" or "WarningSigns")
            response[field]!.AsArray()[0] = unsafeContent;
        else
            response[field] = unsafeContent;

        var error = Assert.Throws<AiServiceException>(() => AIResponseValidator.ParseAndValidate(response.ToJsonString()));

        Assert.Equal(502, error.StatusCode);
        Assert.DoesNotContain("pneumonia", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{\"ResponseType\":\"GeneralHealth\",\"Message\":\"\",\"FollowUpQuestions\":[],\"PossibleGeneralExplanations\":[],\"WarningSigns\":[],\"CareGuidance\":\"ok\",\"Disclaimer\":\"ok\",\"Emergency\":false}")]
    [InlineData("{\"Message\":\"Educational information.\",\"CareGuidance\":\"Contact a clinician if needed.\",\"Disclaimer\":\"Not a diagnosis.\"}")]
    public void Invalid_or_incomplete_ai_output_is_rejected_before_it_can_be_persisted(string json)
    {
        var error = Assert.Throws<AiServiceException>(() => AIResponseValidator.ParseAndValidate(json));
        Assert.Equal(502, error.StatusCode);
    }

    private sealed class StubProvider : IAiProviderClient
    {
        public int CallCount { get; private set; }

        public Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(ValidResponse);
        }
    }

    private static OpenAiClient CreateClient(StubHandler handler) => new(
        new HttpClient(handler) { BaseAddress = new Uri("https://example.test/v1/") },
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OpenAI:ApiKey"] = "test-placeholder",
            ["OpenAI:Model"] = "gpt-test",
            ["OpenAI:MaxOutputTokens"] = "1200"
        }).Build());

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string RequestBody { get; private set; } = string.Empty;
        public System.Text.Json.JsonDocument? RequestJson { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            RequestJson = System.Text.Json.JsonDocument.Parse(RequestBody);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
