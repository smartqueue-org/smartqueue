using ProfileApi.Repositories.Interfaces;

namespace ProfileApi.Services;

public interface IQueueLookup
{
    Task<bool> HasQueuesAsync(Guid organizationId);

    Task<OrganizationDeletionResult> DeleteOrganizationAsync(
        Guid organizationId);

    Task ReleaseCounterAssignmentAsync(
        Guid organizationId,
        Guid userId);
}