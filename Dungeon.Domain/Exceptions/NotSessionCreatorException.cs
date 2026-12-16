namespace Dungeon.Domain.Exceptions;

/// <summary>Only the creator of a game session starts its run (ADR-GLOB-011).</summary>
public sealed class NotSessionCreatorException(Guid gameSessionId, Guid requestedByPlayerId)
    : DomainException(
        $"Player '{requestedByPlayerId}' is not the creator of game session '{gameSessionId}': only the creator starts the run."
    );
