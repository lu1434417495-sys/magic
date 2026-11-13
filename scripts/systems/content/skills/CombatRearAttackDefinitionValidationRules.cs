using System.Collections.Generic;
using System;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal static class CombatRearAttackDefinitionValidationRules
{
    internal static void AppendValidationErrors(ICollection<string> errors, StringName id,
        CombatSkillDefinition combat, SkillDefinition skill)
    {
        if (combat.RearAttack == null) return;
        void Error(string message) => errors.Add($"Skill {id} combat_profile.rear_attack_profile {message}");
        if (combat.RearAttack.MaximumHeightDelta < 0) Error("maximum_height_delta must be >= 0.");
        if (!Enum.IsDefined(combat.RearAttack.PresentationStyle)) Error("presentation_style must be registered.");
        if (combat.TargetModeKind != BattleTargetMode.Unit || combat.TargetFilterKind != BattleTargetFilter.Enemy
            || combat.TargetSelectionMode != "single_unit" || combat.MinTargetCount != 1
            || combat.MaxTargetCount != 1 || combat.AllowRepeatTarget || combat.MaxHitsPerTarget != 1
            || combat.UnitTargetResolutionMode != "aggregate" || combat.AreaPattern != "single")
            Error("requires exactly one enemy unit target.");
        if (combat.WeaponRangePolicyKind != CombatWeaponRangePolicy.Configured || !combat.RequiresLos
            || combat.RequiredWeaponTypeIds.Count == 0 || combat.RequiredWeaponFamilies.Count != 0 || combat.AllowsNaturalWeapon
            || combat.RangeMovePointCapacityMultiplier != 0)
            Error("requires configured range, LOS and explicit equipped weapon types.");
        if (combat.CastVariants.Count > 0 || combat.PassiveEffectDefinitions.Count > 0
            || combat.CastingTimeTu != 0 || combat.Windup != null || combat.ApproachAttack != null
            || combat.DirectionalPiercing != null || combat.LineThroughAttack != null || combat.SequentialLineHit != null
            || combat.SpellReaction != null || combat.RangedWeaponReaction != null
            || combat.RandomChainAttackCount > 0 || combat.SpecialResolutionProfileId != ""
            || skill?.ContingencyAutomationProfile?.CanBeStoredInContingency == true)
            Error("cannot combine with other movement/attack profiles, reactions, passive effects, variants, delayed casting or contingency.");
        foreach (CombatEffectDefinition effect in combat.EffectDefinitions)
            if (effect == null || effect.EffectKind != BattleEffectKind.Damage || !effect.AddWeaponDice
                || !effect.RequiresWeapon || !effect.UseWeaponPhysicalDamageTag || !effect.ResolveAsWeaponAttack
                || effect.ChainDamage != null || effect.TriggerEventKind != CombatEffectTriggerEvent.None)
                Error("requires ordinary current-weapon damage effects.");
        for (int level = 0; level <= Math.Max(skill?.MaxLevel ?? 0, 0); level++)
        {
            int activeCount = 0;
            foreach (CombatEffectDefinition effect in combat.EffectDefinitions)
                if (effect?.IsUnlockedAtSkillLevel(level) == true) activeCount++;
            if (activeCount != 1 || combat.GetEffectiveRangeValue(level) <= 0)
                Error($"requires positive range and exactly one active damage effect at level {level}.");
            if (combat.GetEffectiveAttackResolutionMode(level) is not
                    (CombatSkillAttackResolutionMode.Auto or CombatSkillAttackResolutionMode.FateAttack)
                || combat.GetEffectiveAttackDefenseMode(level) != CombatSkillAttackDefenseMode.Normal)
                Error($"requires a normal AC weapon attack roll at level {level}.");
        }
    }
}
