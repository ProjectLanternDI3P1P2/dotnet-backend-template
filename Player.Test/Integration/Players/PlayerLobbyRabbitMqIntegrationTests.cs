using System.Globalization;
using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Player.Application;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Domain.Entities;
using Player.Infrastructure;
using Player.Infrastructure.Persistence;
using RabbitMQ.Client;

namespace Player.Test.Integration.Players;

public sealed class PlayerLobbyRabbitMqIntegrationTests
{
    [Fact]
    public async Task PersistedLobbyJoin_WhenInitiallyUnroutable_IsRetriedWithTheSameProtobufBody()
    {
        string host = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_HOST") ?? "";
        Assert.SkipWhen(
            string.IsNullOrWhiteSpace(host),
            "Set PLAYER_TEST_RABBITMQ_HOST to use a test broker."
        );
        string port = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_PORT") ?? "5672";
        string user = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_USER") ?? "guest";
        string password =
            Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_PASSWORD") ?? "guest";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        CancellationToken cancellationToken = timeout.Token;

        var clientFactory = new ConnectionFactory
        {
            HostName = host,
            Port = int.Parse(port, CultureInfo.InvariantCulture),
            UserName = user,
            Password = password,
            AutomaticRecoveryEnabled = false,
        };
        await using IConnection connection = await clientFactory.CreateConnectionAsync(
            cancellationToken
        );
        await using IChannel channel = await connection.CreateChannelAsync(
            cancellationToken: cancellationToken
        );
        string exchange = $"player.events.{Guid.NewGuid():N}";
        const string RoutingKey = "player.game-session-participant-joined.v1";
        await channel.ExchangeDeclareAsync(
            exchange,
            ExchangeType.Topic,
            durable: true,
            cancellationToken: cancellationToken
        );

        try
        {
            await using var database = await TestDatabase.CreateAsync(
                $"player_test_events_{Guid.NewGuid():N}"
            );
            HostApplicationBuilder builder = Host.CreateApplicationBuilder();
            builder.Configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
                    ["RabbitMq:Enabled"] = "true",
                    ["RabbitMq:HostName"] = host,
                    ["RabbitMq:Port"] = port,
                    ["RabbitMq:UserName"] = user,
                    ["RabbitMq:Password"] = password,
                    ["RabbitMq:ExchangeName"] = exchange,
                }
            );
            builder
                .Services.AddInfrastructureServices(builder.Configuration)
                .AddApplicationServices();
            builder.Services.AddSingleton<Serilog.ILogger>(_ =>
                new Serilog.LoggerConfiguration().CreateLogger()
            );
            using IHost player = builder.Build();
            await player.StartAsync(cancellationToken);
            Guid playerId = Guid.NewGuid();
            Guid heroId = Guid.NewGuid();
            var command = new CreateSoloLobbyCommand(playerId, heroId, null, Guid.NewGuid());
            GameSessionSnapshot session = await CreateLobbyAsync(
                player.Services,
                command,
                cancellationToken
            );

            // With no binding RabbitMQ returns the mandatory publish, so the persisted event stays pending.
            OutboxMessage pending = await WaitForOutboxAsync(
                player.Services,
                message => message.Attempts > 0,
                cancellationToken
            );
            pending.PublishedAt.Should().BeNull();

            QueueDeclareOk queue = await channel.QueueDeclareAsync(
                queue: "",
                durable: false,
                exclusive: true,
                autoDelete: true,
                cancellationToken: cancellationToken
            );
            await channel.QueueBindAsync(
                queue.QueueName,
                exchange,
                RoutingKey,
                cancellationToken: cancellationToken
            );
            BasicGetResult? receipt;
            while (
                (
                    receipt = await channel.BasicGetAsync(
                        queue.QueueName,
                        autoAck: true,
                        cancellationToken
                    )
                )
                    is null
            )
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
            }

            receipt.Exchange.Should().Be(exchange);
            receipt.RoutingKey.Should().Be(RoutingKey);
            receipt.BasicProperties.MessageId.Should().Be(pending.MessageId.ToString("D"));
            receipt.BasicProperties.ContentType.Should().Be("application/x-protobuf");
            receipt.BasicProperties.Persistent.Should().BeTrue();
            byte[] body = receipt.Body.ToArray();
            body.Should().Equal(pending.Body);
            var envelope = GameEventEnvelope.Parser.ParseFrom(body);
            GameEventContract.Validate(envelope).Should().BeEmpty();
            envelope.MessageId.Should().Be(pending.MessageId.ToString("D"));
            envelope.TransactionId.Should().Be(pending.TransactionId.ToString("D"));
            envelope.CausationId.Should().Be(command.IdempotencyKey.ToString("D"));
            envelope.ParticipantJoined.GameSessionId.Should().Be(session.SessionId.ToString("D"));
            envelope.ParticipantJoined.Actor.PlayerId.Should().Be(playerId.ToString("D"));
            envelope.ParticipantJoined.Actor.HeroId.Should().Be(heroId.ToString("D"));
            envelope.ParticipantJoined.IsCreator.Should().BeTrue();

            OutboxMessage published = await WaitForOutboxAsync(
                player.Services,
                message => message.PublishedAt is not null,
                cancellationToken
            );
            published.MessageId.Should().Be(pending.MessageId);
            published.Attempts.Should().BeGreaterThan(pending.Attempts);
            await player.StopAsync(cancellationToken);
        }
        finally
        {
            await channel.ExchangeDeleteAsync(
                exchange,
                cancellationToken: TestContext.Current.CancellationToken
            );
        }
    }

    private static async Task<GameSessionSnapshot> CreateLobbyAsync(
        IServiceProvider services,
        CreateSoloLobbyCommand command,
        CancellationToken cancellationToken
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        database.Players.Add(
            new Player.Domain.Entities.Player
            {
                Id = command.PlayerId,
                DisplayName = "Lobby creator",
                AccountStatus = "Active",
                CreatedAt = DateTimeOffset.UtcNow,
            }
        );
        database.HeroClasses.Add(new HeroClass { Code = "mage", Label = "Mage" });
        database.Heroes.Add(
            new Hero
            {
                Id = command.HeroId,
                PlayerId = command.PlayerId,
                ClassCode = "mage",
                Name = "Merlin",
                Level = 1,
                CreatedAt = DateTimeOffset.UtcNow,
            }
        );
        await database.SaveChangesAsync(cancellationToken);
        return await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send<GameSessionSnapshot>(command, cancellationToken);
    }

    private static async Task<OutboxMessage> WaitForOutboxAsync(
        IServiceProvider services,
        Func<OutboxMessage, bool> condition,
        CancellationToken cancellationToken
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        while (true)
        {
            OutboxMessage message = await database
                .OutboxMessages.AsNoTracking()
                .SingleAsync(cancellationToken);
            if (condition(message))
            {
                return message;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }
}
