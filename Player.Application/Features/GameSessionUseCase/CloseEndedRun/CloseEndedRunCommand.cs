using Leaderboard.Contracts.Collection.V1;
using Player.Application.Abstractions;
using Player.Application.Ports;

namespace Player.Application.Features.GameSessionUseCase.CloseEndedRun;

/// <summary>Dungeon reported the end of the run of a game session (ADR-GLOB-011).</summary>
public sealed record CloseEndedRunCommand(
    Guid GameSessionId,
    Guid DungeonRunId,
    RunOutcome Outcome,
    uint FinalFloorNumber,
    DateTimeOffset OccurredAt,
    IReadOnlySet<DungeonParticipant> Participants
) : ICommand;
