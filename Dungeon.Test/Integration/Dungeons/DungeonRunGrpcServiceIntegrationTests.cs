using System.Net;
using System.Net.Http.Json;
using Dungeon.Application.Features.DungeonRunUseCase.GetDungeonRunById;
using Dungeon.Contracts.V1;
using FluentAssertions;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.TestHost;

namespace Dungeon.Test.Integration.Dungeons;

/// <summary>Player starts the run of a game session through the internal gRPC contract.</summary>
public sealed class DungeonRunGrpcServiceIntegrationTests : IAsyncLifetime
{
    private TestDatabase? database;
    private DungeonWebApplicationFactory? factory;
    private GrpcChannel? channel;
    private DungeonRunService.DungeonRunServiceClient? client;

    public async ValueTask InitializeAsync()
    {
        database = await TestDatabase.CreateAsync($"dungeon_test_run_grpc_{Guid.NewGuid():N}");
        factory = new DungeonWebApplicationFactory(database.ConnectionString);
        TestServer server = factory.Server;
        channel = GrpcChannel.ForAddress(
            "http://localhost",
            new GrpcChannelOptions { HttpHandler = server.CreateHandler() }
        );
        client = new DungeonRunService.DungeonRunServiceClient(channel);
    }

    [Fact]
    public async Task CreateDungeonRun_NewSession_StartsARunReadableThroughRest()
    {
        // Arrange
        CreateDungeonRunRequest request = Request(Guid.NewGuid(), Guid.NewGuid());

        // Act
        CreateDungeonRunResponse response = await Client.CreateDungeonRunAsync(
            request,
            cancellationToken: TestContext.Current.CancellationToken
        );
        HttpResponseMessage rest = await factory!
            .CreateClient()
            .GetAsync(
                $"/api/v1/dungeon-runs/{response.RunId}",
                TestContext.Current.CancellationToken
            );
        var run = await rest.Content.ReadFromJsonAsync<GetDungeonRunByIdResult>(
            TestContext.Current.CancellationToken
        );

        // Assert
        response.RunId.Should().Be(request.CommandId);
        response.Seed.Should().HaveLength(13);
        rest.StatusCode.Should().Be(HttpStatusCode.OK);
        run!.GameSessionId.Should().Be(Guid.Parse(request.GameSessionId));
        run.Seed.Should().Be(response.Seed);
        run.Status.Should().Be("active");
    }

    [Fact]
    public async Task CreateDungeonRun_SessionStartedAgainUnderAnotherCommand_ReturnsItsFirstRun()
    {
        // Arrange
        Guid sessionId = Guid.NewGuid();
        CreateDungeonRunResponse first = await Client.CreateDungeonRunAsync(
            Request(Guid.NewGuid(), sessionId),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Act
        CreateDungeonRunResponse retried = await Client.CreateDungeonRunAsync(
            Request(Guid.NewGuid(), sessionId),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        retried.RunId.Should().Be(first.RunId);
        retried.Seed.Should().Be(first.Seed);
    }

    [Fact]
    public async Task CreateDungeonRun_CommandReusedForAnotherSession_IsAlreadyExists()
    {
        // Arrange
        Guid commandId = Guid.NewGuid();
        await Client.CreateDungeonRunAsync(
            Request(commandId, Guid.NewGuid()),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Act
        Func<Task> act = async () =>
            await Client.CreateDungeonRunAsync(
                Request(commandId, Guid.NewGuid()),
                cancellationToken: TestContext.Current.CancellationToken
            );

        // Assert
        (await act.Should().ThrowAsync<RpcException>())
            .Which.StatusCode.Should()
            .Be(StatusCode.AlreadyExists);
    }

    [Fact]
    public async Task CreateDungeonRun_InvalidSeed_IsAnInvalidArgument()
    {
        // Arrange
        CreateDungeonRunRequest request = Request(Guid.NewGuid(), Guid.NewGuid());
        request.Seed = "not a seed";

        // Act
        Func<Task> act = async () =>
            await Client.CreateDungeonRunAsync(
                request,
                cancellationToken: TestContext.Current.CancellationToken
            );

        // Assert
        (await act.Should().ThrowAsync<RpcException>())
            .Which.StatusCode.Should()
            .Be(StatusCode.InvalidArgument);
    }

    private DungeonRunService.DungeonRunServiceClient Client =>
        client ?? throw new InvalidOperationException("Fixture not initialized.");

    [Fact]
    public async Task CreateDungeonRun_MultiplayerParty_StoresTheRosterAndReturnsTheSnapshot()
    {
        // Arrange (AC-1.1)
        Guid[] party = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        CreateDungeonRunRequest request = Request(Guid.NewGuid(), Guid.NewGuid(), party);

        // Act
        CreateDungeonRunResponse response = await Client.CreateDungeonRunAsync(
            request,
            cancellationToken: TestContext.Current.CancellationToken
        );
        var run = await factory!
            .CreateClient()
            .GetFromJsonAsync<GetDungeonRunByIdResult>(
                $"/api/v1/dungeon-runs/{response.RunId}",
                TestContext.Current.CancellationToken
            );

        // Assert
        response.Snapshot.RunId.Should().Be(response.RunId);
        response.Snapshot.GameSessionId.Should().Be(request.GameSessionId);
        response.Snapshot.Status.Should().Be("active");
        response.Snapshot.HeroIds.Should().Equal(party.Select(hero => hero.ToString()));
        run!.HeroIds.Should().Equal(party);
    }

    [Fact]
    public async Task CreateDungeonRun_HeroAlreadyInAnActiveRun_IsAFailedPrecondition()
    {
        // Arrange (AC-1.5)
        Guid sharedHero = Guid.NewGuid();
        await Client.CreateDungeonRunAsync(
            Request(Guid.NewGuid(), Guid.NewGuid(), [sharedHero, Guid.NewGuid()]),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Act
        Func<Task> act = async () =>
            await Client.CreateDungeonRunAsync(
                Request(Guid.NewGuid(), Guid.NewGuid(), [Guid.NewGuid(), sharedHero]),
                cancellationToken: TestContext.Current.CancellationToken
            );

        // Assert
        RpcException exception = (await act.Should().ThrowAsync<RpcException>()).Which;
        exception.StatusCode.Should().Be(StatusCode.FailedPrecondition);
        exception.Status.Detail.Should().Contain(sharedHero.ToString());
    }

    [Fact]
    public async Task CreateDungeonRun_RequestNotFromTheCreator_IsPermissionDeniedWithoutARun()
    {
        // Arrange (AC-1.6)
        Guid sessionId = Guid.NewGuid();
        CreateDungeonRunRequest request = Request(Guid.NewGuid(), sessionId);
        request.RequestedByPlayerId = Guid.NewGuid().ToString();

        // Act
        Func<Task> act = async () =>
            await Client.CreateDungeonRunAsync(
                request,
                cancellationToken: TestContext.Current.CancellationToken
            );

        // Assert
        (await act.Should().ThrowAsync<RpcException>())
            .Which.StatusCode.Should()
            .Be(StatusCode.PermissionDenied);
        HttpResponseMessage rest = await factory!
            .CreateClient()
            .GetAsync(
                $"/api/v1/dungeon-runs/{request.CommandId}",
                TestContext.Current.CancellationToken
            );
        rest.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static CreateDungeonRunRequest Request(
        Guid commandId,
        Guid sessionId,
        IEnumerable<Guid>? heroIds = null
    )
    {
        string creator = Guid.NewGuid().ToString();
        CreateDungeonRunRequest request = new()
        {
            CommandId = commandId.ToString(),
            GameSessionId = sessionId.ToString(),
            RequestedByPlayerId = creator,
            CreatorPlayerId = creator,
        };
        request.Participants.AddRange(
            (heroIds ?? [Guid.NewGuid()]).Select(hero => new DungeonRunParticipant
            {
                HeroId = hero.ToString(),
                PlayerId = Guid.NewGuid().ToString(),
            })
        );

        return request;
    }

    public async ValueTask DisposeAsync()
    {
        channel?.Dispose();
        factory?.Dispose();
        if (database is not null)
            await database.DisposeAsync();
    }
}
