using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QueueApi.Data;
using QueueApi.Infrastructure;
using QueueApi.Models;
using QueueApi.Services;

namespace QueueApi.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes =
    InternalApiAuthenticationHandler.SchemeName)]
[Route("api/internal/queues")]
public class InternalQueuesController : ControllerBase
{
    private readonly QueueDbContext _context;
    private readonly IProfileLookup _profiles;

    public InternalQueuesController(
        QueueDbContext context,
        IProfileLookup profiles)
    {
        _context = context;
        _profiles = profiles;
    }

    [HttpGet("organizations/{organizationId:guid}/exists")]
    public async Task<IActionResult> HasQueues(Guid organizationId)
    {
        var exists = await _context.Queues
            .AnyAsync(x => x.OrganizationId == organizationId);

        return Ok(exists);
    }
    
    
    [HttpPost("organizations/{organizationId:guid}/staff/{userId:guid}/release")]
    public async Task<IActionResult> ReleaseCounterAssignment(
        Guid organizationId,
        Guid userId)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        await _context.Database.ExecuteSqlInterpolatedAsync($"""
                                                             SELECT pg_advisory_xact_lock(
                                                                 hashtextextended(
                                                                     'smartqueue.counter-assignment:' ||
                                                                     CAST({userId} AS text), 0
                                                                 )
                                                             )
                                                             """);

        // Revalidate current authorization while holding the staff lock.
        var role = await _profiles.GetOrganizationRoleAsync(
            userId,
            organizationId);

        if (OrganizationRoles.CanStaffQueue(role))
        {
            await transaction.CommitAsync();

            return NoContent();
        }

        await _context.Database.ExecuteSqlInterpolatedAsync($"""
                                                             UPDATE queue.counter_assignments AS assignment
                                                             SET "EndedAt" = statement_timestamp()
                                                             FROM queue.counters AS counter
                                                             JOIN queue.queues AS queue
                                                                 ON queue."Id" = counter."QueueId"
                                                             WHERE assignment."CounterId" = counter."Id"
                                                                 AND assignment."StaffUserId" = {userId}
                                                                 AND assignment."EndedAt" IS NULL
                                                                 AND queue."OrganizationId" = {organizationId}
                                                             """);

        await transaction.CommitAsync();

        return NoContent();
    }
    
    [HttpDelete("organizations/{organizationId:guid}")]
    public async Task<IActionResult> DeleteOrganization(Guid organizationId)
    {
        await using (var transaction =
                     await _context.Database.BeginTransactionAsync())
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                                                                 SELECT pg_advisory_xact_lock(
                                                                     hashtextextended(
                                                                         'smartqueue.organization:' ||
                                                                         CAST({organizationId} AS text), 0
                                                                     )
                                                                 )
                                                                 """);

            var deletion = await _context.OrganizationDeletions
                .FirstOrDefaultAsync(x =>
                    x.OrganizationId == organizationId);

            if (deletion?.CompletedAt is not null)
                return NoContent();

            var hasQueues = await _context.Queues
                .AnyAsync(x => x.OrganizationId == organizationId);

            if (hasQueues)
                return Conflict("The organization still has queues.");

            if (deletion is null)
            {
                _context.OrganizationDeletions.Add(
                    new OrganizationDeletion
                    {
                        OrganizationId = organizationId,
                        RequestedAt = DateTime.UtcNow
                    });

                await _context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
        }

        // The deletion guard is now permanently stored.
        // No database transaction is held during the HTTP request.

        await _profiles.DeleteOrganizationAsync(organizationId);

        // Both successful deletion and NotFound mean that
        // the organization no longer exists in ProfileApi.

        await _context.OrganizationDeletions
            .Where(x =>
                x.OrganizationId == organizationId &&
                x.CompletedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.CompletedAt, DateTime.UtcNow));

        return NoContent();
    }
}