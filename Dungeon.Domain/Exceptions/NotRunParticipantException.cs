namespace Dungeon.Domain.Exceptions;

/// <summary>
/// Only the locked party of a run joins it or sends it commands. The message names the run
/// only: it tells nothing about the party or the state of the run.
/// </summary>
public sealed class NotRunParticipantException(Guid dungeonId)
    : DomainException(
        $"Only the party of dungeon run '{dungeonId}' may join it or send it commands."
    );
