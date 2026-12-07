namespace MediAssist.Application.Abstractions;

public interface IAiProviderClient
{
    Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default);
}
