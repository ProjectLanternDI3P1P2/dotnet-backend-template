using Dungeon.Domain.Entities;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;

namespace Dungeon.Application.Features.DungeonRunUseCase.CreateDungeonRun;

internal static class DungeonRunStartedMessage
{
    private const string EventType = "dungeon.dungeon-run-started";

    public static OutboxMessage Create(DungeonRun run, IReadOnlyDictionary<Guid, Guid> owners)
    {
        Guid messageId = Guid.NewGuid();
        var envelope = new GameEventEnvelope
        {
            EnvelopeVersion = 1,
            MessageId = messageId.ToString("D"),
            // Dungeon persists the start as the run itself. Its ID is the initiating command ID.
            TransactionId = run.Id.ToString("D"),
            ProducerSquad = ProducerSquad.Dungeon,
            EventType = EventType,
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(run.StartedAt),
            CorrelationId = run.GameSessionId.ToString("D"),
            CausationId = run.Id.ToString("D"),
            DungeonRunStarted = new DungeonRunStarted
            {
                DungeonId = run.Id.ToString("D"),
                GameSessionId = run.GameSessionId.ToString("D"),
                InitialFloorNumber = (uint)(run.CurrentFloor + 1),
                Participants =
                {
                    run.Participants.Select(participant => new Actor
                    {
                        HeroId = participant.HeroId.ToString("D"),
                        PlayerId = owners[participant.HeroId].ToString("D"),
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
            OccurredAt = run.StartedAt,
            Body = envelope.ToByteArray(),
        };
    }
}
