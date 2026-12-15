using Dungeon.Domain.Entities;
using Dungeon.Domain.Exceptions;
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

    public async Task<bool> TryRegisterCommandAsync(
        DungeonCommandReceipt receipt,
        CancellationToken cancellationToken
    )
    {
        if (dbContext.Database.IsNpgsql())
        {
            // Held by the MediatR command transaction until both the receipt and the run
            // commit. A retry in another pod then sees the committed receipt.
            string key = $"dungeon-command:{receipt.RunId:D}:{receipt.CommandId:D}";
            await dbContext.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
                cancellationToken
            );
        }

        DungeonCommandReceipt? existing = await dbContext.DungeonCommandReceipts.FindAsync(
            [receipt.RunId, receipt.CommandId],
            cancellationToken
        );
        if (existing is null)
        {
            dbContext.DungeonCommandReceipts.Add(receipt);
            return true;
        }

        if (existing.Request != receipt.Request)
        {
            throw new DungeonCommandIdConflictException(receipt.CommandId);
        }

        return false;
    }

    public void AddOutboxMessage(OutboxMessage message) => dbContext.OutboxMessages.Add(message);

    public async Task AddAsync(DungeonRun dungeonRun, CancellationToken cancellationToken)
    {
        await dbContext.DungeonRuns.AddAsync(dungeonRun, cancellationToken);
    }
}
