using MediatR;
using Microsoft.AspNetCore.Mvc;
using Player.Application.Features.GameSessionUseCase.GetRunDepartures;

namespace Player.Presentation.Controllers;

/// <summary>Internal read for combat XP eligibility, including delayed results.</summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("internal/game-sessions/{sessionId:guid}/runs/{runId:guid}/departures")]
public sealed class RunDeparturesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyDictionary<Guid, DateTimeOffset>>> Read(
        Guid sessionId,
        Guid runId,
        CancellationToken cancellationToken
    )
    {
        var departures = await sender.Send(
            new GetRunDeparturesQuery(sessionId, runId),
            cancellationToken
        );
        return departures is null ? NotFound() : Ok(departures);
    }
}
