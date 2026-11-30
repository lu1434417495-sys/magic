using System;
using System.Collections.Generic;
using Godot;
using ActiveEquipmentAbilityBinding = BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding;
using BindingCapability = BattleEquipmentAbilityRuntimeService.BindingCapability;

internal sealed partial class BattleEquipmentAttackModifierResolver : IBattleEquipmentCheckAuraQuery
{
    private enum CheckAuraBenefit { Attack, Save, ArmorClass, DamageReduction }

    public IReadOnlyList<BattleEquipmentCheckAuraBonus> CollectSaveAuras(BattleEquipmentSaveModifierContext context)
        => CollectCheckAuras(context?.BattleState, context?.TargetUnit, context?.SourceUnit,
            context?.SaveTag ?? EmptyId, CheckAuraBenefit.Save);

    private int CollectCheckAuraArmorClassBonus(BattleAttackCheckPolicyContext context, BattleUnitState target)
    {
        int total = 0;
        foreach (var value in BattleEquipmentCheckAuraRules.SelectHighestPerGroup(
            CollectCheckAuras(context?.battle_state, target, null, "", CheckAuraBenefit.ArmorClass)))
            total += value.Bonus;
        return total;
    }

    private void CollectCheckAuraDamageReductions(BattleEquipmentAbilityDamageReductionContext context,
        List<BattleEquipmentAbilityDamageReductionResult> result)
    {
        // A damage aura participates in the canonical fixed-mitigation budget once per main packet.
        // Secondary equipment damage, DOT, terrain, reflection and direct HP changes never enter it.
        if (context?.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect) return;
        foreach (var value in BattleEquipmentCheckAuraRules.SelectHighestPerGroup(
            CollectCheckAuras(context.BattleState, context.TargetUnit, context.SourceUnit,
                context.DamageTag, CheckAuraBenefit.DamageReduction)))
        {
            result.Add(new BattleEquipmentAbilityDamageReductionResult
            {
                SourceKey = $"aura_group::{value.ReplacementGroupId}",
                BindingId = value.BindingId,
                ActionId = value.AuraId,
                Amount = value.Bonus,
                PreservePositiveDamage = true,
                Label = value.AuraId.ToString(),
            });
        }
    }

    private void CollectCheckAuraAttackBonuses(BattleAttackCheckPolicyContext context,
        BattleUnitState attacker, BattleUnitState target, List<BattleAttackRollModifierSpec> result)
    {
        foreach (var value in BattleEquipmentCheckAuraRules.SelectHighestPerGroup(
            CollectCheckAuras(context.battle_state, attacker, target, "", CheckAuraBenefit.Attack)))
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
        foreach (BattleEquipmentCheckAuraBonus value in
            BattleEquipmentCheckAuraRules.SelectHighestPerSourceAndGroup(
                CollectHostileAttackPenaltyAuras(context?.battle_state, attacker),
                maximumSourcesPerGroup: 2
            ))
        {
            result.Add(new BattleAttackRollModifierSpec
            {
                source_domain = "equipment_ability_aura",
                source_id = value.BindingId,
                source_instance_id = value.SourceUnitId.ToString(),
                label = value.AuraId.ToString(),
                modifier_delta = -value.Bonus,
                stack_key = $"{value.ReplacementGroupId}:{value.SourceUnitId}",
                stack_mode = "max",
                target_team_filter = "enemy",
                endpoint_mode = "attacker",
                footprint_mode = "any_cell",
                applies_to = "attack_roll",
            });
        }
    }

    private IReadOnlyList<BattleEquipmentCheckAuraBonus> CollectHostileAttackPenaltyAuras(
        BattleState state,
        BattleUnitState attacker
    )
    {
        var result = new List<BattleEquipmentCheckAuraBonus>();
        if (_collectActiveBindings == null || state == null || attacker?.IsAlive() != true)
            return result;
        foreach ((BattleUnitState source, IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings) candidate
            in CollectCheckAuraSourceCandidates(state, attacker, BattleTypedNames.TargetFilterEnemy))
        {
            BattleUnitState source = candidate.source;
            foreach (ActiveEquipmentAbilityBinding active in candidate.activeBindings)
            foreach (EquipmentCheckAuraDefinition aura in active.Binding.GetProfiles<EquipmentCheckAuraDefinition>())
            {
                if (aura.HostileAttackPenalty <= 0
                    || (aura.HostileCreatureTags.Count > 0
                        && !MatchesCreatureType(attacker, aura.HostileCreatureTags))
                    || !AuraReaches(state, source, attacker, aura)
                    || (aura.EnvironmentTag?.IsEmpty == false
                        && state.GetEnvironmentSnapshot()?.HasGlobalTag(aura.EnvironmentTag) != true)
                    || !HasRequiredOwnedStatus(state, source, active, aura.RequiredStatusId))
                {
                    continue;
                }
                result.Add(new BattleEquipmentCheckAuraBonus
                {
                    SourceUnitId = source.unit_id,
                    BindingId = active.Binding.BindingId,
                    AuraId = aura.AuraId,
                    ReplacementGroupId = aura.ReplacementGroupId,
                    Bonus = aura.HostileAttackPenalty,
                });
            }
        }
        return result.AsReadOnly();
    }

    private int CollectCheckAuraArmorClassPenalty(
        BattleAttackCheckPolicyContext context,
        BattleUnitState target
    )
    {
        var candidates = new List<BattleEquipmentCheckAuraBonus>();
        BattleState state = context?.battle_state;
        if (_collectActiveBindings == null || state == null || target?.IsAlive() != true)
            return 0;
        foreach ((BattleUnitState source, IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings) candidate
            in CollectCheckAuraSourceCandidates(state, target, BattleTypedNames.TargetFilterEnemy))
        {
            BattleUnitState source = candidate.source;
            foreach (ActiveEquipmentAbilityBinding active in candidate.activeBindings)
            foreach (var aura in active.Binding.GetProfiles<EquipmentCheckAuraDefinition>())
            {
                if (aura.HostileArmorClassPenalty <= 0
                    || (aura.HostileCreatureTags.Count > 0
                        && !MatchesCreatureType(target, aura.HostileCreatureTags))
                    || (aura.HostileTargetLowerCr
                        && !BattleChallengeRatingRules.IsLowerThanSourceLevel(target, source))
                    || !AuraReaches(state, source, target, aura)
                    || (aura.EnvironmentTag?.IsEmpty == false
                        && state.GetEnvironmentSnapshot()?.HasGlobalTag(aura.EnvironmentTag) != true)
                    || !HasRequiredOwnedStatus(state, source, active, aura.RequiredStatusId))
                {
                    continue;
                }
                candidates.Add(new BattleEquipmentCheckAuraBonus
                {
                    SourceUnitId = source.unit_id,
                    BindingId = active.Binding.BindingId,
                    AuraId = aura.AuraId,
                    ReplacementGroupId = aura.ReplacementGroupId,
                    Bonus = aura.HostileArmorClassPenalty,
                });
            }
        }
        int total = 0;
        foreach (var selected in BattleEquipmentCheckAuraRules.SelectHighestPerGroup(candidates))
            total += selected.Bonus;
        return total;
    }

    private IReadOnlyList<BattleEquipmentCheckAuraBonus> CollectCheckAuras(BattleState state,
        BattleUnitState beneficiary, BattleUnitState opponent, StringName conditionTag, CheckAuraBenefit benefit)
    {
        var result = new List<BattleEquipmentCheckAuraBonus>();
        if (_collectActiveBindings == null || state == null || beneficiary?.IsAlive() != true) return result;
        foreach ((BattleUnitState source, IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings) candidate
            in CollectCheckAuraSourceCandidates(state, beneficiary, BattleTypedNames.TargetFilterAlly))
        {
            BattleUnitState source = candidate.source;
            foreach (ActiveEquipmentAbilityBinding active in candidate.activeBindings)
            foreach (var aura in active.Binding.GetProfiles<EquipmentCheckAuraDefinition>())
            {
                int bonus = benefit switch
                {
                    CheckAuraBenefit.Attack => aura.AttackBonus,
                    CheckAuraBenefit.Save => aura.SaveBonus,
                    CheckAuraBenefit.ArmorClass => aura.ArmorClassBonus,
                    CheckAuraBenefit.DamageReduction => aura.DamageReduction,
                    _ => 0,
                };
                if (bonus <= 0 || (aura.SelfOnly && source.unit_id != beneficiary.unit_id)
                    || (aura.ExcludeSourceUnit && source.unit_id == beneficiary.unit_id)
                    || !AuraReaches(state, source, beneficiary, aura)
                    || (aura.EnvironmentTag?.IsEmpty == false && state.GetEnvironmentSnapshot()?.HasGlobalTag(aura.EnvironmentTag) != true)
                    || !HasRequiredOwnedStatus(state, source, active, aura.RequiredStatusId)) continue;
                if (benefit == CheckAuraBenefit.Attack && aura.AttackTargetLowerCr
                    && !BattleChallengeRatingRules.IsLowerThanSourceLevel(opponent, source)) continue;
                if (benefit == CheckAuraBenefit.Attack && aura.AttackTargetCreatureTags.Count > 0
                    && !MatchesCreatureType(opponent, aura.AttackTargetCreatureTags)) continue;
                if (benefit == CheckAuraBenefit.Save && aura.SaveTags.Count > 0
                    && !ContainsTag(aura.SaveTags, conditionTag)) continue;
                if (benefit == CheckAuraBenefit.DamageReduction && aura.DamageTags.Count > 0
                    && !ContainsTag(aura.DamageTags, conditionTag)) continue;
                result.Add(new BattleEquipmentCheckAuraBonus
                {
                    SourceUnitId = source.unit_id, BindingId = active.Binding.BindingId,
                    AuraId = aura.AuraId, ReplacementGroupId = aura.ReplacementGroupId, Bonus = bonus,
                });
            }
        }
        return result.AsReadOnly();
    }

    private List<(BattleUnitState source, IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings)>
        CollectCheckAuraSourceCandidates(BattleState state, BattleUnitState beneficiary, StringName teamFilter)
    {
        var candidates = new List<(BattleUnitState source, IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings)>();
        foreach (BattleUnitState source in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (source?.IsAlive() != true
                || !BattleTargetTeamRules.IsUnitValidForFilter(source, beneficiary, teamFilter))
                continue;
            IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings =
                _collectActiveBindings(source, BindingCapability.CheckAura);
            if (activeBindings.Count > 0)
                candidates.Add((source, activeBindings));
        }
        candidates.Sort((left, right) => string.CompareOrdinal(
            left.source.unit_id.ToString(), right.source.unit_id.ToString()));
        return candidates;
    }

    private bool AuraReaches(
        BattleState state,
        BattleUnitState source,
        BattleUnitState target,
        EquipmentCheckAuraDefinition aura
    )
    {
        return BattleEquipmentCheckAuraRules.CoversTarget(state, _gridService, source, target, aura);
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
        return BattleEquipmentCheckAuraRules.HasRequiredOwnedStatus(state, source, active.Source, active.Binding, requiredStatusId);
    }
}
