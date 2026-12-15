using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Application.Features.GameSessionUseCase.GetSessionSnapshot;
using Player.Application.Features.HeroUseCase.DeleteHero;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Persistence.Repositories;

namespace Player.Test.Integration.Players;

/// <summary>The state of a session is tracked, read back and protected, against PostgreSQL.</summary>
[Collection(PlayerEndpointCollection.Name)]
public sealed class SessionLifecycleIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task GetSessionSnapshot_AfterTheLobbyWasCreated_ReturnsItsStateHeroesAndCreationDate()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        DateTimeOffset before = DateTimeOffset.UtcNow.AddMinutes(-1);
        GameSessionSnapshot created = await CreateLobbyAsync(playerId, heroId);

        GameSessionSnapshot snapshot = await ReadAsync(playerId, created.SessionId);

        snapshot.State.Should().Be("Lobby");
        snapshot.Members.Should().ContainSingle(member => member.Id == heroId);
        snapshot.CreatedAt.Should().BeAfter(before);
        snapshot.StartedAt.Should().BeNull();
        snapshot.EndedAt.Should().BeNull();
        snapshot.FailureReason.Should().BeNull();
    }

    [Fact]
    public async Task GetSessionSnapshot_AfterADefeat_ReturnsTheTerminalStateTheReasonAndTheEndDate()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        GameSessionSnapshot created = await CreateLobbyAsync(playerId, heroId);
        await TransitionAsync(
            created.SessionId,
            (repository, session, now) =>
            {
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Active,
                    "DungeonRunCreated",
                    "dungeon",
                    now
                );
                GameSessionTermination.Close(
                    repository,
                    session,
                    GameSessionStatus.Defeated,
                    "HeroesDefeated",
                    "dungeon",
                    now
                );
            }
        );

        GameSessionSnapshot snapshot = await ReadAsync(playerId, created.SessionId);

        snapshot.State.Should().Be("Defeated");
        snapshot.FailureReason.Should().Be("HeroesDefeated");
        snapshot.EndedAt.Should().NotBeNull();
        snapshot.Members.Should().ContainSingle(member => member.Id == heroId);
    }

    [Fact]
    public async Task Transitions_EveryStateChange_IsPersistedAsATraceableFact()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        GameSessionSnapshot created = await CreateLobbyAsync(playerId, heroId);
        await TransitionAsync(
            created.SessionId,
            (repository, session, now) =>
            {
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Active,
                    "DungeonRunCreated",
                    "dungeon",
                    now
                );
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Paused,
                    "PlayerPaused",
                    "player",
                    now
                );
                GameSessionTermination.Close(
                    repository,
                    session,
                    GameSessionStatus.Abandoned,
                    "PlayerAbandoned",
                    "player",
                    now
                );
            }
        );

        await fixture.AssertAsync(context =>
            context
                .GameSessionTransitions.Where(transition =>
                    transition.SessionId == created.SessionId
                )
                .OrderBy(transition => transition.OccurredAt)
                .AsEnumerable()
                .Select(transition =>
                    (transition.SourceStatus, transition.TargetStatus, transition.Cause)
                )
                .Should()
                .BeEquivalentTo(
                    [
                        (GameSessionStatus.None, GameSessionStatus.Lobby, "LobbyCreated"),
                        (GameSessionStatus.Lobby, GameSessionStatus.Active, "DungeonRunCreated"),
                        (GameSessionStatus.Active, GameSessionStatus.Paused, "PlayerPaused"),
                        (GameSessionStatus.Paused, GameSessionStatus.Abandoned, "PlayerAbandoned"),
                    ],
                    options => options.WithoutStrictOrdering()
                )
        );
    }

    [Fact]
    public async Task Transitions_AnInvalidMove_IsRefusedAndNothingIsPersisted()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        GameSessionSnapshot created = await CreateLobbyAsync(playerId, heroId);

        Func<Task> action = () =>
            TransitionAsync(
                created.SessionId,
                (repository, session, now) =>
                    GameSessionTransitions.Apply(
                        repository,
                        session,
                        GameSessionStatus.Completed,
                        "Victory",
                        "dungeon",
                        now
                    )
            );

        await action.Should().ThrowAsync<InvalidSessionTransitionException>();
        (await ReadAsync(playerId, created.SessionId)).State.Should().Be("Lobby");
    }

    [Fact]
    public async Task CreateSoloLobby_WhileTheSessionIsPaused_StillRefusesTheHero()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        GameSessionSnapshot created = await CreateLobbyAsync(playerId, heroId);
        await TransitionAsync(
            created.SessionId,
            (repository, session, now) =>
            {
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Active,
                    "DungeonRunCreated",
                    "dungeon",
                    now
                );
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Paused,
                    "PlayerPaused",
                    "player",
                    now
                );
            }
        );

        Func<Task> secondStart = () => CreateLobbyAsync(playerId, heroId);

        (await secondStart.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(created.SessionId);
    }

    [Fact]
    public async Task DeleteHero_WhileTheSessionIsPaused_IsRefusedAsARunningSession()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        GameSessionSnapshot created = await CreateLobbyAsync(playerId, heroId);
        await TransitionAsync(
            created.SessionId,
            (repository, session, now) =>
            {
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Active,
                    "DungeonRunCreated",
                    "dungeon",
                    now
                );
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Paused,
                    "PlayerPaused",
                    "player",
                    now
                );
            }
        );

        Func<Task> action = () =>
            fixture.InScopeAsync(services =>
                services
                    .GetRequiredService<ISender>()
                    .Send<DeleteHeroResult>(new DeleteHeroCommand(playerId, heroId))
            );

        await action.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Repair_ACompletedSession_BecomesActiveAgainAndHoldsItsHeroes()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        GameSessionSnapshot created = await CreateLobbyAsync(playerId, heroId);
        await TransitionAsync(
            created.SessionId,
            (repository, session, now) =>
            {
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Active,
                    "DungeonRunCreated",
                    "dungeon",
                    now
                );
                GameSessionTermination.Close(
                    repository,
                    session,
                    GameSessionStatus.Completed,
                    "DungeonWon",
                    "dungeon",
                    now
                );
            }
        );

        await RepairAsync(created.SessionId);

        GameSessionSnapshot snapshot = await ReadAsync(playerId, created.SessionId);
        snapshot.State.Should().Be("Active");
        snapshot.EndedAt.Should().BeNull();
        snapshot.FailureReason.Should().BeNull();
        Func<Task> secondStart = () => CreateLobbyAsync(playerId, heroId);
        await secondStart.Should().ThrowAsync<HeroAlreadyInSessionException>();
    }

    [Fact]
    public async Task Repair_WhenTheHeroPlaysAnotherSessionMeanwhile_IsRefused()
    {
        (Guid playerId, Guid heroId) = await SeedHeroAsync();
        GameSessionSnapshot first = await CreateLobbyAsync(playerId, heroId);
        await TransitionAsync(
            first.SessionId,
            (repository, session, now) =>
            {
                GameSessionTransitions.Apply(
                    repository,
                    session,
                    GameSessionStatus.Active,
                    "DungeonRunCreated",
                    "dungeon",
                    now
                );
                GameSessionTermination.Close(
                    repository,
                    session,
                    GameSessionStatus.Completed,
                    "DungeonWon",
                    "dungeon",
                    now
                );
            }
        );
        GameSessionSnapshot second = await CreateLobbyAsync(playerId, heroId);

        Func<Task> action = () => RepairAsync(first.SessionId);

        (await action.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(second.SessionId);
        (await ReadAsync(playerId, first.SessionId)).State.Should().Be("Completed");
    }

    private Task<GameSessionSnapshot> CreateLobbyAsync(Guid playerId, Guid heroId) =>
        fixture.InScopeAsync(services =>
            services
                .GetRequiredService<ISender>()
                .Send<GameSessionSnapshot>(
                    new CreateSoloLobbyCommand(playerId, heroId, null, Guid.NewGuid())
                )
        );

    private Task<GameSessionSnapshot> ReadAsync(Guid playerId, Guid sessionId) =>
        fixture.InScopeAsync(services =>
            services
                .GetRequiredService<ISender>()
                .Send(new GetSessionSnapshotQuery(playerId, sessionId))
        );

    private Task TransitionAsync(
        Guid sessionId,
        Action<GameSessionRepository, GameSession, DateTimeOffset> change
    ) =>
        fixture.InScopeAsync(async services =>
        {
            PlayerDbContext context = services.GetRequiredService<PlayerDbContext>();
            GameSession session = await context
                .GameSessions.Include(x => x.Members)
                .SingleAsync(x => x.Id == sessionId);
            change(new GameSessionRepository(context), session, DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
            return 0;
        });

    private Task RepairAsync(Guid sessionId) =>
        fixture.InScopeAsync(async services =>
        {
            PlayerDbContext context = services.GetRequiredService<PlayerDbContext>();
            var repository = new GameSessionRepository(context);
            GameSession session = (
                await repository.GetByIdForUpdateAsync(sessionId, CancellationToken.None)
            )!;
            await GameSessionRepair.ReopenAsync(
                repository,
                session,
                "Repair",
                "operator",
                DateTimeOffset.UtcNow,
                CancellationToken.None
            );
            await context.SaveChangesAsync();
            return 0;
        });

    private async Task<(Guid PlayerId, Guid HeroId)> SeedHeroAsync()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        string classCode = $"session-lifecycle-{heroId:N}";
        await fixture.SeedAsync(context =>
        {
            context.Players.Add(
                new Player.Domain.Entities.Player
                {
                    Id = playerId,
                    DisplayName = "session-lifecycle-player",
                    AccountStatus = "Active",
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            context.HeroClasses.Add(
                new HeroClass
                {
                    Code = classCode,
                    Label = "Mage",
                    BaseHealth = 45,
                }
            );
            context.Heroes.Add(
                new Hero
                {
                    Id = heroId,
                    PlayerId = playerId,
                    ClassCode = classCode,
                    Name = "Merlin",
                    Level = 1,
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            return Task.CompletedTask;
        });
        return (playerId, heroId);
    }
}
