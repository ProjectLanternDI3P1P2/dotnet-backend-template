using Dungeon.Domain.Entities;
using Dungeon.Domain.Exceptions;
using Dungeon.Domain.Repositories;
using MediatR;

namespace Dungeon.Application.Features.DungeonRunUseCase.AuthorizeDungeonRunAccess;

public sealed class AuthorizeDungeonRunAccessQueryHandler(
    IDungeonRunRepository dungeonRunRepository
) : IRequestHandler<AuthorizeDungeonRunAccessQuery>
{
    public async Task Handle(
        AuthorizeDungeonRunAccessQuery request,
        CancellationToken cancellationToken
    )
    {
        DungeonRun run = await dungeonRunRepository.GetRequiredAsync(
            request.RunId,
            cancellationToken
        );

        bool allowed = run.HasRoster
            ? request.PlayerId is { } playerId && run.IsParticipant(playerId)
            : request.AllowRunsWithoutRoster;

        if (!allowed)
        {
            throw new NotRunParticipantException(run.Id);
        }
    }
}
