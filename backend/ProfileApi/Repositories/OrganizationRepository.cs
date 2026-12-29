using Microsoft.EntityFrameworkCore;
using ProfileApi.Data;
using ProfileApi.Models;
using ProfileApi.Repositories.Interfaces;
using ProfileApi.Services;

namespace ProfileApi.Repositories;

public class OrganizationRepository : IOrganizationRepository
{
    private readonly ProfileDbContext _context;
    private readonly IQueueLookup _queues;

    public OrganizationRepository(
        ProfileDbContext context,
        IQueueLookup queues)
    {
        _context = context;
        _queues = queues;
    }

    public async Task<List<Organization>> GetAllAsync()
    {
        return await _context.Organizations
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ToListAsync();
    }

    public async Task<Organization?> GetByIdAsync(Guid id)
    {
        return await _context.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<Organization> CreateAsync(
        Organization organization)
    {
        _context.Organizations.Add(organization);

        await _context.SaveChangesAsync();

        return organization;
    }

    public async Task<bool> UpdateAsync(
        Organization organization)
    {
        var existing = await _context.Organizations
            .FirstOrDefaultAsync(x => x.Id == organization.Id);

        if (existing is null)
            return false;

        existing.Name = organization.Name;

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<OrganizationDeletionResult> DeleteAsync(Guid id)
    {
        return await _queues.DeleteOrganizationAsync(id);
    }
}