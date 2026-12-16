namespace Dungeon.Domain.ValueObjects;

/// <summary>
/// A member of a run's party: the player, as the Gateway identifies them (<c>X-User-Id</c>),
/// and the hero they play. Both are owned by Player; Dungeon keeps the copy locked at start.
/// </summary>
public readonly record struct PartyMember(Guid PlayerId, Guid HeroId);
