using MediatR;
using Player.Domain.Entities;
using Player.Domain.Repositories;

namespace Player.Application.Features.HeroUseCase.ListRankingProfiles;

public sealed class ListRankingProfilesQueryHandler(IHeroRepository repository)
    : IRequestHandler<ListRankingProfilesQuery, IReadOnlyList<HeroRankingProfile>>
{
    public Task<IReadOnlyList<HeroRankingProfile>> Handle(
        ListRankingProfilesQuery request,
        CancellationToken cancellationToken
    ) => repository.ListRankingProfilesAsync(request.HeroIds, cancellationToken);
}
