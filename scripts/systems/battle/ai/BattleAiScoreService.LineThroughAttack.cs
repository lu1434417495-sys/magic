using System.Collections.Generic;

public sealed partial class BattleAiScoreService
{
    internal static IReadOnlyList<CombatEffectDefinition> BuildLineThroughAttackExpectedEffects(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        CombatLineThroughAttackDefinition profile,
        int skillLevel,
        int targetIndex,
        int targetCount,
        AttackPreviewData hitPreview
    ) => BattleSkillExpectedOutcomeCalculator.BuildLineThroughAttackExpectedEffects(
        effectDefinitions,
        profile,
        skillLevel,
        targetIndex,
        targetCount,
        hitPreview
    );
}
