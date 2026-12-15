using FluentAssertions;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using Player.Application.Features.GameSessionUseCase.CloseEndedRun;
using Player.Infrastructure.Messaging;

namespace Player.Test.Infrastructure.Messaging;

public sealed class DungeonRunEndedConsumerTests
{
    private static readonly Guid SessionId = Guid.NewGuid();
    private static readonly Guid RunId = Guid.NewGuid();

    [Fact]
    public void ToCommand_RunEndedFromDungeon_ReadsTheSessionTheRunAndTheOutcome()
    {
        CloseEndedRunCommand? command = DungeonRunEndedConsumer.ToCommand(Envelope().ToByteArray());

        command.Should().Be(new CloseEndedRunCommand(SessionId, RunId, RunOutcome.Lost));
    }

    [Fact]
    public void ToCommand_NotProtobuf_IsDropped() =>
        DungeonRunEndedConsumer.ToCommand(new byte[] { 0xFF, 0xFF, 0xFF }).Should().BeNull();

    [Fact]
    public void ToCommand_InvalidRunEnd_IsDropped()
    {
        GameEventEnvelope envelope = Envelope();
        envelope.DungeonRunEnded.Participants.Clear();

        DungeonRunEndedConsumer.ToCommand(envelope.ToByteArray()).Should().BeNull();
    }

    private static GameEventEnvelope Envelope() =>
        new()
        {
            EnvelopeVersion = 1,
            MessageId = Guid.NewGuid().ToString("D"),
            TransactionId = RunId.ToString("D"),
            ProducerSquad = ProducerSquad.Dungeon,
            EventType = "dungeon.dungeon-run-ended",
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(DateTimeOffset.UnixEpoch),
            DungeonRunEnded = new DungeonRunEnded
            {
                DungeonId = RunId.ToString("D"),
                GameSessionId = SessionId.ToString("D"),
                Outcome = RunOutcome.Lost,
                FinalFloorNumber = 1,
                Participants =
                {
                    new Actor
                    {
                        HeroId = Guid.NewGuid().ToString("D"),
                        PlayerId = Guid.NewGuid().ToString("D"),
                    },
                },
            },
        };
}
