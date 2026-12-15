using FluentAssertions;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class GameSessionRepairTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(GameSessionStatus.Completed)]
    [InlineData(GameSessionStatus.Defeated)]
    [InlineData(GameSessionStatus.Failed)]
    [InlineData(GameSessionStatus.Abandoned)]
    public async Task ReopenAsync_ATerminatedSession_BecomesActiveAgainAndIsRecorded(
        GameSessionStatus terminalStatus
    )
    {
        Guid heroId = Guid.NewGuid();
        GameSession session = EndedSession(terminalStatus, heroId);
        Mock<IGameSessionRepository> repository = RepositoryWithoutOpenSession();

        await GameSessionRepair.ReopenAsync(
            repository.Object,
            session,
            "Repair",
            "operator",
            Now,
            TestContext.Current.CancellationToken
        );

        session.Status.Should().Be(GameSessionStatus.Active);
        session.EndedAt.Should().BeNull();
        session.TerminationReason.Should().BeNull();
        session.LastActiveAt.Should().Be(Now);
        session
            .Members.Should()
            .ContainSingle(member =>
                member.MemberStatus == GameSessionMemberStatus.Active && member.LeftAt == null
            );
        repository.Verify(
            x =>
                x.AddTransition(
                    It.Is<GameSessionTransition>(transition =>
                        transition.SourceStatus == terminalStatus
                        && transition.TargetStatus == GameSessionStatus.Active
                        && transition.Cause == "Repair"
                        && transition.Actor == "operator"
                    )
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData(GameSessionStatus.Lobby)]
    [InlineData(GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Paused)]
    public async Task ReopenAsync_ASessionThatIsNotTerminated_IsRefused(GameSessionStatus status)
    {
        GameSession session = EndedSession(status, Guid.NewGuid());
        Mock<IGameSessionRepository> repository = RepositoryWithoutOpenSession();

        Func<Task> action = () =>
            GameSessionRepair.ReopenAsync(
                repository.Object,
                session,
                "Repair",
                "operator",
                Now,
                TestContext.Current.CancellationToken
            );

        await action.Should().ThrowAsync<InvalidSessionTransitionException>();
        repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Fact]
    public async Task ReopenAsync_WhenAHeroIsEngagedInAnotherSession_IsRefusedWithThatSession()
    {
        Guid heroId = Guid.NewGuid();
        Guid otherSessionId = Guid.NewGuid();
        GameSession session = EndedSession(GameSessionStatus.Completed, heroId);
        var repository = new Mock<IGameSessionRepository>();
        repository
            .Setup(x => x.FindOpenSessionIdForHeroAsync(heroId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(otherSessionId);

        Func<Task> action = () =>
            GameSessionRepair.ReopenAsync(
                repository.Object,
                session,
                "Repair",
                "operator",
                Now,
                TestContext.Current.CancellationToken
            );

        (await action.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(otherSessionId);
        session.Status.Should().Be(GameSessionStatus.Completed);
        session.Members.Should().OnlyContain(m => m.MemberStatus == GameSessionMemberStatus.Left);
    }

    [Fact]
    public async Task ReopenAsync_WhenAHeroWasDeleted_IsRefused()
    {
        GameSession session = EndedSession(GameSessionStatus.Abandoned, Guid.NewGuid());
        session.Members.Single().Hero.IsDeleted = true;
        Mock<IGameSessionRepository> repository = RepositoryWithoutOpenSession();

        Func<Task> action = () =>
            GameSessionRepair.ReopenAsync(
                repository.Object,
                session,
                "Repair",
                "operator",
                Now,
                TestContext.Current.CancellationToken
            );

        await action.Should().ThrowAsync<ConflictException>();
        session.Status.Should().Be(GameSessionStatus.Abandoned);
    }

    private static Mock<IGameSessionRepository> RepositoryWithoutOpenSession()
    {
        var repository = new Mock<IGameSessionRepository>();
        repository
            .Setup(x =>
                x.FindOpenSessionIdForHeroAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Guid?)null);
        return repository;
    }

    private static GameSession EndedSession(GameSessionStatus status, Guid heroId) =>
        new()
        {
            Id = Guid.NewGuid(),
            Status = status,
            Mode = "Solo",
            TerminationReason = "Reason",
            EndedAt = Now.AddHours(-1),
            Members =
            [
                new GameSessionMember
                {
                    HeroId = heroId,
                    MemberStatus = GameSessionMemberStatus.Left,
                    LeftAt = Now.AddHours(-1),
                    Hero = new Hero { Id = heroId },
                },
            ],
        };
}
