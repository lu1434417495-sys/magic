using System.Collections.Generic;
#nullable enable

using System;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

#if !CONTENT_JSON_OFFLINE
internal static partial class SkillDiagnosticFixtureProjection
{
    private static CombatAccuracyModifierJsonDto? AccuracyModifier(
        BattleAttackRollModifierSpec? value
    )
    {
        if (value == null)
            return null;

        return new CombatAccuracyModifierJsonDto
        {
            CoverageMode = value.coverage_mode.ToString(),
            AttackDeliveryFilter = value.attack_delivery_filter.ToString(),
            AppliesTo = value.applies_to.ToString(),
            StackKey = value.stack_key.ToString(),
            StackMode = value.stack_mode.ToString(),
            TargetTeamFilter = value.target_team_filter.ToString(),
            Label = value.label ?? "",
        };
    }
}

#endif

internal static class SkillAccuracyModifierDefinitionValidationRules
{
    internal static void AppendValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatEffectDefinition? effect,
        string contextLabel
    )
    {
        if (effect == null)
            return;

        BattleAttackRollModifierSpec? modifier = effect.AccuracyModifierSpec;
        if (modifier == null)
            return;

        string field = $"Skill {skillId} {contextLabel}.accuracy_modifier";
        if (effect.EffectKind != BattleEffectKind.TerrainEffect)
            errors.Add($"{field} is only supported on terrain_effect effects.");
        if (modifier.CoverageModeKind == BattleAttackRollModifierCoverageMode.Unknown)
            errors.Add($"{field}.coverage_mode must be registered.");
        if (modifier.DeliveryFilterKind == BattleAttackRollModifierDeliveryFilter.Unknown)
            errors.Add($"{field}.attack_delivery_filter must be registered.");
        if (modifier.AppliesToKind == BattleAttackRollModifierApplyTarget.Unknown)
            errors.Add($"{field}.applies_to must be registered.");
        if (modifier.StackModeKind == BattleAttackRollModifierStackMode.Unknown)
            errors.Add($"{field}.stack_mode must be registered.");
        if (!CombatTargetTeamContentRules.IsValidSkillTargetTeamFilter(modifier.target_team_filter))
            errors.Add($"{field}.target_team_filter must be a registered explicit team filter.");
        if (modifier.stack_key == "")
            errors.Add($"{field}.stack_key is required.");
        if (string.IsNullOrWhiteSpace(modifier.label))
            errors.Add($"{field}.label is required.");
    }
}
