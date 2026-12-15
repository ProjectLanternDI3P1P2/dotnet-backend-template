using Leaderboard.Contracts.Collection.V1;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Player.Application.Features.GameSessionUseCase.CloseEndedRun;
using Player.Application.Ports;
using RabbitMQ.Client;

namespace Player.Infrastructure.Messaging;

/// <summary>
/// Reads <c>dungeon.dungeon-run-ended.v1</c> and closes the game session of the run
/// (ADR-GLOB-011). Every replica consumes the same queue; closing twice changes nothing.
/// </summary>
public sealed class DungeonRunEndedConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<DungeonRunEndedConsumer> logger
)
    : GameEventConsumer(
        scopeFactory,
        options,
        logger,
        options.Value.DungeonRunEndedQueueName,
        RoutingKey,
        ToCommand
    )
{
    public const string RoutingKey = "dungeon.dungeon-run-ended.v1";

    public static CloseEndedRunCommand? ToCommand(ReadOnlyMemory<byte> body)
    {
        GameEventEnvelope? envelope = Parse(
            body,
            GameEventEnvelope.PayloadOneofCase.DungeonRunEnded
        );
        if (envelope is null)
            return null;

        DungeonRunEnded ended = envelope.DungeonRunEnded;
        return new CloseEndedRunCommand(
            Guid.Parse(ended.GameSessionId),
            Guid.Parse(ended.DungeonId),
            ended.Outcome,
            ended.FinalFloorNumber,
            envelope.OccurredAt.ToDateTimeOffset(),
            ended
                .Participants.Select(actor => new DungeonParticipant(
                    Guid.Parse(actor.HeroId),
                    Guid.Parse(actor.PlayerId)
                ))
                .ToHashSet()
        );
    }

    protected override async Task PrepareQueueAsync(
        IChannel channel,
        RabbitMqOptions settings,
        CancellationToken stoppingToken
    )
    {
        await channel.QueueDeclareAsync(
            settings.DungeonRunEndedQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
            cancellationToken: stoppingToken
        );
        await channel.QueueBindAsync(
            settings.DungeonRunEndedQueueName,
            settings.DungeonExchangeName,
            RoutingKey,
            cancellationToken: stoppingToken
        );
    }
}
