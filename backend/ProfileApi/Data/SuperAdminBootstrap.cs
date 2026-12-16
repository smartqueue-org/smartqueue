using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProfileApi.Models;
using ProfileApi.Services;

namespace ProfileApi.Data;

internal static class SuperAdminBootstrap
{
    public static async Task PromoteAsync(
        ProfileDbContext db, ClerkUserClient clerk, IEnumerable<string> configuredUserIds,
        IEnumerable<string> configuredEmails, string? clerkSecretKey)
    {
        var usersById = new Dictionary<string, ClerkUserClient.ClerkUser>(StringComparer.Ordinal);
        foreach (var email in configuredEmails.Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (email.Length > 320 || !MailAddress.TryCreate(email, out var address) || address.Address != email)
                throw new InvalidOperationException("Set Bootstrap:SuperAdminClerkEmails to the designated email addresses.");

            var user = await clerk.GetByVerifiedPrimaryEmailAsync(email, RequireClerkSecret(clerkSecretKey));
            usersById[user.Id] = user;
        }

        var clerkUserIds = configuredUserIds.Concat(usersById.Keys).Distinct(StringComparer.Ordinal).ToArray();
        if (clerkUserIds.Length == 0 || clerkUserIds.Any(id => !Regex.IsMatch(id, @"\Auser_[A-Za-z0-9]+\z")))
            throw new InvalidOperationException("Configure at least one SuperAdmin Clerk user ID or email.");

        var targetProfiles = db.UserProfiles.Where(user => user.ClerkUserId != null && clerkUserIds.Contains(user.ClerkUserId));
        var existingIds = await targetProfiles.Select(user => user.ClerkUserId!).ToListAsync();
        var newProfiles = new Dictionary<string, UserProfile>(StringComparer.Ordinal);
        foreach (var clerkUserId in clerkUserIds.Except(existingIds))
        {
            if (!usersById.TryGetValue(clerkUserId, out var user))
                user = await clerk.GetAsync(clerkUserId, RequireClerkSecret(clerkSecretKey));

            newProfiles.Add(clerkUserId, CreateProfile(user));
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        // Check for existing admins under the same lock as the promotions.
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE profile.user_profiles IN SHARE ROW EXCLUSIVE MODE");

        var profiles = await targetProfiles.ToDictionaryAsync(user => user.ClerkUserId!);
        if (profiles.Count == clerkUserIds.Length && profiles.Values.All(profile => profile.Role == UserRole.SuperAdmin))
        {
            await transaction.CommitAsync();
            return;
        }

        if (await db.UserProfiles.AnyAsync(user => user.Role == UserRole.SuperAdmin))
            throw new InvalidOperationException("A SuperAdmin already exists. Use the SuperAdmin dashboard to grant additional roles.");

        var newEmails = new HashSet<string>(StringComparer.Ordinal);
        foreach (var clerkUserId in clerkUserIds)
        {
            if (!profiles.TryGetValue(clerkUserId, out var profile))
            {
                if (!newProfiles.TryGetValue(clerkUserId, out profile))
                    throw new InvalidOperationException("A designated profile was removed during bootstrap. Retry the job.");

                if (!newEmails.Add(profile.Email) || await db.UserProfiles.AnyAsync(user => user.Email == profile.Email))
                    throw new InvalidOperationException("The Clerk email already belongs to a different SmartQueue profile.");

                db.UserProfiles.Add(profile);
            }

            profile.Role = UserRole.SuperAdmin;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static string RequireClerkSecret(string? clerkSecretKey)
    {
        if (string.IsNullOrWhiteSpace(clerkSecretKey))
            throw new InvalidOperationException("Set Bootstrap:ClerkSecretKey to look up SuperAdmin accounts in Clerk.");

        return clerkSecretKey;
    }

    private static UserProfile CreateProfile(ClerkUserClient.ClerkUser user)
    {
        var email = user.GetVerifiedPrimaryEmail();
        if (email is null || email.Length > 320)
            throw new InvalidOperationException("Verify the designated Clerk user's primary email before bootstrapping.");

        return new UserProfile
        {
            ClerkUserId = user.Id,
            Email = email,
            FirstName = string.IsNullOrWhiteSpace(user.FirstName) ? "Super" : user.FirstName.Trim(),
            LastName = string.IsNullOrWhiteSpace(user.LastName) ? "Admin" : user.LastName.Trim()
        };
    }
}
