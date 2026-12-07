using System.Diagnostics;

namespace MediAssist.API.Services;

/// <summary>Logs request outcome only; never records URLs with identifiers, bodies, claims, or health content.</summary>
public sealed class PrivacyRequestLoggingMiddleware(RequestDelegate next, ILogger<PrivacyRequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            await next(context);
        }
        finally
        {
            timer.Stop();
            // Deliberately omit path, query, user ID, request body, tokens, and exception detail.
            logger.LogInformation("API request completed with status {StatusCode} in {ElapsedMilliseconds} ms",
                context.Response.StatusCode, timer.ElapsedMilliseconds);
        }
    }
}
