namespace Player.Domain.Entities;

public sealed class OutboxMessage
{
    public required Guid MessageId { get; init; }
    public required Guid TransactionId { get; init; }
    public required string RoutingKey { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required byte[] Body { get; init; }
    public DateTimeOffset? PublishedAt { get; set; }
    public int Attempts { get; set; }
}
