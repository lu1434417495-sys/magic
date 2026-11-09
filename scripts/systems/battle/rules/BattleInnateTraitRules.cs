using System;
using Godot;

// Innate modifiers use the existing permanent trait-status projection so that
// live state, detached previews, snapshots and saves share the same values.
internal static class BattleInnateTraitRules
{
    internal static readonly StringName JumpDistanceStatusId = "trait_jump_distance_bonus";
    internal static readonly StringName JumpArcHeightStatusId = "trait_jump_arc_height_bonus";
    internal static readonly StringName FallDamageLayerStatusId = "trait_fall_damage_layer_reduction";
    internal static readonly StringName KnockbackDistanceStatusId = "trait_knockback_distance_bonus";
    internal static readonly StringName NearbyAllyMeleeAttackStatusId = "trait_nearby_ally_melee_attack_bonus";
    internal static readonly StringName DirectionalAcPenaltyStatusId = "trait_directional_ac_penalty_reduction";
    internal static readonly StringName AmbushQualificationImmunityStatusId = "trait_ambush_qualification_immunity";

    internal static int GetJumpDistanceBonus(BattleUnitState unit) => GetMagnitude(unit, JumpDistanceStatusId);
    internal static int GetJumpDistanceBonus(BattleUnitReadView unit) => GetMagnitude(unit, JumpDistanceStatusId);
    internal static int GetJumpArcHeightBonus(BattleUnitState unit) => GetMagnitude(unit, JumpArcHeightStatusId);
    internal static int GetJumpArcHeightBonus(BattleUnitReadView unit) => GetMagnitude(unit, JumpArcHeightStatusId);
    internal static int GetFallDamageLayerReduction(BattleUnitState unit) => GetMagnitude(unit, FallDamageLayerStatusId);
    internal static int GetFallDamageLayerReduction(BattleUnitReadView unit) => GetMagnitude(unit, FallDamageLayerStatusId);
    internal static int GetKnockbackDistanceBonus(BattleUnitState unit) => GetMagnitude(unit, KnockbackDistanceStatusId);
    internal static int GetKnockbackDistanceBonus(BattleUnitReadView unit) => GetMagnitude(unit, KnockbackDistanceStatusId);
    internal static int GetNearbyAllyMeleeAttackBonus(BattleUnitState unit) => GetMagnitude(unit, NearbyAllyMeleeAttackStatusId);
    internal static int GetNearbyAllyMeleeAttackBonus(BattleUnitReadView unit) => GetMagnitude(unit, NearbyAllyMeleeAttackStatusId);
    internal static int GetDirectionalAcPenaltyReduction(BattleUnitState unit) => GetMagnitude(unit, DirectionalAcPenaltyStatusId);
    internal static int GetDirectionalAcPenaltyReduction(BattleUnitReadView unit) => GetMagnitude(unit, DirectionalAcPenaltyStatusId);
    internal static bool HasAmbushQualificationImmunity(BattleUnitState unit) => GetMagnitude(unit, AmbushQualificationImmunityStatusId) > 0;
    internal static bool HasAmbushQualificationImmunity(BattleUnitReadView unit) => GetMagnitude(unit, AmbushQualificationImmunityStatusId) > 0;

    private static int GetMagnitude(BattleUnitState unit, StringName statusId)
    {
        BattleStatusEffectState status = unit?.GetStatusEffect(statusId);
        return status != null && status.stacks > 0 ? Math.Max(status.power, 0) : 0;
    }

    private static int GetMagnitude(BattleUnitReadView unit, StringName statusId)
    {
        if (!unit.IsValid)
            return 0;
        BattleStatusReadView status = unit.GetStatus(statusId);
        return status.IsValid && status.Stacks > 0 ? Math.Max(status.Power, 0) : 0;
    }
}
