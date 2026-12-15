using Leaderboard.Contracts.Collection.V1;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Player.Application.Features.HeroUseCase.ApplyLevelUp;

namespace Player.Infrastructure.Messaging;

/// <summary>Reads the durable queue provisioned by GitOps on progression.events.</summary>
public sealed class LevelUpConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<LevelUpConsumer> logger
)
    : GameEventConsumer(
        scopeFactory,
        options,
        logger,
        options.Value.LevelUpQueueName,
        RoutingKey,
        ToCommand
    )
{
    public const string RoutingKey = "progression.level-up.v1";

    public static ApplyLevelUpCommand? ToCommand(ReadOnlyMemory<byte> body)
    {
        LevelUp? levelUp = Parse(body, GameEventEnvelope.PayloadOneofCase.LevelUp)?.LevelUp;
        if (levelUp is null || levelUp.NewLevel > int.MaxValue)
            return null;

        return new ApplyLevelUpCommand(
            Guid.Parse(levelUp.Actor.PlayerId),
            Guid.Parse(levelUp.Actor.HeroId),
            (int)levelUp.NewLevel
        );
    }
}
