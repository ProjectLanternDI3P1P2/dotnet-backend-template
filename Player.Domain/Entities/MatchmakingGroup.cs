using Player.Domain.Exceptions;

namespace Player.Domain.Entities;

public sealed class MatchmakingGroup
{
    public Guid Id { get; set; }
    public string Status { get; set; } = string.Empty;
    public int MinNewGamePlusLevel { get; set; }
    public int MaxNewGamePlusLevel { get; set; }
    public DateTimeOffset FormedAt { get; set; }
    public ICollection<MatchmakingQueueEntry> QueueEntries { get; set; } =
        new List<MatchmakingQueueEntry>();
    public GameSession? GameSession { get; set; }

    // The final roster is authoritative, regardless of how the lobby was formed.
    public static int GetDungeonLevel(IReadOnlyCollection<GameSessionMember> roster)
    {
        if (roster.Count == 0)
            throw new ConflictException("A session requires at least one active hero.");

        int highest = roster.Max(member => member.Hero.DungeonLevel);
        int lowest = roster.Min(member => member.Hero.DungeonLevel);
        if (highest - lowest > 2)
            throw new ConflictException("Heroes' dungeon levels must be within two levels.");

        return highest;
    }
}
