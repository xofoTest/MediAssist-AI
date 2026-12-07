using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using MediAssist.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace MediAssist.Tests;

public sealed class AuthenticationFlowTests : IAsyncLifetime
{
    private const string Email = "patient@example.test";
    private static readonly string Password = $"Aa1!{Convert.ToHexString(RandomNumberGenerator.GetBytes(18))}";
    private readonly AuthenticationApiFactory _factory = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<MediAssistDbContext>().Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Registration_login_refresh_logout_and_current_user_flow()
    {
        var invalidRegistration = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = "invalid@example.test",
            password = Convert.ToHexString(RandomNumberGenerator.GetBytes(4))
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidRegistration.StatusCode);

        var registration = await _client.PostAsJsonAsync("/api/v1/auth/register", new { email = Email, password = Password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var registeredTokens = await registration.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(registeredTokens);
        Assert.Equal(15, (int)Math.Round((registeredTokens.AccessTokenExpiresAt - DateTimeOffset.UtcNow).TotalMinutes));

        var duplicate = await _client.PostAsJsonAsync("/api/v1/auth/register", new { email = Email, password = Password });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var badLogin = await _client.PostAsJsonAsync("/api/v1/auth/login", new { email = Email, password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)) });
        Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new { email = Email, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginTokens = await login.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(loginTokens);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", registeredTokens.AccessToken);
        var me = await _client.GetFromJsonAsync<UserResponse>("/api/v1/auth/me");
        Assert.Equal(Email, me!.Email);
        Assert.NotEqual(Guid.Empty, me.Id);

        var refresh = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = registeredTokens.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var rotated = await refresh.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(rotated);
        Assert.NotEqual(registeredTokens.RefreshToken, rotated.RefreshToken);

        var oldRefresh = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = registeredTokens.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginTokens.AccessToken);
        var logout = await _client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = loginTokens.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var revoked = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = loginTokens.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);

        _client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    private sealed record TokenResponse(string AccessToken, string RefreshToken, DateTimeOffset AccessTokenExpiresAt);
    private sealed record UserResponse(Guid Id, string Email, string UserName);
}

public sealed class AuthenticationApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public AuthenticationApiFactory()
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
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
        }
    }
}
