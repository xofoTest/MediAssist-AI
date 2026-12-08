using System.Security.Claims;
using MediAssist.API.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MediAssist.Tests;

public sealed class PrivacyLoggingTests
{
    [Fact]
    public async Task Request_log_records_outcome_without_path_query_body_or_identity()
    {
        var logger = new RecordingLogger();
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/chat/conversations/private-resource-id/messages";
        context.Request.QueryString = new QueryString("?email=person@example.test");
        context.Request.Headers.Authorization = "Bearer private-access-token";
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "private-user-id")], "test"));
        var middleware = new PrivacyRequestLoggingMiddleware(_ =>
        {
            context.Response.StatusCode = StatusCodes.Status201Created;
            return Task.CompletedTask;
        }, logger);

        await middleware.InvokeAsync(context);

        var entry = Assert.Single(logger.Entries);
        Assert.Contains("201", entry);
        Assert.DoesNotContain("private-resource-id", entry);
        Assert.DoesNotContain("person@example.test", entry);
        Assert.DoesNotContain("private-access-token", entry);
        Assert.DoesNotContain("private-user-id", entry);
    }

    private sealed class RecordingLogger : ILogger<PrivacyRequestLoggingMiddleware>
    {
        public List<string> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add(formatter(state, exception));
    }
}
