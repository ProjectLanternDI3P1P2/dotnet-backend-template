using Dungeon.Domain.Entities;
using Dungeon.Domain.Repositories;
using Dungeon.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Dungeon.Infrastructure.Persistence.Repositories;

public sealed class DungeonRunRepository(DungeonDbContext dbContext) : IDungeonRunRepository
{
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

    public async Task LockGameSessionAsync(Guid gameSessionId, CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsNpgsql())
        {
            // A session can be started under different command IDs. Serialize the lookup and
            // insert without changing the existing data, which may contain older duplicate runs.
            await dbContext.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({gameSessionId.ToString("D")}, 0))",
                cancellationToken
            );
        }
    }

    public void AddOutboxMessage(OutboxMessage message) => dbContext.OutboxMessages.Add(message);

    public async Task AddAsync(DungeonRun dungeonRun, CancellationToken cancellationToken)
    {
        await dbContext.DungeonRuns.AddAsync(dungeonRun, cancellationToken);
    }
}
