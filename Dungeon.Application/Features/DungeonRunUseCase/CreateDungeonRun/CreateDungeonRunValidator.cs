using Dungeon.Application.Features.DungeonUseCase;
using Dungeon.Domain.Entities;
using FluentValidation;

namespace Dungeon.Application.Features.DungeonRunUseCase.CreateDungeonRun;

public class CreateDungeonRunValidator : AbstractValidator<CreateDungeonRunCommand>
{
    public CreateDungeonRunValidator()
    {
        RuleFor(command => command.RunId).NotEmpty().WithMessage("RunId is required.");

        RuleFor(command => command.GameSessionId)
            .NotEmpty()
            .WithMessage("GameSessionId is required.");

        RuleFor(command => command.Seed)
            .Must(SeedRules.BeAValidSeed)
            .When(command => command.Seed is not null)
            .WithMessage(SeedRules.InvalidSeedMessage);

        When(
            command => command.HeroIds is not null,
            () =>
            {
                RuleFor(command => command.HeroIds!)
                    .Must(heroIds => heroIds.Count is >= 1 and <= DungeonRun.MaximumPartySize)
                    .WithMessage(
                        $"A run needs 1 hero (solo) to {DungeonRun.MaximumPartySize} heroes (multiplayer)."
                    )
                    .Must(heroIds => heroIds.All(heroId => heroId != Guid.Empty))
                    .WithMessage("Every hero id must be a non-empty UUID.")
                    .Must(heroIds => heroIds.Distinct().Count() == heroIds.Count)
                    .WithMessage("Each hero is listed once.");

                RuleFor(command => command.RequestedByPlayerId)
                    .NotEmpty()
                    .WithMessage("RequestedByPlayerId is required with a roster.");

                RuleFor(command => command.CreatorPlayerId)
                    .NotEmpty()
                    .WithMessage("CreatorPlayerId is required with a roster.");
            }
        );
    }
}
