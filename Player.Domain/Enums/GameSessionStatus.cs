namespace Player.Domain.Enums;

/// <summary>
/// Lifecycle state of a game session, persisted by name in the database. The allowed moves
/// between states are defined by <see cref="GameSessionStatusExtensions.CanTransitionTo"/>.
/// </summary>
public enum GameSessionStatus
{
    /// <summary>Source of the creation transition only: a session never stays in this state.</summary>
    None,

    /// <summary>The roster is being prepared. The heroes can still be changed.</summary>
    Lobby,

    /// <summary>The start was requested and the dungeon run is not confirmed yet.</summary>
    Pending,

    /// <summary>The dungeon run exists and the game is ongoing.</summary>
    Active,

    /// <summary>The game is ongoing but suspended. The heroes stay engaged.</summary>
    Paused,

    /// <summary>Terminal: the dungeon was won.</summary>
    Completed,

    /// <summary>Terminal: the heroes were defeated.</summary>
    Defeated,

    /// <summary>Terminal: the game was given up before its end.</summary>
    Abandoned,

    /// <summary>Terminal: the game ended abnormally, for example after a technical error.</summary>
    Failed,
}
