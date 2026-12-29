using System.Net.Http.Json;

namespace ProfileApi.Services;

public interface IQueueLookup
{
    Task<bool> HasQueuesAsync(Guid organizationId);

    Task ReleaseCounterAssignmentAsync(
        Guid organizationId,
        Guid userId);
}

public class QueueLookup : IQueueLookup
{
    private readonly HttpClient _client;

    private const string BasePath = "api/internal/queues";

    public QueueLookup(HttpClient client)
    {
        _client = client;
    }

    public async Task<bool> HasQueuesAsync(Guid organizationId)
    {
        using var response = await _client.GetAsync(
            $"{BasePath}/organizations/{organizationId}/exists");

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<bool>();
    }

    public async Task ReleaseCounterAssignmentAsync(
        Guid organizationId,
        Guid userId)
    {
        using var response = await _client.PostAsync(
            $"{BasePath}/organizations/{organizationId}/staff/{userId}/release",
            null);

        response.EnsureSuccessStatusCode();
    }
}