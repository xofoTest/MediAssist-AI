using MediAssist.Application.Abstractions;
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
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<MediAssistDbContext>();

        var openAiBaseUrl = configuration["OpenAI:BaseUrl"] ?? "https://api.openai.com/v1/";
        services.AddHttpClient<IAiProviderClient, OpenAiClient>(client =>
        {
            client.BaseAddress = new Uri(openAiBaseUrl, UriKind.Absolute);
            client.Timeout = TimeSpan.FromSeconds(60);
        });

        return services;
    }
}
