using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>
/// Single place that changes the status of a session. Every change is checked against the
/// allowed transitions and recorded as a <see cref="GameSessionTransition"/>, so that the
/// history of a session can always be traced.
/// </summary>
public static class GameSessionTransitions
{
    /// <exception cref="InvalidSessionTransitionException">The current status does not allow it.</exception>
    public static void Apply(
        IGameSessionRepository repository,
        GameSession session,
        GameSessionStatus target,
        string cause,
        string actor,
        DateTimeOffset now
    )
    {
        if (!session.Status.CanTransitionTo(target))
            throw new InvalidSessionTransitionException(session.Id, session.Status, target);

        Record(repository, session, target, cause, actor, now);
    }

    /// <summary>Changes the status and records the fact without checking the allowed transitions.</summary>
    internal static void Record(
        IGameSessionRepository repository,
        GameSession session,
        GameSessionStatus target,
        string cause,
        string actor,
        DateTimeOffset now
    )
    {
        repository.AddTransition(
            new GameSessionTransition
            {
                Id = Guid.NewGuid(),
                SessionId = session.Id,
                SourceStatus = session.Status,
                TargetStatus = target,
                Cause = cause,
                Actor = actor,
                OccurredAt = now,
            }
        );
        session.Status = target;
        session.LastActiveAt = now;
    }
}
