using Player.Application.Abstractions;

namespace Player.Application.Features.HeroUseCase.ApplyLevelUp;

public sealed record ApplyLevelUpCommand(Guid PlayerId, Guid HeroId, int NewLevel) : ICommand;
