using Dungeon.Domain.Entities;
using Dungeon.Domain.Enums;
using Dungeon.Domain.ValueObjects;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;

namespace Dungeon.Application.Features.DungeonRunUseCase;

/// <summary>
/// <c>dungeon.dungeon-run-ended.v1</c>: Player closes the game session of the run, Leaderboard
/// collects the outcome (ADR-GLOB-011).
/// </summary>
internal static class DungeonRunEndedMessage
{
    private const string EventType = "dungeon.dungeon-run-ended";

    /// <summary>
    /// The message to store in the outbox when <paramref name="run"/> has just left
    /// <see cref="DungeonRunStatus.Active"/>; null when there is nothing to publish.
    /// </summary>
    public static OutboxMessage? WhenEnded(
        DungeonRunStatus statusBefore,
        DungeonRun run,
        DateTimeOffset endedAt,
        IReadOnlyList<HeroFinalState> combatants
    )
    {
        if (statusBefore != DungeonRunStatus.Active || run.Status == DungeonRunStatus.Active)
            return null;

        // Sandbox runs and runs started by older Player clients cannot name their players.
        if (
            run.Participants.Count == 0
            || run.Participants.Any(participant => participant.PlayerId is null)
        )
            return null;

        // The winners are the survivors of the last boss fight. Player also checks
        // membership at endedAt and retains the complete history of the starting party.
        IEnumerable<RunParticipant> participants = run.Participants;
        if (run.Status == DungeonRunStatus.Won)
        {
            HashSet<Guid> survivors =
            [
                .. combatants.Where(hero => hero.IsStanding).Select(hero => hero.HeroId),
            ];
            participants = participants.Where(member => survivors.Contains(member.HeroId));
        }

        Guid messageId = Guid.NewGuid();
        var envelope = new GameEventEnvelope
        {
            EnvelopeVersion = 1,
            MessageId = messageId.ToString("D"),
            TransactionId = run.Id.ToString("D"),
            ProducerSquad = ProducerSquad.Dungeon,
            EventType = EventType,
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(endedAt),
            CorrelationId = run.GameSessionId.ToString("D"),
            CausationId = run.Id.ToString("D"),
            DungeonRunEnded = new DungeonRunEnded
            {
                DungeonId = run.Id.ToString("D"),
                GameSessionId = run.GameSessionId.ToString("D"),
                Outcome = run.Status switch
                {
                    DungeonRunStatus.Won => RunOutcome.Won,
                    DungeonRunStatus.Lost => RunOutcome.Lost,
                    DungeonRunStatus.Abandoned => RunOutcome.Abandoned,
                    _ => throw new InvalidOperationException(
                        $"Run status '{run.Status}' is not an end."
                    ),
                },
                FinalFloorNumber = (uint)(run.CurrentFloor + 1),
                Participants =
                {
                    participants.Select(participant => new Actor
                    {
                        HeroId = participant.HeroId.ToString("D"),
                        PlayerId = participant.PlayerId!.Value.ToString("D"),
                    }),
                },
            },
        };

        IReadOnlyList<string> errors = GameEventContract.Validate(envelope);
        if (errors.Count != 0)
            throw new InvalidOperationException(string.Join(" ", errors));

        return new OutboxMessage
        {
            MessageId = messageId,
            RoutingKey = $"{envelope.EventType}.v{envelope.EventVersion}",
            OccurredAt = endedAt,
            Body = envelope.ToByteArray(),
        };
    }
}
