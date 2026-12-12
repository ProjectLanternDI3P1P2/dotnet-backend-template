using Player.Domain.Entities;

namespace Player.Application.Messaging;

/// <summary>Publishes the stored integration message without changing its body.</summary>
public interface IMessagePublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken);
}
