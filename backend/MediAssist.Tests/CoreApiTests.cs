using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MediAssist.API.Services;
using MediAssist.Application.AI;
using MediAssist.Infrastructure.Identity;
using MediAssist.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace MediAssist.Tests;

public sealed class CoreApiTests : IAsyncLifetime
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid OtherUserId = Guid.NewGuid();
    private readonly CoreApiFactory _factory = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MediAssistDbContext>();
        await db.Database.EnsureCreatedAsync();
        db.Users.AddRange(new ApplicationUser { Id = OwnerId, UserName = "owner", Email = "owner@example.test" },
            new ApplicationUser { Id = OtherUserId, UserName = "other", Email = "other@example.test" });
        await db.SaveChangesAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(OwnerId.ToString()));
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Invalid_and_expired_access_tokens_are_rejected()
    {
        using var anonymous = _factory.CreateClient();
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/chat/conversations")).StatusCode);

        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(OwnerId.ToString(), DateTime.UtcNow.AddMinutes(-1)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/chat/conversations")).StatusCode);
    }

    [Fact]
    public async Task Registered_user_can_create_chat_send_message_and_delete_conversation()
    {
        var email = $"patient-{Guid.NewGuid():N}@example.test";
        var password = $"Aa1!{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(18))}";
        var registration = await _client.PostAsJsonAsync("/api/v1/auth/register", new { email, password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var tokens = await registration.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = tokens.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var currentUser = await _client.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal(email, currentUser.GetProperty("email").GetString());
        var created = await _client.PostAsJsonAsync("/api/v1/chat/conversations", new { });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var conversationId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();

        var message = await _client.PostAsJsonAsync($"/api/v1/chat/conversations/{conversationId}/messages",
            new { text = "What general information is available about occasional headaches?" });
        Assert.Equal(HttpStatusCode.Created, message.StatusCode);
        using (var messageJson = JsonDocument.Parse(await message.Content.ReadAsStringAsync()))
        {
            Assert.Equal("Please tell me how long it has lasted.", messageJson.RootElement.GetProperty("data")
                .GetProperty("assistantMessage").GetProperty("text").GetString());
        }

        var deleted = await _client.DeleteAsync($"/api/v1/chat/conversations/{conversationId}");
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.True((await deleted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/v1/chat/conversations/{conversationId}")).StatusCode);
    }

    [Fact]
    public async Task Conversation_and_message_endpoints_enforce_ownership_validation_and_ordering()
    {
        using var anonymous = _factory.CreateClient();
        var unauthorized = await anonymous.GetAsync("/api/v1/chat/conversations");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        using (var unauthorizedJson = JsonDocument.Parse(await unauthorized.Content.ReadAsStringAsync()))
        {
            Assert.Equal("unauthorized", unauthorizedJson.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("not-a-guid"));
        var invalidUser = await anonymous.GetAsync("/api/v1/chat/conversations");
        Assert.Equal(HttpStatusCode.Unauthorized, invalidUser.StatusCode);
        using (var invalidUserJson = JsonDocument.Parse(await invalidUser.Content.ReadAsStringAsync()))
        {
            Assert.Equal("unauthorized", invalidUserJson.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        var created = await _client.PostAsJsonAsync("/api/v1/chat/conversations", new { userId = OtherUserId });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var conversation = createdJson.RootElement.GetProperty("data");
        var conversationId = conversation.GetProperty("id").GetGuid();
        Assert.Equal("New conversation", conversation.GetProperty("title").GetString());

        var firstMessage = await _client.PostAsJsonAsync($"/api/v1/chat/conversations/{conversationId}/messages", new { text = " I have a headache ", role = "Assistant", userId = OtherUserId });
        Assert.Equal(HttpStatusCode.Created, firstMessage.StatusCode);
        using var firstJson = JsonDocument.Parse(await firstMessage.Content.ReadAsStringAsync());
        var exchange = firstJson.RootElement.GetProperty("data");
        Assert.Equal("User", exchange.GetProperty("userMessage").GetProperty("role").GetString());
        Assert.Equal("I have a headache", exchange.GetProperty("userMessage").GetProperty("text").GetString());
        Assert.Equal("GeneralHealth", exchange.GetProperty("assistantResponse").GetProperty("responseType").GetString());
        Assert.Equal("Please tell me how long it has lasted.", exchange.GetProperty("assistantMessage").GetProperty("text").GetString());

        using (var scope = _factory.Services.CreateScope())
        {
            var writer = scope.ServiceProvider.GetRequiredService<ConversationMessageWriter>();
            await writer.StoreAssistantResponseAsync(OwnerId, conversationId, "Please tell me how long it has lasted.", default);
        }
        var messagesResponse = await _client.GetAsync($"/api/v1/chat/conversations/{conversationId}/messages?page=1&pageSize=1");
        using var messagesJson = JsonDocument.Parse(await messagesResponse.Content.ReadAsStringAsync());
        var page = messagesJson.RootElement.GetProperty("data");
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.Equal("User", page.GetProperty("items")[0].GetProperty("role").GetString());
        Assert.Equal(1, page.GetProperty("items")[0].GetProperty("sequence").GetInt32());
        var secondPage = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/chat/conversations/{conversationId}/messages?page=2&pageSize=1");
        Assert.Equal("Assistant", secondPage.GetProperty("data").GetProperty("items")[0].GetProperty("role").GetString());
        Assert.Equal("GeneralHealth", secondPage.GetProperty("data").GetProperty("items")[0]
            .GetProperty("assistantResponse").GetProperty("responseType").GetString());

        var update = await _client.PatchAsJsonAsync($"/api/v1/chat/conversations/{conversationId}", new { title = "Headache follow-up" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var detail = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/chat/conversations/{conversationId}");
        Assert.Equal("Headache follow-up", detail.GetProperty("data").GetProperty("title").GetString());
        var list = await _client.GetFromJsonAsync<JsonElement>("/api/v1/chat/conversations?page=1&pageSize=1");
        Assert.Equal(1, list.GetProperty("data").GetProperty("totalCount").GetInt32());

        using var otherClient = _factory.CreateClient();
        otherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(OtherUserId.ToString()));
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/chat/conversations/{conversationId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/v1/chat/conversations?page=1&pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"/api/v1/chat/conversations/{conversationId}/messages", new { text = " " })).StatusCode);
        var deletedConversation = await _client.DeleteAsync($"/api/v1/chat/conversations/{conversationId}");
        Assert.Equal(HttpStatusCode.OK, deletedConversation.StatusCode);
        Assert.True((await deletedConversation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/v1/chat/conversations/{conversationId}")).StatusCode);
    }

    [Fact]
    public async Task Symptom_session_endpoints_validate_and_scope_all_resources_to_the_authenticated_user()
    {
        var created = await _client.PostAsync("/api/v1/symptoms/sessions", content: null);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var sessionId = createdJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();
        Assert.Equal("Active", createdJson.RootElement.GetProperty("data").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync($"/api/v1/symptoms/sessions/{sessionId}/analyze", null)).StatusCode);

        var entryResponse = await _client.PostAsJsonAsync($"/api/v1/symptoms/sessions/{sessionId}/entries", new
        {
            symptomName = "Headache",
            duration = "2 hours",
            severity = 6,
            description = "Intermittent pain"
        });
        Assert.Equal(HttpStatusCode.Created, entryResponse.StatusCode);
        using var entryJson = JsonDocument.Parse(await entryResponse.Content.ReadAsStringAsync());
        Assert.Equal("Headache", entryJson.RootElement.GetProperty("data").GetProperty("symptomName").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"/api/v1/symptoms/sessions/{sessionId}/entries", new
        {
            symptomName = "Headache",
            duration = "2 hours",
            severity = 11,
            description = ""
        })).StatusCode);
        var analysisResponse = await _client.PostAsync($"/api/v1/symptoms/sessions/{sessionId}/analyze", null);
        Assert.Equal(HttpStatusCode.Created, analysisResponse.StatusCode);
        using var analysisJson = JsonDocument.Parse(await analysisResponse.Content.ReadAsStringAsync());
        Assert.Equal("SymptomInformation", analysisJson.RootElement.GetProperty("data").GetProperty("analysis")
            .GetProperty("responseType").GetString());

        var updated = await _client.PatchAsJsonAsync($"/api/v1/symptoms/sessions/{sessionId}", new { status = "completed" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var updatedJson = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
        Assert.Equal("Completed", updatedJson.RootElement.GetProperty("data").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PatchAsJsonAsync($"/api/v1/symptoms/sessions/{sessionId}", new { status = "Unknown" })).StatusCode);

        var details = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/symptoms/sessions/{sessionId}");
        Assert.Single(details.GetProperty("data").GetProperty("entries").EnumerateArray());
        Assert.Single(details.GetProperty("data").GetProperty("analyses").EnumerateArray());
        var list = await _client.GetFromJsonAsync<JsonElement>("/api/v1/symptoms/sessions?page=1&pageSize=10");
        Assert.Equal(1, list.GetProperty("data").GetProperty("totalCount").GetInt32());

        using var otherClient = _factory.CreateClient();
        otherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(OtherUserId.ToString()));
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/symptoms/sessions/{sessionId}")).StatusCode);
        var deletedSession = await _client.DeleteAsync($"/api/v1/symptoms/sessions/{sessionId}");
        Assert.Equal(HttpStatusCode.OK, deletedSession.StatusCode);
        Assert.True((await deletedSession.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/v1/symptoms/sessions/{sessionId}")).StatusCode);
    }

    [Fact]
    public async Task Emergency_message_short_circuits_ai_and_returns_urgent_guidance()
    {
        var created = await _client.PostAsJsonAsync("/api/v1/chat/conversations", new { });
        var conversationId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();
        var response = await _client.PostAsJsonAsync($"/api/v1/chat/conversations/{conversationId}/messages",
            new { text = "I have severe chest pain and difficulty breathing right now." });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var exchange = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var safety = exchange.GetProperty("assistantResponse");
        Assert.True(safety.GetProperty("emergencyWarning").GetBoolean());
        Assert.True(safety.GetProperty("emergency").GetBoolean());
        Assert.Contains("112", safety.GetProperty("careGuidance").GetString());
        Assert.DoesNotContain("Please tell me how long", exchange.GetProperty("assistantMessage").GetProperty("text").GetString());
    }

    [Fact]
    public async Task AI_backed_requests_are_limited_to_thirty_per_user_per_minute()
    {
        var created = await _client.PostAsJsonAsync("/api/v1/chat/conversations", new { });
        var conversationId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();
        var statuses = new List<HttpStatusCode>();
        for (var index = 0; index < 31; index++)
        {
            var response = await _client.PostAsJsonAsync($"/api/v1/chat/conversations/{conversationId}/messages",
                new { text = "What general information is available about occasional headaches?" });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(30, statuses.Count(status => status == HttpStatusCode.Created));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    private static string CreateToken(string userId, DateTime? expires = null)
    {
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-bytes-long")), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken("MediAssist", "MediAssist.Client",
            [new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()), new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            expires: expires ?? DateTime.UtcNow.AddMinutes(5), signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public sealed class TestAiOrchestrator : IAIOrchestrator
{
    public Task<AIChatResponse> ChatAsync(IReadOnlyList<ChatTurn> history, string currentMessage, CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateResponse(ResponseType.GeneralHealth));

    public Task<SymptomAnalysisResponse> AnalyzeSymptomsAsync(IReadOnlyList<SymptomFact> symptoms, CancellationToken cancellationToken = default) =>
        Task.FromResult(new SymptomAnalysisResponse
        {
            ResponseType = ResponseType.SymptomInformation,
            Message = "Headaches can have many causes; this information cannot identify the cause.",
            FollowUpQuestions = ["When did it begin?"],
            PossibleGeneralExplanations = ["Common causes include tension or dehydration."],
            WarningSigns = ["Seek urgent care for sudden severe pain."],
            CareGuidance = "Seek medical advice if symptoms persist or worsen.",
            Disclaimer = "This is general information, not a diagnosis.",
            Emergency = false
        });

    private static AIChatResponse CreateResponse(ResponseType type) => new()
    {
        ResponseType = type,
        Message = "Please tell me how long it has lasted.",
        FollowUpQuestions = ["How long have you had this symptom?"],
        PossibleGeneralExplanations = ["Many causes are possible."],
        WarningSigns = ["Seek urgent help for severe or rapidly worsening symptoms."],
        CareGuidance = "Consider professional evaluation if this persists or worsens.",
        Disclaimer = "This is general information, not a diagnosis.",
        Emergency = false
    };
}

public sealed class CoreApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public CoreApiFactory()
    {
        _connection.Open();
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Host=localhost;Database=mediassist_test;Username=test;Password=test");
        Environment.SetEnvironmentVariable("Jwt__SigningKey", "test-signing-key-with-at-least-32-bytes-long");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "MediAssist");
        Environment.SetEnvironmentVariable("Jwt__Audience", "MediAssist.Client");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<MediAssistDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<MediAssistDbContext>>();
            services.RemoveAll<MediAssistDbContext>();
            services.AddDbContext<MediAssistDbContext>(options => options.UseSqlite(_connection));
            services.RemoveAll<IAIOrchestrator>();
            services.AddScoped<IAIOrchestrator, TestAiOrchestrator>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}
