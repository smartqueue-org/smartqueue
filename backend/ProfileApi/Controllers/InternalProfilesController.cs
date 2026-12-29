using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProfileApi.Data;
using ProfileApi.Infrastructure;
using ProfileApi.Models;

namespace ProfileApi.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes =
    InternalApiAuthenticationHandler.SchemeName)]
[Route("api/internal/profiles")]
public class InternalProfilesController : ControllerBase
{
    private readonly ProfileDbContext _context;

    public InternalProfilesController(ProfileDbContext context)
    {
        _context = context;
    }

    [HttpGet("users/{id:guid}")]
    public async Task<IActionResult> GetUser(Guid id)
    {
        var user = await _context.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);

        return user is null
            ? NotFound()
            : Ok(ToProfileUser(user));
    }

    [HttpGet("users/by-clerk/{clerkUserId}")]
    public async Task<IActionResult> GetUserByClerkId(
        string clerkUserId)
    {
        var user = await _context.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ClerkUserId == clerkUserId);

        return user is null
            ? NotFound()
            : Ok(ToProfileUser(user));
    }

    [HttpPost("users/batch")]
    public async Task<IActionResult> GetUsers(
        [FromBody] Guid[] ids)
    {
        var users = await _context.UserProfiles
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToListAsync();

        return Ok(users.Select(ToProfileUser).ToList());
    }

    [HttpPost("organizations/batch")]
    public async Task<IActionResult> GetOrganizations(
        [FromBody] Guid[] ids)
    {
        var organizations = await _context.Organizations
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.Name
            })
            .ToListAsync();

        return Ok(organizations);
    }

    [HttpGet("users/{userId:guid}/organizations/{organizationId:guid}/role")]
    public async Task<IActionResult> GetOrganizationRole(
        Guid userId,
        Guid organizationId)
    {
        var user = await _context.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == userId);

        if (user is null)
            return NotFound();

        if (user.Role == UserRole.SuperAdmin)
            return Ok(new { Role = UserRole.SuperAdmin.ToString() });

        var membership = await _context.OrganizationMemberships
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.UserId == userId &&
                x.OrganizationId == organizationId);

        if (membership is null)
            return NotFound();

        return Ok(new { Role = membership.Role.ToString() });
    }

    [HttpGet("users/{userId:guid}/operational-membership")]
    public async Task<IActionResult> HasOperationalMembership(
        Guid userId)
    {
        var exists = await _context.OrganizationMemberships
            .AnyAsync(x =>
                x.UserId == userId &&
                (x.Role == UserRole.Staff ||
                 x.Role == UserRole.OrganizationAdmin));

        return Ok(exists);
    }
    
    [HttpDelete("organizations/{organizationId:guid}")]
    public async Task<IActionResult> DeleteOrganization(Guid organizationId)
    {
        var deleted = await _context.Organizations
            .Where(x => x.Id == organizationId)
            .ExecuteDeleteAsync();

        return deleted == 0
            ? NotFound()
            : NoContent();
    }

    private static object ToProfileUser(UserProfile user)
    {
        return new
        {
            user.Id,
            user.FirstName,
            user.LastName,
            Role = user.Role.ToString()
        };
    }
}