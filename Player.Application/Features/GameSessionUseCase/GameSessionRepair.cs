using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>
/// The only way to bring a terminated session back to <see cref="GameSessionStatus.Active"/>.
/// A terminal session never reopens through a normal transition. The repair is explicit: it
/// takes a cause and an actor, it is recorded like any other transition and it refuses to
/// reopen a session whose heroes are gone or engaged elsewhere.
/// </summary>
public static class GameSessionRepair
{
    public static async Task ReopenAsync(
        IGameSessionRepository repository,
        GameSession session,
        string cause,
        string actor,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (!session.Status.IsTerminal())
            throw new InvalidSessionTransitionException(
                session.Id,
                session.Status,
                GameSessionStatus.Active
            );

        foreach (GameSessionMember member in session.Members)
        {
            if (member.Hero.IsDeleted)
                throw new ConflictException(
                    $"Session '{session.Id}' cannot be repaired: hero '{member.HeroId}' was deleted."
                );

            Guid? openSessionId = await repository.FindOpenSessionIdForHeroAsync(
                member.HeroId,
                cancellationToken
            );
            if (openSessionId is not null)
                throw new HeroAlreadyInSessionException(member.HeroId, openSessionId.Value);
        }

        foreach (GameSessionMember member in session.Members)
        {
            member.MemberStatus = GameSessionMemberStatus.Active;
            member.LeftAt = null;
        }

        session.TerminationReason = null;
        session.EndedAt = null;
        GameSessionTransitions.Record(
            repository,
            session,
            GameSessionStatus.Active,
            cause,
            actor,
            now
        );
    }
}
