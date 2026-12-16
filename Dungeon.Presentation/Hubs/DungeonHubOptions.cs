namespace Dungeon.Presentation.Hubs;

/// <summary>Settings of the Dungeon hub, section <c>DungeonHub</c>.</summary>
public sealed class DungeonHubOptions
{
    public const string SectionName = "DungeonHub";

    /// <summary>
    /// Whether a run started without a party, by the REST sandbox, may be joined by anyone.
    /// True in Development and in tests only: everywhere else, only the party joins a run.
    /// </summary>
    public bool AllowRunsWithoutRoster { get; init; }
}
