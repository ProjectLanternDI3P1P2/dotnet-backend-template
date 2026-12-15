using Dungeon.Contracts.V1;
using Grpc.Core;
using Microsoft.Extensions.Options;
using Player.Application.Ports;
using Player.Infrastructure.Grpc.Configuration;

namespace Player.Infrastructure.Grpc.Clients;

/// <summary>gRPC implementation of the application port used to start Dungeon-owned runs.</summary>
public sealed class DungeonGrpcClient(
    DungeonRunService.DungeonRunServiceClient client,
    IOptions<DungeonGrpcClientOptions> options
) : IDungeonClient
{
    public async Task<DungeonRun> StartRunAsync(
        Guid commandId,
        Guid sessionId,
        IReadOnlyList<DungeonParticipant> participants,
        int dungeonLevel,
        string? seed,
        CancellationToken cancellationToken
    )
    {
        var request = new CreateDungeonRunRequest
        {
            CommandId = commandId.ToString(),
            GameSessionId = sessionId.ToString(),
            DungeonLevel = dungeonLevel,
            Seed = seed ?? string.Empty,
        };
        request.Participants.Add(
            participants.Select(participant => new DungeonRunParticipant
            {
                HeroId = participant.HeroId.ToString(),
                PlayerId = participant.PlayerId.ToString(),
            })
        );

        try
        {
            CreateDungeonRunResponse response = await client.CreateDungeonRunAsync(
                request,
                new CallOptions(
                    deadline: DateTime.UtcNow.AddSeconds(options.Value.TimeoutSeconds),
                    cancellationToken: cancellationToken
                )
            );

            // An older Dungeon always plays level one. For a retry, trust the
            // persisted run level returned by Dungeon, even if the request changed.
            return new DungeonRun(
                Guid.Parse(response.RunId),
                response.Seed,
                response.HasDungeonLevel ? response.DungeonLevel : 1
            );
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.DeadlineExceeded)
        {
            throw new TimeoutException(
                "Dungeon did not respond before the configured deadline.",
                exception
            );
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Unavailable)
        {
            throw new HttpRequestException("Dungeon is unavailable.", exception);
        }
    }
}
