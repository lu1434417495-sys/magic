using System.Collections.Generic;

public sealed partial class BattleAiScoreService
{
    internal static IReadOnlyList<CombatEffectDefinition> BuildSequentialLineHitExpectedEffects(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int targetIndex,
        AttackPreviewData hitPreview
    ) => BattleSkillExpectedOutcomeCalculator.BuildSequentialLineHitExpectedEffects(
        effectDefinitions,
        targetIndex,
        hitPreview
    );
}
