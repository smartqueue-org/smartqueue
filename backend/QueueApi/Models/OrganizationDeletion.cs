namespace QueueApi.Models;

public class OrganizationDeletion
{
    public Guid OrganizationId { get; set; }

    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAt { get; set; }
}