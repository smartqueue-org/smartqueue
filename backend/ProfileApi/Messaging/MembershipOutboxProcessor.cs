using Microsoft.EntityFrameworkCore;
using ProfileApi.Data;
using ProfileApi.Services;

namespace ProfileApi.Messaging;

public class MembershipOutboxProcessor : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MembershipOutboxProcessor> _logger;

    private static readonly TimeSpan PollInterval =
        TimeSpan.FromSeconds(1);

    private static readonly TimeSpan FailureBackoff =
        TimeSpan.FromSeconds(5);

    public MembershipOutboxProcessor(
        IServiceScopeFactory scopeFactory,
        ILogger<MembershipOutboxProcessor> logger)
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
                var processed =
                    await ProcessNextAsync(stoppingToken);

                if (!processed)
                {
                    await Task.Delay(
                        PollInterval,
                        stoppingToken);
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Membership outbox processing failed.");

                await Task.Delay(
                    FailureBackoff,
                    stoppingToken);
            }
        }
    }

    private async Task<bool> ProcessNextAsync(
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ProfileDbContext>();

        var queues = scope.ServiceProvider
            .GetRequiredService<IQueueLookup>();

        await using var transaction =
            await context.Database.BeginTransactionAsync(
                cancellationToken);

        var pending = await context.MembershipOutboxEvents
            .FromSqlRaw("""
                SELECT *
                FROM profile.membership_outbox_events
                WHERE "ProcessedAt" IS NULL
                  AND "NextAttemptAt" <= statement_timestamp()
                ORDER BY "NextAttemptAt", "OccurredAt"
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        var item = pending.SingleOrDefault();

        if (item is null)
        {
            await transaction.CommitAsync(cancellationToken);

            return false;
        }

        try
        {
            await queues.ReleaseCounterAssignmentAsync(
                item.OrganizationId,
                item.UserId);

            item.ProcessedAt = DateTime.UtcNow;
            item.LastError = null;
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested)
        {
            item.Attempts++;

            var delaySeconds = Math.Min(
                300,
                Math.Pow(2, Math.Min(item.Attempts, 9)));

            item.NextAttemptAt =
                DateTime.UtcNow.AddSeconds(delaySeconds);

            var message = exception.Message;

            item.LastError = message.Length <= 2000
                ? message
                : message[..2000];

            _logger.LogWarning(
                exception,
                "Membership cleanup {EventId} failed. Attempt {Attempt}.",
                item.Id,
                item.Attempts);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return true;
    }
}