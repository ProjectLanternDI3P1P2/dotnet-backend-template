using MediatR;

namespace Player.Application.Features.GameSessionUseCase.GetRunDepartures;

public sealed record GetRunDeparturesQuery(Guid SessionId, Guid RunId)
    : IRequest<IReadOnlyDictionary<Guid, DateTimeOffset>?>;
