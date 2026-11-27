using Dungeon.Application.Features.DungeonRunUseCase.CreateDungeonRun;
using Dungeon.Domain.ValueObjects;
using FluentAssertions;
using FluentValidation.Results;

namespace Dungeon.Test.Features.DungeonRunUseCase.CreateDungeonRun;

public class CreateDungeonRunValidatorTests
{
    private static readonly Guid Creator = Guid.NewGuid();

    private readonly CreateDungeonRunValidator _validator = new();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Validate_SoloOrMultiplayerParty_IsValid(int partySize)
    {
        // Act
        ValidationResult result = _validator.Validate(Command(Heroes(partySize)));

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Validate_PartyOfAWrongSize_IsRejectedWithAReason(int partySize)
    {
        // Act (AC-1.3)
        ValidationResult result = _validator.Validate(Command(Heroes(partySize)));

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("1 hero");
    }

    [Fact]
    public void Validate_HeroListedTwice_IsRejected()
    {
        // Arrange
        Guid hero = Guid.NewGuid();

        // Act
        ValidationResult result = _validator.Validate(Command([hero, hero]));

        // Assert
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_PartyWithoutItsCreator_IsRejected()
    {
        // Act
        ValidationResult result = _validator.Validate(
            Command(Heroes(2)) with
            {
                CreatorPlayerId = null,
            }
        );

        // Assert
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_NoRoster_KeepsTheSandboxValid()
    {
        // Act: the REST sandbox starts a run without a party.
        ValidationResult result = _validator.Validate(
            new CreateDungeonRunCommand(Guid.NewGuid(), Guid.NewGuid(), null)
        );

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_ParticipantWithoutItsPlayer_IsRejected()
    {
        // Act: the hub could not tell who plays this hero.
        ValidationResult result = _validator.Validate(
            Command(Heroes(1)) with
            {
                Participants = [new PartyMember(Guid.Empty, Guid.NewGuid())],
            }
        );

        // Assert
        result.IsValid.Should().BeFalse();
    }

    private static List<Guid> Heroes(int count) =>
        [.. Enumerable.Range(0, count).Select(_ => Guid.NewGuid())];

    private static CreateDungeonRunCommand Command(IReadOnlyList<Guid> heroIds) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            [.. heroIds.Select(heroId => new PartyMember(Guid.NewGuid(), heroId))],
            Creator,
            Creator
        );
}
