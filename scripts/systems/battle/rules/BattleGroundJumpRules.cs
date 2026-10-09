using System;
using System.Collections.Generic;
using Godot;

internal static class BattleGroundJumpRules
{
    private static readonly StringName ProneStatusId = "prone";

    internal static bool IsAutonomousGroundJumpSkill(
        SkillDefinition skillDefinition,
        int skillLevel = -1
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            combatProfile == null
            || combatProfile.TargetModeKind != BattleTargetMode.Ground
        )
        {
            return false;
        }
        if (EffectListHasActiveJump(combatProfile.EffectDefinitions, skillLevel))
        {
            return true;
        }
        foreach (
            CombatCastVariantDefinition castVariant in combatProfile.CastVariants
                ?? Array.Empty<CombatCastVariantDefinition>()
        )
        {
            if (
                castVariant != null
                && EffectListHasActiveJump(castVariant.EffectDefinitions, skillLevel)
            )
            {
                return true;
            }
        }
        return false;
    }

    internal static bool IsStanding(BattleUnitReadView unitView) =>
        unitView.IsValid
        && !unitView.HasStatusEffect(ProneStatusId);

    private static bool EffectListHasActiveJump(
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        int skillLevel
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition?.EffectKind == BattleEffectKind.ForcedMove
                && effectDefinition.ForcedMoveModeKind == BattleForcedMoveMode.Jump
                && (skillLevel < 0 || effectDefinition.IsUnlockedAtSkillLevel(skillLevel))
            )
            {
                return true;
            }
        }
        return false;
    }
}
