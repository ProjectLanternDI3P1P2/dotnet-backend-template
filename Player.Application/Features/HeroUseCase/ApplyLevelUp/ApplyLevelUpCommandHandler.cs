using MediatR;
using Player.Domain.Entities;
using Player.Domain.Repositories;

namespace Player.Application.Features.HeroUseCase.ApplyLevelUp;

/// <summary>Replicates Progression's decision. Events may arrive concurrently or out of order.</summary>
public sealed class ApplyLevelUpCommandHandler(IHeroRepository repository)
    : IRequestHandler<ApplyLevelUpCommand>
{
    public async Task Handle(ApplyLevelUpCommand request, CancellationToken cancellationToken)
    {
        Hero? hero = await repository.GetByIdAndPlayerIdForUpdateAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        );
        if (hero is { IsDeleted: false } && request.NewLevel > hero.Level)
            hero.Level = request.NewLevel;
    }
}
