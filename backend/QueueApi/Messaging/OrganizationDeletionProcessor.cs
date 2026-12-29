using Microsoft.EntityFrameworkCore;
using QueueApi.Data;
using QueueApi.Services;

namespace QueueApi.Messaging;

public sealed class OrganizationDeletionProcessor : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OrganizationDeletionProcessor> _logger;

    private static readonly TimeSpan PollInterval =
        TimeSpan.FromSeconds(10);

    public OrganizationDeletionProcessor(
        IServiceScopeFactory scopeFactory,
        ILogger<OrganizationDeletionProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Organization deletion recovery failed.");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task ProcessPendingAsync(
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<QueueDbContext>();

        var profiles = scope.ServiceProvider
            .GetRequiredService<IProfileLookup>();

        var pendingIds = await db.OrganizationDeletions
            .AsNoTracking()
            .Where(x => x.CompletedAt == null)
            .OrderBy(x => x.RequestedAt)
            .Take(20)
            .Select(x => x.OrganizationId)
            .ToListAsync(cancellationToken);

        foreach (var organizationId in pendingIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                // Both successful deletion and NotFound
                // confirm that the organization is absent.
                await profiles.DeleteOrganizationAsync(
                    organizationId);

                await db.OrganizationDeletions
                    .Where(x =>
                        x.OrganizationId == organizationId &&
                        x.CompletedAt == null)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(
                            x => x.CompletedAt,
                            DateTime.UtcNow),
                        cancellationToken);

                _logger.LogInformation(
                    "Organization deletion completed: {OrganizationId}",
                    organizationId);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Organization deletion remains pending: {OrganizationId}",
                    organizationId);
            }
        }
    }
}