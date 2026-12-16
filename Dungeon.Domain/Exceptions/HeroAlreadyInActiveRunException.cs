namespace Dungeon.Domain.Exceptions;

/// <summary>A hero takes part in one active run at a time.</summary>
public sealed class HeroAlreadyInActiveRunException(IEnumerable<Guid> heroIds)
    : DomainException(
        $"Heroes already in an active dungeon run: {string.Join(", ", heroIds)}. A hero takes part in one active run at a time."
    );
