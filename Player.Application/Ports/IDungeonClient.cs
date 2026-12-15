namespace Player.Application.Ports;

/// <summary>Creates the Dungeon-owned run associated with a Player game session.</summary>
public interface IDungeonClient
{
    Task<DungeonRun> StartRunAsync(
        Guid commandId,
        Guid sessionId,
        IReadOnlyList<DungeonParticipant> participants,
        int dungeonLevel,
        string? seed,
        CancellationToken cancellationToken
    );
}

public sealed record DungeonRun(Guid Id, string Seed, int DungeonLevel = 1);

public sealed record DungeonParticipant(Guid HeroId, Guid PlayerId);
