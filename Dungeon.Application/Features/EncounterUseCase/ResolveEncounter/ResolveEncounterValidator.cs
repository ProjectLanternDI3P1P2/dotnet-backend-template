using Dungeon.Domain.Enums;
using FluentValidation;

namespace Dungeon.Application.Features.EncounterUseCase.ResolveEncounter;

public sealed class ResolveEncounterValidator : AbstractValidator<ResolveEncounterCommand>
{
    public ResolveEncounterValidator()
    {
        RuleFor(command => command.RunId).NotEmpty();
        RuleFor(command => command.EncounterId).NotEmpty();
        RuleFor(command => command.CombatId).NotEmpty();
        RuleFor(command => command.Outcome).IsInEnum();
        RuleFor(command => command.Heroes)
            .NotEmpty()
            .Must(heroes => heroes.DistinctBy(hero => hero.HeroId).Count() == heroes.Count)
            .WithMessage("A combat report must list each hero once.");
        RuleFor(command => command.Heroes)
            .Must(heroes => heroes.Any(hero => hero.IsStanding))
            .When(command => command.Outcome == EncounterOutcome.Won)
            .WithMessage("A victory requires at least one standing hero.");
    }
}
