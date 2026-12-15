using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Player.Application.Messaging;
using Player.Domain.Entities;
using Player.Domain.Services;
using Player.Infrastructure.Persistence;

namespace Player.Infrastructure.Messaging;

public sealed class OutboxDispatcher(
    PlayerDbContext dbContext,
    IMessagePublisher publisher,
    IClock clock,
    ILogger<OutboxDispatcher> logger
)
{
    public async Task<bool> DispatchNextAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );

        // Multiple Player replicas can dispatch concurrently while each row is locked until confirm.
        OutboxMessage? message = await dbContext
            .OutboxMessages.FromSqlRaw(
                """
                SELECT * FROM outbox_message
                WHERE published_at IS NULL
                ORDER BY attempts, occurred_at, message_id
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (message is null)
        {
            return false;
        }

        message.Attempts++;
        try
        {
            await publisher.PublishAsync(message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogWarning(
                exception,
                "Will retry publication of {RoutingKey} with message {MessageId} and transaction {TransactionId}",
                message.RoutingKey,
                message.MessageId,
                message.TransactionId
            );
            return false;
        }

        message.PublishedAt = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
