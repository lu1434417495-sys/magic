using Godot;

internal readonly record struct BattleEquipmentRitualAttackEffects(
    CombatEffectDefinition Preparation, CombatEffectDefinition OnHitStatus);

internal static class BattleEquipmentRitualAttackPreviewRules
{
    internal static bool MatchesOrdinaryAttack(BattleEquipmentRitualState ritual, StringName skillId) =>
        ritual?.Profile != null && ritual.Profile.OrdinaryAttackSkillId != ""
        && ritual.Profile.OrdinaryAttackSkillId == skillId;

    internal static BattleEquipmentRitualAttackEffects Capture(BattleState state,
        BattleUnitState summon, BattleUnitState target, int now, StringName skillId)
    {
        if (summon?.IsAlive() != true || summon.ai_blackboard?.summoned != true
            || target?.IsAlive() != true || state == null
            || !state.TryGetUnitTyped(summon.ai_blackboard.summon_source_unit_id, out var owner)
            || owner?.IsAlive() != true)
            return default;
        var ritual = owner.EquipmentRitualState;
        if (ritual?.IsActive(now) != true || ritual.SummonUnitId != summon.unit_id || !MatchesOrdinaryAttack(ritual, skillId))
            return default;
        var profile = ritual.Profile;
        CombatEffectDefinition preparation = ritual.HasPreparation(now)
            ? BattleRuntimeEffectDefinitions.Create("damage", damageTag: profile.PreparationDamageTag,
                diceCount: profile.PreparationDiceCount, diceSides: profile.PreparationDiceSides) : null;
        CombatEffectDefinition onHit = profile.OnHitStatusId != "" && now >= ritual.NextOnHitSaveAtTu
            ? BattleRuntimeEffectDefinitions.Create("status", statusId: profile.OnHitStatusId,
                saveDc: ritual.FrozenOnHitSaveDc, saveAbility: profile.OnHitSaveAbility,
                saveTag: BattleStatusSemanticTable.GetApplicationImmunityTag(profile.OnHitStatusId),
                appliedStatusDurationTu: profile.OnHitStatusDurationTu, durationTu: profile.OnHitStatusDurationTu) : null;
        return new(preparation, onHit);
    }
}
