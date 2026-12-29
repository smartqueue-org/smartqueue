using System.Net;
using System.Net.Http.Json;

namespace QueueApi.Services;

public class ProfileLookup : IProfileLookup
{
    private readonly HttpClient _client;

    private const string BasePath = "api/internal/profiles";

    public ProfileLookup(HttpClient client)
    {
        _client = client;
    }

    public async Task<string?> GetOrganizationNameAsync(
        Guid organizationId)
    {
        var names = await GetOrganizationNamesAsync([organizationId]);

        return names.TryGetValue(organizationId, out var name)
            ? name
            : null;
    }

    public async Task<IReadOnlyDictionary<Guid, string>>
        GetOrganizationNamesAsync(IEnumerable<Guid> organizationIds)
    {
        var ids = NormalizeIds(organizationIds);

        if (ids.Length == 0)
            return new Dictionary<Guid, string>();

        using var response = await _client.PostAsJsonAsync(
            $"{BasePath}/organizations/batch",
            ids);

        response.EnsureSuccessStatusCode();

        var organizations =
            await response.Content.ReadFromJsonAsync<List<OrganizationName>>()
            ?? throw new InvalidOperationException(
                "ProfileApi returned an invalid organization response.");

        return organizations.ToDictionary(x => x.Id, x => x.Name);
    }

    public Task<ProfileUser?> GetUserAsync(Guid userId)
    {
        return GetOrDefaultAsync<ProfileUser>(
            $"{BasePath}/users/{userId}");
    }

    public Task<ProfileUser?> GetUserByClerkIdAsync(
        string clerkUserId)
    {
        if (string.IsNullOrWhiteSpace(clerkUserId))
            return Task.FromResult<ProfileUser?>(null);

        return GetOrDefaultAsync<ProfileUser>(
            $"{BasePath}/users/by-clerk/{Uri.EscapeDataString(clerkUserId)}");
    }

    public async Task<string?> GetOrganizationRoleAsync(
        Guid userId,
        Guid organizationId)
    {
        var result = await GetOrDefaultAsync<RoleResponse>(
            $"{BasePath}/users/{userId}/organizations/{organizationId}/role");

        return result?.Role;
    }

    public async Task<bool> HasOperationalMembershipAsync(Guid userId)
    {
        using var response = await _client.GetAsync(
            $"{BasePath}/users/{userId}/operational-membership");

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<bool>();
    }

    public async Task<IReadOnlyDictionary<Guid, string>>
        GetUserNamesAsync(IEnumerable<Guid> userIds)
    {
        var ids = NormalizeIds(userIds);

        if (ids.Length == 0)
            return new Dictionary<Guid, string>();

        using var response = await _client.PostAsJsonAsync(
            $"{BasePath}/users/batch",
            ids);

        response.EnsureSuccessStatusCode();

        var users =
            await response.Content.ReadFromJsonAsync<List<ProfileUser>>()
            ?? throw new InvalidOperationException(
                "ProfileApi returned an invalid user response.");

        return users.ToDictionary(
            x => x.Id,
            x => $"{x.FirstName} {x.LastName}".Trim());
    }

    private async Task<T?> GetOrDefaultAsync<T>(string path)
        where T : class
    {
        using var response = await _client.GetAsync(path);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<T>()
            ?? throw new InvalidOperationException(
                "ProfileApi returned an invalid response.");
    }

    private static Guid[] NormalizeIds(IEnumerable<Guid> ids)
    {
        return ids
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
    }

    private sealed class OrganizationName
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;
    }

    private sealed class RoleResponse
    {
        public string Role { get; init; } = string.Empty;
    }
    
    public async Task<bool> DeleteOrganizationAsync(Guid organizationId)
    {
        using var response = await _client.DeleteAsync(
            $"{BasePath}/organizations/{organizationId}");

        if (response.StatusCode == HttpStatusCode.NotFound)
            return false;

        response.EnsureSuccessStatusCode();

        return true;
    }
}