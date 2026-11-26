using Dungeon.Domain.Entities;
using Dungeon.Domain.Enums;
using Dungeon.Domain.Repositories;
using Dungeon.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Dungeon.Infrastructure.Persistence.Repositories;

public sealed class DungeonRunRepository(DungeonDbContext dbContext) : IDungeonRunRepository
{
    private const string HeroIdsField = "_heroIds";

    public async Task<DungeonRun?> GetByIdAsync(Guid runId, CancellationToken cancellationToken)
    {
        return await dbContext
            .DungeonRuns.Include(run => run.OpenedChests)
            .SingleOrDefaultAsync(run => run.Id == runId, cancellationToken);
    }

    public async Task<DungeonRun?> FindLatestBySeedAsync(
        Seed seed,
        CancellationToken cancellationToken
    )
    {
        return await dbContext
            .DungeonRuns.AsNoTracking()
            .Where(run => run.Seed == seed)
            .OrderByDescending(run => run.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<DungeonRun?> FindByGameSessionIdAsync(
        Guid gameSessionId,
        CancellationToken cancellationToken
    )
    {
        return await dbContext
            .DungeonRuns.Include(run => run.OpenedChests)
            .AsNoTracking()
            .Where(run => run.GameSessionId == gameSessionId)
            .OrderByDescending(run => run.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> FindHeroesInActiveRunAsync(
        IReadOnlyCollection<Guid> heroIds,
        CancellationToken cancellationToken
    )
    {
        if (heroIds.Count == 0)
        {
            return [];
        }

        Guid[] wanted = [.. heroIds];
        List<List<Guid>> parties = await dbContext
            .DungeonRuns.AsNoTracking()
            .Where(run =>
                run.Status == DungeonRunStatus.Active
                && EF.Property<List<Guid>>(run, HeroIdsField).Any(heroId => wanted.Contains(heroId))
            )
            .Select(run => EF.Property<List<Guid>>(run, HeroIdsField))
            .ToListAsync(cancellationToken);

        return [.. parties.SelectMany(party => party).Intersect(wanted)];
    }

    public async Task AddAsync(DungeonRun dungeonRun, CancellationToken cancellationToken)
    {
        await dbContext.DungeonRuns.AddAsync(dungeonRun, cancellationToken);
    }
}
