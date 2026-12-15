namespace Dungeon.Domain.Entities;

public sealed class OutboxMessage
{
    public Guid MessageId { get; init; }
    public required string RoutingKey { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public required byte[] Body { get; init; }
    public int Attempts { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
