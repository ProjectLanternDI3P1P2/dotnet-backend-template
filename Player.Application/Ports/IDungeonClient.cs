namespace Player.Application.Ports;

/// <summary>Creates the Dungeon-owned run associated with a Player game session.</summary>
public interface IDungeonClient
{
    Task<DungeonRun> StartRunAsync(DungeonRunStart start, CancellationToken cancellationToken);
}

public sealed record DungeonRunStart(
    Guid CommandId,
    Guid SessionId,
    Guid RequestedByPlayerId,
    Guid CreatorPlayerId,
    IReadOnlyList<DungeonParticipant> Participants,
    int DungeonLevel,
    string? Seed
);

public sealed record DungeonRun(Guid Id, string Seed, int DungeonLevel = 1);

public sealed record DungeonParticipant(Guid HeroId, Guid PlayerId);
