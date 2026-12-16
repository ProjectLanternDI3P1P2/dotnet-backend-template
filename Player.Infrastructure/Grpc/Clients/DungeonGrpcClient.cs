using Dungeon.Contracts.V1;
using Google.Protobuf;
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
        DungeonRunStart start,
        CancellationToken cancellationToken
    )
    {
        var request = new CreateDungeonRunRequest
        {
            CommandId = start.CommandId.ToString(),
            GameSessionId = start.SessionId.ToString(),
            DungeonLevel = start.DungeonLevel,
            Seed = start.Seed ?? string.Empty,
        };
        request.Participants.Add(
            start.Participants.Select(participant => new DungeonRunParticipant
            {
                HeroId = participant.HeroId.ToString(),
                PlayerId = participant.PlayerId.ToString(),
            })
        );

        AddStartIdentities(request, start);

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

    // Dungeon.Contracts 9.0.0 predates these fields from dungeon_run_v1.proto.
    // Protobuf preserves unknown fields on the wire. Replace this bridge with
    // generated properties when the next Dungeon contract is published.
    private static void AddStartIdentities(CreateDungeonRunRequest request, DungeonRunStart start)
    {
        const int requestedByPlayerIdFieldNumber = 6;
        const int creatorPlayerIdFieldNumber = 7;

        using var buffer = new MemoryStream();
        using (var output = new CodedOutputStream(buffer, leaveOpen: true))
        {
            output.WriteTag(requestedByPlayerIdFieldNumber, WireFormat.WireType.LengthDelimited);
            output.WriteString(start.RequestedByPlayerId.ToString());
            output.WriteTag(creatorPlayerIdFieldNumber, WireFormat.WireType.LengthDelimited);
            output.WriteString(start.CreatorPlayerId.ToString());
        }
        buffer.Position = 0;
        request.MergeFrom(buffer);
    }
}
