using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Application.Messaging;
using Player.Domain.Entities;
using Player.Domain.Services;
using Player.Infrastructure.Messaging;
using Player.Infrastructure.Persistence;

namespace Player.Test.Integration.Players;

public sealed class PlayerLobbyOutboxIntegrationTests(PlayerEndpointFixture fixture)
    : IClassFixture<PlayerEndpointFixture>
{
    [Fact]
    public async Task CreateSoloLobby_ReplayAndPublisherRetry_PreserveOnePersistedEvent()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        var command = new CreateSoloLobbyCommand(playerId, heroId, null, Guid.NewGuid());
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await fixture.SeedAsync(context =>
        {
            context.Players.Add(
                new Player.Domain.Entities.Player
                {
                    Id = playerId,
                    DisplayName = "Lobby creator",
                    AccountStatus = "Active",
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            context.HeroClasses.Add(new HeroClass { Code = "mage", Label = "Mage" });
            context.Heroes.Add(
                new Hero
                {
                    Id = heroId,
                    PlayerId = playerId,
                    ClassCode = "mage",
                    Name = "Merlin",
                    Level = 1,
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            return Task.CompletedTask;
        });

        GameSessionSnapshot created = await SendAsync(command, cancellationToken);
        GameSessionSnapshot replay = await SendAsync(command, cancellationToken);
        replay.AlreadyExists.Should().BeTrue();
        replay.SessionId.Should().Be(created.SessionId);

        OutboxMessage original = await fixture.InScopeAsync(async services =>
        {
            var context = services.GetRequiredService<PlayerDbContext>();
            GameSessionTransition transition = await context.GameSessionTransitions.SingleAsync(
                transition => transition.SessionId == created.SessionId,
                cancellationToken
            );
            OutboxMessage message = await context.OutboxMessages.SingleAsync(cancellationToken);
            message.TransactionId.Should().Be(transition.Id);
            message.PublishedAt.Should().BeNull();
            var envelope = GameEventEnvelope.Parser.ParseFrom(message.Body);
            envelope.TransactionId.Should().Be(transition.Id.ToString("D"));
            envelope
                .OccurredAt.ToDateTimeOffset()
                .Should()
                .BeCloseTo(transition.OccurredAt, TimeSpan.FromMicroseconds(1));
            return message;
        });

        var publisher = new Mock<IMessagePublisher>(MockBehavior.Strict);
        publisher
            .SetupSequence(adapter =>
                adapter.PublishAsync(
                    It.Is<OutboxMessage>(message =>
                        message.MessageId == original.MessageId
                        && message.Body.SequenceEqual(original.Body)
                    ),
                    cancellationToken
                )
            )
            .ThrowsAsync(new IOException("RabbitMQ unavailable"))
            .Returns(Task.CompletedTask);

        (await DispatchAsync(publisher.Object, cancellationToken)).Should().BeFalse();
        (await DispatchAsync(publisher.Object, cancellationToken)).Should().BeTrue();
        (await DispatchAsync(publisher.Object, cancellationToken)).Should().BeFalse();

        await fixture.AssertAsync(context =>
        {
            OutboxMessage message = context.OutboxMessages.Single();
            message.PublishedAt.Should().NotBeNull();
            message.Attempts.Should().Be(2);
        });
    }

    private Task<GameSessionSnapshot> SendAsync(
        CreateSoloLobbyCommand command,
        CancellationToken cancellationToken
    ) =>
        fixture.InScopeAsync(services =>
            services
                .GetRequiredService<ISender>()
                .Send<GameSessionSnapshot>(command, cancellationToken)
        );

    private Task<bool> DispatchAsync(
        IMessagePublisher publisher,
        CancellationToken cancellationToken
    ) =>
        fixture.InScopeAsync(services =>
            new OutboxDispatcher(
                services.GetRequiredService<PlayerDbContext>(),
                publisher,
                services.GetRequiredService<IClock>(),
                NullLogger<OutboxDispatcher>.Instance
            ).DispatchNextAsync(cancellationToken)
        );
}
