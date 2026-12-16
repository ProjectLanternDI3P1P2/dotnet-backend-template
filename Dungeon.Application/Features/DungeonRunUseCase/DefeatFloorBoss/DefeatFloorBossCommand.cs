using Dungeon.Application.Abstractions;

namespace Dungeon.Application.Features.DungeonRunUseCase.DefeatFloorBoss;

/// <summary>
/// Stand-in for untracked exploration only. Real fights end via ReportCombatResult.
/// </summary>
public record DefeatFloorBossCommand(Guid RunId) : ICommand;
