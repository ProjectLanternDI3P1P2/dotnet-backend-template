using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Dungeon.Application.Features.DungeonRunUseCase.GetDungeonRunById;
using Dungeon.Application.Features.DungeonRunUseCase.GetDungeonRunHeroes;
using Dungeon.Application.Models;
using Dungeon.Contracts.V1;
using Dungeon.Domain.Entities;
using Dungeon.Infrastructure;
using Dungeon.Infrastructure.Persistence;
using Dungeon.Test.TestSupport;
using FluentAssertions;
using Grpc.Core;
using Grpc.Net.Client;
using Leaderboard.Contracts.Collection.V1;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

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

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DungeonDbContext>();
        (await db.OutboxMessages.AnyAsync(TestContext.Current.CancellationToken))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task CreateDungeonRun_Party_ExposesEachHeroAppearanceThroughRest()
    {
        // Arrange: one hero customized in Player's editor, one Player cannot describe.
        Guid customized = Guid.NewGuid();
        Guid unknown = Guid.NewGuid();
        HeroAppearance chosen = new(5, "dap1", 9);
        factory!.Services.GetRequiredService<FakeHeroAppearanceClient>().Choose(customized, chosen);
        CreateDungeonRunRequest request = new()
        {
            CommandId = Guid.NewGuid().ToString(),
            GameSessionId = Guid.NewGuid().ToString(),
            Participants =
            {
                new DungeonRunParticipant { HeroId = customized.ToString() },
                new DungeonRunParticipant { HeroId = unknown.ToString() },
            },
        };

        // Act
        CreateDungeonRunResponse response = await Client.CreateDungeonRunAsync(
            request,
            cancellationToken: TestContext.Current.CancellationToken
        );
        var heroes = await factory
            .CreateClient()
            .GetFromJsonAsync<GetDungeonRunHeroesResult>(
                $"/api/v1/dungeon-runs/{response.RunId}/heroes",
                TestContext.Current.CancellationToken
            );

        // Assert
        heroes!.RunId.Should().Be(Guid.Parse(response.RunId));
        heroes
            .Heroes.Should()
            .Equal(
                new RunHeroResult(customized, chosen, false),
                new RunHeroResult(unknown, HeroAppearance.Default, true)
            );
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

    [Fact]
    public async Task CreateDungeonRun_ConcurrentCommandsForOneSession_StoreOneCollectionEvent()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        Guid sessionId = Guid.NewGuid();
        CreateDungeonRunRequest request = Request(Guid.NewGuid(), sessionId);
        request.Participants[0].PlayerId = Guid.NewGuid().ToString();
        request.Participants.Add(
            new DungeonRunParticipant
            {
                HeroId = Guid.NewGuid().ToString(),
                PlayerId = Guid.NewGuid().ToString(),
            }
        );
        CreateDungeonRunRequest retry = request.Clone();
        retry.CommandId = Guid.NewGuid().ToString();

        CreateDungeonRunResponse[] results = await Task.WhenAll(
            Client
                .CreateDungeonRunAsync(request, cancellationToken: cancellationToken)
                .ResponseAsync,
            Client.CreateDungeonRunAsync(retry, cancellationToken: cancellationToken).ResponseAsync
        );
        results[1].RunId.Should().Be(results[0].RunId);

        await using var scope = factory!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DungeonDbContext>();
        var run = await db.DungeonRuns.SingleAsync(cancellationToken);
        var message = await db.OutboxMessages.SingleAsync(cancellationToken);
        var envelope = GameEventEnvelope.Parser.ParseFrom(message.Body);
        GameEventContract.Validate(envelope).Should().BeEmpty();
        message.RoutingKey.Should().Be("dungeon.dungeon-run-started.v1");
        envelope.MessageId.Should().Be(message.MessageId.ToString());
        envelope.TransactionId.Should().Be(run.Id.ToString());
        envelope.CausationId.Should().Be(run.Id.ToString());
        envelope.CorrelationId.Should().Be(sessionId.ToString());
        envelope
            .OccurredAt.ToDateTimeOffset()
            .Should()
            .BeCloseTo(run.StartedAt, TimeSpan.FromMicroseconds(1));
        envelope.DungeonRunStarted.DungeonId.Should().Be(run.Id.ToString());
        envelope.DungeonRunStarted.GameSessionId.Should().Be(sessionId.ToString());
        envelope.DungeonRunStarted.InitialFloorNumber.Should().Be(1);
        envelope
            .DungeonRunStarted.Participants.Select(actor => (actor.HeroId, actor.PlayerId))
            .Should()
            .BeEquivalentTo(
                request.Participants.Select(participant =>
                    (participant.HeroId, participant.PlayerId)
                )
            );
    }

    [Fact]
    public async Task OutboxWorker_WhenRouteIsMissing_RetriesTheSameProtobufMessage()
    {
        string? uri = Environment.GetEnvironmentVariable("DUNGEON_TEST_RABBITMQ_URI");
        Assert.SkipWhen(
            string.IsNullOrEmpty(uri),
            "DUNGEON_TEST_RABBITMQ_URI is required for the broker test."
        );
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        CancellationToken cancellationToken = timeout.Token;
        var broker = new ConnectionFactory { Uri = new Uri(uri!) };
        string exchange = $"dungeon.test.{Guid.NewGuid():N}";
        await using IConnection connection = await broker.CreateConnectionAsync(cancellationToken);
        await using IChannel channel = await connection.CreateChannelAsync(
            cancellationToken: cancellationToken
        );

        var request = Request(Guid.NewGuid(), Guid.NewGuid());
        request.Participants[0].PlayerId = Guid.NewGuid().ToString();
        await Client.CreateDungeonRunAsync(request, cancellationToken: cancellationToken);
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = database!.ConnectionString,
                ["RabbitMq:Enabled"] = "true",
                ["RabbitMq:ExchangeName"] = exchange,
                ["RabbitMq:HostName"] = broker.HostName,
                ["RabbitMq:Port"] = broker.Port.ToString(CultureInfo.InvariantCulture),
                ["RabbitMq:VirtualHost"] = broker.VirtualHost,
                ["RabbitMq:UserName"] = broker.UserName,
                ["RabbitMq:Password"] = broker.Password,
            }
        );
        builder.Services.AddInfrastructureServices(builder.Configuration);
        using IHost workerHost = builder.Build();
        try
        {
            await workerHost.StartAsync(cancellationToken);
            await using var scope = workerHost.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DungeonDbContext>();
            OutboxMessage pending = await WaitForOutboxAsync(
                db,
                message => message.Attempts > 0,
                cancellationToken
            );
            pending.PublishedAt.Should().BeNull();

            QueueDeclareOk queue = await channel.QueueDeclareAsync(
                cancellationToken: cancellationToken
            );
            await channel.QueueBindAsync(
                queue.QueueName,
                exchange,
                pending.RoutingKey,
                cancellationToken: cancellationToken
            );
            OutboxMessage published = await WaitForOutboxAsync(
                db,
                message => message.PublishedAt.HasValue,
                cancellationToken
            );
            published.Attempts.Should().BeGreaterThan(pending.Attempts);

            BasicGetResult? receipt = await channel.BasicGetAsync(
                queue.QueueName,
                autoAck: true,
                cancellationToken
            );
            receipt.Should().NotBeNull();
            receipt!.BasicProperties.MessageId.Should().Be(pending.MessageId.ToString());
            receipt.BasicProperties.Persistent.Should().BeTrue();
            receipt.BasicProperties.ContentType.Should().Be("application/x-protobuf");
            receipt.Body.ToArray().Should().Equal(pending.Body);
        }
        finally
        {
            await workerHost.StopAsync(TestContext.Current.CancellationToken);
            await channel.ExchangeDeleteAsync(
                exchange,
                cancellationToken: TestContext.Current.CancellationToken
            );
        }
    }

    private static async Task<OutboxMessage> WaitForOutboxAsync(
        DungeonDbContext db,
        Func<OutboxMessage, bool> condition,
        CancellationToken cancellationToken
    )
    {
        while (true)
        {
            var message = await db.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
            if (condition(message))
                return message;

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    private DungeonRunService.DungeonRunServiceClient Client =>
        client ?? throw new InvalidOperationException("Fixture not initialized.");

    private static CreateDungeonRunRequest Request(Guid commandId, Guid sessionId) =>
        new()
        {
            CommandId = commandId.ToString(),
            GameSessionId = sessionId.ToString(),
            Participants = { new DungeonRunParticipant { HeroId = Guid.NewGuid().ToString() } },
        };

    public async ValueTask DisposeAsync()
    {
        channel?.Dispose();
        factory?.Dispose();
        if (database is not null)
            await database.DisposeAsync();
    }
}
