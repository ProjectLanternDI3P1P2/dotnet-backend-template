using MediatR;
using Microsoft.AspNetCore.Mvc;
using Player.Application.Features.HeroUseCase.ListRankingProfiles;
using Player.Domain.Entities;

namespace Player.Presentation.Controllers;

/// <summary>Internal read endpoint for the Leaderboard warehouse. The gateway does not route it.</summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("internal/hero-ranking-profiles")]
public sealed class HeroRankingProfilesController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<IReadOnlyList<HeroRankingProfile>>> Read(
        Guid[] heroIds,
        CancellationToken cancellationToken
    )
    {
        if (heroIds.Length is < 1 or > 100 || heroIds.Contains(Guid.Empty))
            return BadRequest("Provide between 1 and 100 non-empty hero IDs.");

        return Ok(await sender.Send(new ListRankingProfilesQuery(heroIds), cancellationToken));
    }
}
