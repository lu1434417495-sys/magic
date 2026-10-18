using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAttackModifierResolver : IBattleEquipmentCheckAuraQuery
{
    public IReadOnlyList<BattleEquipmentCheckAuraBonus> CollectSaveAuras(BattleEquipmentSaveModifierContext context)
        => CollectCheckAuras(context?.BattleState, context?.TargetUnit, context?.SourceUnit,
            context?.SaveTag ?? new StringName(""), forAttack: false);

    private void CollectCheckAuraAttackBonuses(BattleAttackCheckPolicyContext context,
        BattleUnitState attacker, BattleUnitState target, List<BattleAttackRollModifierSpec> result)
    {
        foreach (var value in BattleEquipmentCheckAuraRules.SelectHighestPerGroup(
            CollectCheckAuras(context.battle_state, attacker, target, "", forAttack: true)))
        {
            result.Add(new BattleAttackRollModifierSpec
            {
                source_domain = "equipment_ability_aura",
                source_id = value.BindingId,
                source_instance_id = value.SourceUnitId.ToString(),
                label = value.AuraId.ToString(),
                modifier_delta = value.Bonus,
                stack_key = value.ReplacementGroupId,
                stack_mode = "max",
                target_team_filter = "enemy",
                endpoint_mode = "target",
                footprint_mode = "any_cell",
                applies_to = "attack_roll",
            });
        }
    }

    private IReadOnlyList<BattleEquipmentCheckAuraBonus> CollectCheckAuras(BattleState state,
        BattleUnitState beneficiary, BattleUnitState opponent, StringName saveTag, bool forAttack)
    {
        var result = new List<BattleEquipmentCheckAuraBonus>();
        if (_owner == null || state == null || beneficiary?.IsAlive() != true) return result;
        foreach (StringName sourceId in state.GetUnitIdsTyped(sorted: true))
        {
            if (!state.TryGetUnitTyped(sourceId, out BattleUnitState source) || source?.IsAlive() != true
                || !BattleTargetTeamRules.IsUnitValidForFilter(source, beneficiary, "ally")) continue;
            foreach (var active in _owner.CollectActiveBindings(source))
            foreach (var aura in active.Binding.CheckAuras)
            {
                int bonus = forAttack ? aura.AttackBonus : aura.SaveBonus;
                if (bonus <= 0 || (aura.SelfOnly && source.unit_id != beneficiary.unit_id)
                    || BattleGridDistanceService.GetDistanceBetweenUnits(source, beneficiary) > aura.Radius
                    || (aura.EnvironmentTag != "" && state.GetEnvironmentSnapshot()?.HasGlobalTag(aura.EnvironmentTag) != true)
                    || !HasRequiredOwnedStatus(state, source, active, aura.RequiredStatusId)) continue;
                if (forAttack && aura.AttackTargetCreatureTags.Count > 0
                    && !MatchesCreatureType(opponent, aura.AttackTargetCreatureTags)) continue;
                if (!forAttack && aura.SaveTags.Count > 0 && !ContainsTag(aura.SaveTags, saveTag)) continue;
                result.Add(new BattleEquipmentCheckAuraBonus
                {
                    SourceUnitId = source.unit_id, BindingId = active.Binding.BindingId,
                    AuraId = aura.AuraId, ReplacementGroupId = aura.ReplacementGroupId, Bonus = bonus,
                });
            }
        }
        return result.AsReadOnly();
    }

    private static bool MatchesCreatureType(BattleUnitState unit, IReadOnlyList<StringName> tags)
    {
        if (unit == null) return false;
        foreach (StringName tag in tags) if (unit.HasCreatureTypeTag(tag)) return true;
        return false;
    }

    private static bool ContainsTag(IReadOnlyList<StringName> tags, StringName tag)
    {
        foreach (StringName candidate in tags) if (candidate == tag) return true;
        return false;
    }

    private static bool HasRequiredOwnedStatus(
        BattleState state,
        BattleUnitState source,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active,
        StringName requiredStatusId)
    {
        if (requiredStatusId == "") return true;
        BattleStatusEffectState status = source?.GetStatusEffect(requiredStatusId);
        if (status == null || status.stacks <= 0
            || status.source_provenance_unit_id != source.unit_id
            || status.source_provenance_binding_id != active.Binding.BindingId
            || status.source_provenance_effective_key != active.Source.EffectiveInstanceKey
            || BattleEquipmentAbilitySourceState.ToSourceKind(status.source_provenance_source_kind)
                != active.Source.SourceKind) return false;
        int now = state?.timeline?.current_tu ?? 0;
        foreach (EquipmentBoundStatus bound in source.EquipmentTemporalState.BoundStatuses.Values)
        {
            if (bound.StatusId == requiredStatusId
                && bound.BindingId == active.Binding.BindingId
                && bound.EffectiveKey == active.Source.EffectiveInstanceKey
                && bound.SourceKind == active.Source.SourceKind)
                return now < bound.ExpiresAtTu;
        }
        return false;
    }
}
