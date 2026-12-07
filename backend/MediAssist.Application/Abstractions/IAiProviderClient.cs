namespace MediAssist.Application.Abstractions;

public interface IAiProviderClient
{
    Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken = default);
}
