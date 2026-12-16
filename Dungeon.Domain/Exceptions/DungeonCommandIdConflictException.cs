namespace Dungeon.Domain.Exceptions;

public sealed class DungeonCommandIdConflictException(Guid commandId)
    : DomainException($"Command '{commandId}' was already used with a different request.");
