using System.Net.Http.Headers;
using System.Text.Json.Serialization;

namespace ProfileApi.Services;

public sealed class ClerkUserClient(HttpClient client)
{
    internal async Task<ClerkUser> GetAsync(
        string userId, string secretKey, CancellationToken cancellationToken = default)
    {
        var user = await GetAsync<ClerkUser>($"users/{Uri.EscapeDataString(userId)}", secretKey, cancellationToken);
        return user?.Id == userId
            ? user
            : throw new HttpRequestException("Clerk returned an invalid user response.");
    }

    internal async Task<ClerkUser> GetByVerifiedPrimaryEmailAsync(string email, string secretKey)
    {
        const int limit = 100;
        var users = await GetAsync<ClerkUser[]>($"users?email_address={Uri.EscapeDataString(email)}&limit={limit}",
            secretKey, CancellationToken.None);
        if (users is null || users.Length >= limit)
            throw new HttpRequestException("Clerk returned an incomplete user lookup response.");

        var matches = users.Where(user => string.Equals(user.GetVerifiedPrimaryEmail(), email, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1 || string.IsNullOrEmpty(matches[0].Id))
            throw new InvalidOperationException($"Expected exactly one Clerk account with '{email}' as its verified primary email.");

        return matches[0];
    }

    private async Task<T?> GetAsync<T>(string path, string secretKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);

        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken);
    }

    internal sealed record ClerkUser(
        string Id,
        [property: JsonPropertyName("first_name")] string? FirstName,
        [property: JsonPropertyName("last_name")] string? LastName,
        [property: JsonPropertyName("primary_email_address_id")] string? PrimaryEmailId,
        [property: JsonPropertyName("email_addresses")] ClerkEmail[]? Emails)
    {
        public string? GetVerifiedPrimaryEmail()
        {
            if (string.IsNullOrWhiteSpace(PrimaryEmailId))
                return null;

            var email = Emails?.FirstOrDefault(address => address.Id == PrimaryEmailId);
            return email?.Verification?.Status == "verified" && !string.IsNullOrWhiteSpace(email.Address)
                ? email.Address.Trim()
                : null;
        }
    }

    internal sealed record ClerkEmail(
        string Id,
        [property: JsonPropertyName("email_address")] string? Address,
        ClerkVerification? Verification);

    internal sealed record ClerkVerification(string Status);
}
