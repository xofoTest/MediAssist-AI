using MediAssist.Application.AI;
using Microsoft.Extensions.DependencyInjection;

namespace MediAssist.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAIOrchestrator, AIOrchestrator>();
        return services;
    }
}
