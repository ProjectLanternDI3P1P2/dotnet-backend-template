using Dungeon.Application.Features.DungeonRunUseCase.AuthorizeDungeonRunAccess;
using Dungeon.Domain.Entities;
using Dungeon.Domain.Exceptions;
using Dungeon.Domain.Repositories;
using Dungeon.Domain.ValueObjects;
using Dungeon.Test.TestSupport;
using FluentAssertions;
using Moq;

namespace Dungeon.Test.Features.DungeonRunUseCase.AuthorizeDungeonRunAccess;

public class AuthorizeDungeonRunAccessQueryHandlerTests
{
    private static readonly Guid Member = Guid.NewGuid();

    private readonly Mock<IDungeonRunRepository> _dungeonRunRepositoryMock = new();
    private readonly AuthorizeDungeonRunAccessQueryHandler _handler;

    public AuthorizeDungeonRunAccessQueryHandlerTests()
    {
        _handler = new AuthorizeDungeonRunAccessQueryHandler(_dungeonRunRepositoryMock.Object);
    }

    [Fact]
    public async Task Handle_PlayerOfTheParty_IsAllowed()
    {
        // Arrange (AC-2.1)
        DungeonRun run = StoreRun([new PartyMember(Member, Guid.NewGuid())]);

        // Act
        Func<Task> act = () => Authorize(run.Id, Member, allowRunsWithoutRoster: false);

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_PlayerOutsideTheLockedParty_IsRefused()
    {
        // Arrange (AC-2.4, AC-2.5): a valid identity, but not one of the party.
        DungeonRun run = StoreRun([new PartyMember(Member, Guid.NewGuid())]);

        // Act
        Func<Task> act = () => Authorize(run.Id, Guid.NewGuid(), allowRunsWithoutRoster: true);

        // Assert
        await act.Should().ThrowAsync<NotRunParticipantException>();
    }

    [Fact]
    public async Task Handle_NoPlayerIdentity_IsRefused()
    {
        // Arrange
        DungeonRun run = StoreRun([new PartyMember(Member, Guid.NewGuid())]);

        // Act
        Func<Task> act = () => Authorize(run.Id, null, allowRunsWithoutRoster: true);

        // Assert
        await act.Should().ThrowAsync<NotRunParticipantException>();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Handle_RunWithoutRoster_IsOpenOnlyWhenAllowed(bool allowed, bool expectedOpen)
    {
        // Arrange: a run of the REST sandbox.
        DungeonRun run = StoreRun(null);

        // Act
        Func<Task> act = () => Authorize(run.Id, Guid.NewGuid(), allowed);

        // Assert
        if (expectedOpen)
        {
            await act.Should().NotThrowAsync();
        }
        else
        {
            await act.Should().ThrowAsync<NotRunParticipantException>();
        }
    }

    [Fact]
    public async Task Handle_UnknownRun_IsNotFound()
    {
        // Act
        Func<Task> act = () => Authorize(Guid.NewGuid(), Member, allowRunsWithoutRoster: true);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    private Task Authorize(Guid runId, Guid? playerId, bool allowRunsWithoutRoster) =>
        _handler.Handle(
            new AuthorizeDungeonRunAccessQuery(runId, playerId, allowRunsWithoutRoster),
            TestContext.Current.CancellationToken
        );

    private DungeonRun StoreRun(IEnumerable<PartyMember>? party)
    {
        DungeonRun run = DungeonRun.Start(
            Guid.NewGuid(),
            Guid.NewGuid(),
            DungeonTestData.Generate(DungeonTestData.ReferenceSeed),
            DateTimeOffset.UtcNow,
            party
        );
        _dungeonRunRepositoryMock
            .Setup(repository => repository.GetByIdAsync(run.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(run);
        return run;
    }
}
