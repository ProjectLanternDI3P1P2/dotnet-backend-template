namespace Dungeon.Domain.Entities;

/// <summary>A command accepted for a run. The receipt is saved with the change to the run.</summary>
public sealed record DungeonCommandReceipt(Guid RunId, Guid CommandId, string Request);
