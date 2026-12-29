using System.Net;
using System.Net.Http.Json;
using ProfileApi.Repositories.Interfaces;

namespace ProfileApi.Services;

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

    public async Task<OrganizationDeletionResult>
        DeleteOrganizationAsync(Guid organizationId)
    {
        using var response = await _client.DeleteAsync(
            $"{BasePath}/organizations/{organizationId}");

        if (response.StatusCode == HttpStatusCode.Conflict)
            return OrganizationDeletionResult.HasQueues;

        if (response.StatusCode == HttpStatusCode.NotFound)
            return OrganizationDeletionResult.NotFound;

        response.EnsureSuccessStatusCode();

        return OrganizationDeletionResult.Deleted;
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