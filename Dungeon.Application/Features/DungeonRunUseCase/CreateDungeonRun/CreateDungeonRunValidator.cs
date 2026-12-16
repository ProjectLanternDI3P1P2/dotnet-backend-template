using Dungeon.Application.Features.DungeonUseCase;
using FluentValidation;

namespace Dungeon.Application.Features.DungeonRunUseCase.CreateDungeonRun;

public class CreateDungeonRunValidator : AbstractValidator<CreateDungeonRunCommand>
{
    /// <summary>The largest party of a run: one hero per player, four players at most.</summary>
    public const int MaxPartySize = 4;

    public CreateDungeonRunValidator()
    {
        RuleFor(command => command.RunId).NotEmpty().WithMessage("RunId is required.");

        RuleFor(command => command.GameSessionId)
            .NotEmpty()
            .WithMessage("GameSessionId is required.");

        RuleFor(command => command.DungeonLevel).GreaterThan(0);

        RuleFor(command => command.Seed)
            .Must(SeedRules.BeAValidSeed)
            .When(command => command.Seed is not null)
            .WithMessage(SeedRules.InvalidSeedMessage);

        RuleForEach(command => command.HeroIds)
            .NotEmpty()
            .WithMessage("HeroIds must not contain an empty id.");

        RuleFor(command => command.HeroIds)
            .Must(heroIds => heroIds!.Distinct().Count() == heroIds!.Count)
            .When(command => command.HeroIds is not null)
            .WithMessage("HeroIds must list each hero once.");

        // Each hero costs one call to Player whenever the run is loaded (GetDungeonRunHeroes):
        // a party is 1 to 4 players, so a longer list is refused instead of fanned out.
        RuleFor(command => command.HeroIds!.Count)
            .LessThanOrEqualTo(MaxPartySize)
            .When(command => command.HeroIds is not null)
            .WithMessage($"HeroIds must not list more than {MaxPartySize} heroes.");
    }
}
