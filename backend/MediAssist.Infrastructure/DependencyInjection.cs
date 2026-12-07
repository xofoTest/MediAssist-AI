using MediAssist.Application.Abstractions;
using MediAssist.Application.AI;
using MediAssist.Infrastructure.Identity;
using MediAssist.Infrastructure.Integrations;
using MediAssist.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediAssist.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection for PostgreSQL.");

        services.AddDbContext<MediAssistDbContext>(options => options.UseNpgsql(connectionString));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<MediAssistDbContext>();
        services.AddScoped<AuthenticationService>();

        var openAiBaseUrl = configuration["OpenAI:BaseUrl"] ?? "https://api.openai.com/v1/";
        services.AddHttpClient<IAiProviderClient, OpenAiClient>(client =>
        {
            client.BaseAddress = new Uri(openAiBaseUrl, UriKind.Absolute);
            var timeout = int.TryParse(configuration["OpenAI:RequestTimeoutSeconds"], out var configuredTimeout)
                ? Math.Clamp(configuredTimeout, 5, 120)
                : 45;
            client.Timeout = TimeSpan.FromSeconds(timeout);
        });
        services.AddScoped<IOpenAIService, OpenAIService>();

        return services;
    }
}
