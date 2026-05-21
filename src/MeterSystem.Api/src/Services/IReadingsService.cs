using MeterSystem.Shared.Models;

namespace MeterSystem.Api.Services;

public interface IReadingsService
{
    Task ProcessReadingsAsync(ReadingsRequest request);
}

public class ReadingsService : IReadingsService
{
    public async Task ProcessReadingsAsync(ReadingsRequest request)
    {
        // This would handle any API-specific processing
        // For now, just validation is done in the endpoint
        await Task.CompletedTask;
    }
}
