using MediatR;
using Player.Domain.Entities;

namespace Player.Application.Features.HeroUseCase.ListRankingProfiles;

public sealed record ListRankingProfilesQuery(IReadOnlyCollection<Guid> HeroIds)
    : IRequest<IReadOnlyList<HeroRankingProfile>>;
