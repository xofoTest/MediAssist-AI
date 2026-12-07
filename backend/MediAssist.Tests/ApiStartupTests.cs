using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using MediAssist.Application.Abstractions;
using MediAssist.Infrastructure.Identity;
using MediAssist.Infrastructure.Integrations;
using MediAssist.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace MediAssist.Tests;

public sealed class ApiStartupTests : IClassFixture<ApiFactory>
{
    private const string SigningKey = "test-signing-key-with-at-least-32-bytes-long";
    private readonly ApiFactory _factory;

    public ApiStartupTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Cors_preflight_allows_configured_frontend_origin()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/health");
        request.Headers.Add("Origin", "http://localhost:3000");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:3000", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("GET", response.Headers.GetValues("Access-Control-Allow-Methods").Single());
    }

    [Fact]
    public async Task Jwt_authentication_rejects_anonymous_and_wrong_issuer_but_accepts_valid_token()
    {
        using var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/__tests/auth")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new("Bearer", CreateToken("WrongIssuer"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/__tests/auth")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new("Bearer", CreateToken("MediAssist"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/__tests/auth")).StatusCode);
    }

    [Fact]
    public async Task Jwt_authentication_rejects_tokens_after_their_expiration()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", CreateToken("MediAssist", DateTime.UtcNow.AddSeconds(-1)));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/__tests/auth")).StatusCode);
    }

    [Fact]
    public void Startup_service_provider_resolves_postgres_identity_and_ai_services()
    {
        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", services.GetRequiredService<MediAssistDbContext>().Database.ProviderName);
        Assert.IsAssignableFrom<IUserStore<ApplicationUser>>(services.GetRequiredService<IUserStore<ApplicationUser>>());
        Assert.NotNull(services.GetRequiredService<UserManager<ApplicationUser>>());
        Assert.IsType<OpenAiClient>(services.GetRequiredService<IAiProviderClient>());
    }

    private static string CreateToken(string issuer, DateTime? expires = null)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(issuer, "MediAssist.Client", [new Claim(JwtRegisteredClaimNames.Sub, "test-user")],
            expires: expires ?? DateTime.UtcNow.AddMinutes(5), signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public ApiFactory()
    {
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Host=localhost;Database=mediassist_test;Username=test;Password=test");
        Environment.SetEnvironmentVariable("Jwt__SigningKey", "test-signing-key-with-at-least-32-bytes-long");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "MediAssist");
        Environment.SetEnvironmentVariable("Jwt__Audience", "MediAssist.Client");
        Environment.SetEnvironmentVariable("Cors__AllowedOrigins__0", "http://localhost:3000");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(AuthenticationProbeController).Assembly));
    }
}

[ApiController]
[Authorize]
[Route("__tests/auth")]
public sealed class AuthenticationProbeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok();
}
