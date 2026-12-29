namespace ProfileApi.Models;

public class MembershipOutboxEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public Guid OrganizationId { get; set; }

    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

    public DateTime? ProcessedAt { get; set; }

    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;

    public int Attempts { get; set; }

    public string? LastError { get; set; }
}