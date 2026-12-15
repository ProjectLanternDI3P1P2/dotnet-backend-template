using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using Moq;
using Player.Application.Features.GameSessionUseCase.CloseEndedRun;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class CloseEndedRunCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
    private readonly Mock<IGameSessionRepository> _repository = new();
    private readonly CloseEndedRunCommandHandler _handler;

    public CloseEndedRunCommandHandlerTests()
    {
        _handler = new CloseEndedRunCommandHandler(
            _repository.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == Now)
        );
    }

    [Theory]
    [InlineData(RunOutcome.Won, GameSessionStatus.Completed, "Victory")]
    [InlineData(RunOutcome.Lost, GameSessionStatus.Failed, "Defeat")]
    [InlineData(RunOutcome.Abandoned, GameSessionStatus.Abandoned, "PlayerAbandoned")]
    public async Task Handle_EndOfTheSessionRun_ClosesTheSessionAndReleasesTheHero(
        RunOutcome outcome,
        GameSessionStatus expectedStatus,
        string expectedCause
    )
    {
        GameSession session = ActiveSession();

        await _handler.Handle(
            new CloseEndedRunCommand(session.Id, session.DungeonRunId!.Value, outcome),
            TestContext.Current.CancellationToken
        );

        session.Status.Should().Be(expectedStatus);
        session.TerminationReason.Should().Be(expectedCause);
        session.EndedAt.Should().Be(Now);
        session.Members.Single().MemberStatus.Should().Be(GameSessionMemberStatus.Left);
    }

    [Fact]
    public async Task Handle_AnotherRunOfTheSession_ChangesNothing()
    {
        GameSession session = ActiveSession();

        await _handler.Handle(
            new CloseEndedRunCommand(session.Id, Guid.NewGuid(), RunOutcome.Lost),
            TestContext.Current.CancellationToken
        );

        session.Status.Should().Be(GameSessionStatus.Active);
        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UnknownSession_ChangesNothing()
    {
        await _handler.Handle(
            new CloseEndedRunCommand(Guid.NewGuid(), Guid.NewGuid(), RunOutcome.Lost),
            TestContext.Current.CancellationToken
        );

        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Fact]
    public async Task Handle_DeliveredTwice_ClosesTheSessionOnce()
    {
        GameSession session = ActiveSession();
        CloseEndedRunCommand command = new(
            session.Id,
            session.DungeonRunId!.Value,
            RunOutcome.Lost
        );

        await _handler.Handle(command, TestContext.Current.CancellationToken);
        await _handler.Handle(command, TestContext.Current.CancellationToken);

        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Once);
    }

    private GameSession ActiveSession()
    {
        GameSession session = new()
        {
            Id = Guid.NewGuid(),
            Status = GameSessionStatus.Active,
            Mode = "Solo",
            DungeonRunId = Guid.NewGuid(),
            Members =
            [
                new GameSessionMember
                {
                    HeroId = Guid.NewGuid(),
                    MemberStatus = GameSessionMemberStatus.Active,
                },
            ],
        };
        _repository
            .Setup(x => x.GetByIdForUpdateAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        return session;
    }
}
