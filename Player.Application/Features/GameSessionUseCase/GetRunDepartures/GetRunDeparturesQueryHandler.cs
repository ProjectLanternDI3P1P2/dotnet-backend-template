using MediatR;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase.GetRunDepartures;

public sealed class GetRunDeparturesQueryHandler(IGameSessionRepository repository)
    : IRequestHandler<GetRunDeparturesQuery, IReadOnlyDictionary<Guid, DateTimeOffset>?>
{
    public Task<IReadOnlyDictionary<Guid, DateTimeOffset>?> Handle(
        GetRunDeparturesQuery request,
        CancellationToken cancellationToken
    ) => repository.GetRunDeparturesAsync(request.SessionId, request.RunId, cancellationToken);
}
