using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentResourceActionStamp(BattleEquipmentResourceKey Key,
    StringName BindingId, StringName ActionId, int Cost, int GuardAmount, int GuardRange, int FormEndsAtTu);

internal sealed class BattleEquipmentResourceActionView
{
    internal BattleEquipmentResourceKey Key { get; init; }
    internal EquipmentAbilityBindingDefinition Binding { get; init; }
    internal EquipmentBattleResourceProfileDefinition Profile { get; init; }
    internal EquipmentBattleResourceActionDefinition Action { get; init; }
    internal int Amount { get; init; }
    internal int Capacity => Profile.Capacity;
    internal int BaseCost => Action.ResourceCost;
    internal int EffectiveCost { get; init; }
    internal int Gain => Math.Min(Action.GainAmount, Math.Max(Capacity - Amount, 0));
    internal int CooldownRemainingTu { get; init; }
    internal int FormRemainingTu { get; init; }
    internal int CoolingRemainingTu { get; init; }
    internal int NextGainRemainingTu { get; init; }
    internal int GuardAmount { get; init; }
    internal int GuardRange { get; init; }
    internal bool IsSelectable => DisabledReason == "";
    internal StringName DisabledReason { get; init; } = "";
    internal BattleEquipmentResourceActionStamp Stamp { get; init; }
}

// Queries never allocate a live pool or advance its clock. Mutations are confined
// to battle initialization, lifecycle reconciliation and command/damage commits.
internal static class BattleEquipmentResourceRules
{
    internal static bool SourceActive(BattleUnitState unit, EquipmentAbilityBindingDefinition binding)
    {
        if (unit?.IsAlive() != true || binding == null) return false;
        if (binding.RequiredEffectiveTraitIds.Any(id => !unit.HasEffectiveTrait(id))
            || binding.ExcludedEffectiveTraitIds.Any(unit.HasEffectiveTrait)) return false;
        return unit.GetEquipmentAbilitySourcesReadViewTyped().Any(s => s?.AbilityIds?.Contains(binding.BindingId) == true);
    }

    internal static BattleEquipmentResourceActionView ResolveAction(BattleState state, BattleUnitState unit,
        EquipmentAbilityBindingDefinition binding, StringName grantedActionId)
    {
        if (state == null || unit == null || binding == null) return null;
        foreach (var profile in binding.GetProfiles<EquipmentBattleResourceProfileDefinition>())
        {
            var action = profile.Actions.FirstOrDefault(a => a.GrantedActionId == grantedActionId);
            if (action == null) continue;
            var key = new BattleEquipmentResourceKey(unit.unit_id, profile.GearSetId, profile.PoolId);
            state.TryGetEquipmentResource(key, out var live);
            int now = state.timeline?.current_tu ?? 0;
            var projected = live?.Clone() ?? new BattleEquipmentResourceState();
            bool active = SourceActive(unit, binding);
            bool formQualified = active && unit.HasEffectiveTrait(profile.FormRequiredTraitId);
            projected.Advance(now, active, unit.IsAlive(), formQualified, profile);
            bool upgraded = action.UpgradeRequiredTraitId != "" && unit.HasEffectiveTrait(action.UpgradeRequiredTraitId);
            int amount = upgraded ? action.UpgradeAmount : action.Amount;
            int range = upgraded ? action.UpgradeRange : action.Range;
            int cost = projected.IsFormActive(now) && action.Kind != EquipmentBattleResourceActionKind.Overdrive
                && action.ResourceCost > 0 ? Math.Max(profile.MinimumCost, action.ResourceCost - profile.FormCostReduction) : action.ResourceCost;
            int cooldown = Math.Max(projected.NextActionTu(action.GrantedActionId) - now, 0);
            StringName reason = !active || action.RequiredTraitId != "" && !unit.HasEffectiveTrait(action.RequiredTraitId)
                ? "equipment_resource_tier_missing" : live == null || !live.Initialized ? "equipment_resource_uninitialized"
                : cooldown > 0 ? "equipment_resource_cooldown" : projected.Amount < cost ? "equipment_resource_insufficient"
                : action.Kind == EquipmentBattleResourceActionKind.Gain && projected.Amount >= profile.Capacity ? "equipment_resource_full"
                : action.Kind == EquipmentBattleResourceActionKind.Overdrive && projected.IsFormActive(now) ? "equipment_resource_form_active" : "";
            if (reason == "" && action.Kind == EquipmentBattleResourceActionKind.MovementPreparation)
            {
                var grant = binding.GrantedActions.FirstOrDefault(g => g.GrantedActionId == grantedActionId);
                if (grant != null && unit.EquipmentTemporalState.HasMovePreparation(grant.SkillId))
                    reason = "equipment_resource_move_prepared";
            }
            if (reason == "" && action.Kind == EquipmentBattleResourceActionKind.TemporaryHitPoints && range == 0
                && !BattleTemporaryHitPointService.CanImprove(unit, amount, now + action.DurationTu,
                    TemporaryHpIdentity(unit, profile, action), now)) reason = "equipment_resource_guard_no_improvement";
            return new BattleEquipmentResourceActionView
            {
                Key = key, Binding = binding, Profile = profile, Action = action, Amount = projected.Amount,
                EffectiveCost = cost, CooldownRemainingTu = cooldown, GuardAmount = amount, GuardRange = range,
                FormRemainingTu = Math.Max(projected.FormEndsAtTu - now, 0),
                CoolingRemainingTu = Math.Max(projected.CoolingEndsAtTu - now, 0),
                NextGainRemainingTu = Math.Max(projected.NextGainTu - now, 0), DisabledReason = reason,
                Stamp = new(key, binding.BindingId, action.GrantedActionId, cost, amount, range, projected.FormEndsAtTu),
            };
        }
        return null;
    }

    internal static IReadOnlyList<BattleEquipmentResourceActionView> EnumerateViews(BattleState state, BattleUnitState unit,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        var result = new List<BattleEquipmentResourceActionView>();
        if (state == null || unit == null || bindings == null) return result;
        foreach (var binding in bindings.Values)
            if (binding.GetProfiles<EquipmentBattleResourceProfileDefinition>().Count > 0 && SourceActive(unit, binding))
                foreach (var profile in binding.GetProfiles<EquipmentBattleResourceProfileDefinition>())
                    foreach (var action in profile.Actions)
                        if (ResolveAction(state, unit, binding, action.GrantedActionId) is { } view) result.Add(view);
        return result;
    }

    internal static void Reconcile(BattleState state,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings, bool battleStart = false)
    {
        if (state == null || bindings == null) return;
        state.EquipmentResourceBindings = bindings;
        int now = state.timeline?.current_tu ?? 0;
        foreach (var unit in state.GetUnitsTyped())
            foreach (var binding in bindings.Values)
                foreach (var profile in binding.GetProfiles<EquipmentBattleResourceProfileDefinition>())
                {
                    var key = new BattleEquipmentResourceKey(unit.unit_id, profile.GearSetId, profile.PoolId);
                    bool active = SourceActive(unit, binding);
                    if (!state.TryGetEquipmentResource(key, out var pool))
                    {
                        if (!active) continue;
                        pool = state.GetOrCreateEquipmentResource(key);
                        pool.Initialize(profile.InitialAmount, profile.Capacity, battleStart);
                    }
                    bool hadForm = pool.FormEndsAtTu > 0;
                    pool.Advance(now, active, unit.IsAlive(), active && unit.HasEffectiveTrait(profile.FormRequiredTraitId), profile);
                    if (hadForm && pool.FormEndsAtTu == 0 && profile.FormStatusId != "") unit.RemoveStatusEffect(profile.FormStatusId);
                }
    }

    internal static BattleTemporaryHitPointSourceIdentity TemporaryHpIdentity(BattleUnitState unit,
        EquipmentBattleResourceProfileDefinition profile, EquipmentBattleResourceActionDefinition action) =>
        new(unit.unit_id, "", $"battle_resource:{profile.GearSetId}:{profile.PoolId}:{action.GrantedActionId}");

    internal static string TargetBlock(BattleState state, BattleGridService grid, BattleUnitState unit,
        BattleUnitState target, BattleEquipmentResourceActionView view)
    {
        if (view == null || view.Action.Kind != EquipmentBattleResourceActionKind.TemporaryHitPoints) return "";
        string actionLabel = !string.IsNullOrWhiteSpace(view.Profile?.DisplayName)
            ? $"{view.Profile.DisplayName.Trim()}防护"
            : "防护动作";
        target ??= unit;
        if (target?.IsAlive() != true || !BattleTargetTeamRules.IsUnitValidForFilter(unit, target, "ally")
            || BattleGridDistanceService.GetDistanceBetweenUnits(unit, target) > view.GuardRange
            || view.GuardRange == 0 && target.unit_id != unit.unit_id)
            return $"{actionLabel}只能用于当前档位允许的范围内存活友方。";
        if (target != unit && (grid == null || !BattleObservationRules.IsKnown(state, grid, unit, target)
            || BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, unit, target.GetAnchorCoord()).Count == 0))
            return $"无法观察目标或{actionLabel}作用线被阻挡。";
        int now = state.timeline?.current_tu ?? 0;
        return BattleTemporaryHitPointService.CanImprove(target, view.GuardAmount, now + view.Action.DurationTu,
            TemporaryHpIdentity(unit, view.Profile, view.Action), now) ? "" : $"{actionLabel}无法改善当前临时生命。";
    }

    internal static int ArmorClassBonus(BattleState state, BattleUnitState unit) => ActiveForms(state, unit).Select(p => p.FormArmorClassBonus).DefaultIfEmpty().Max();
    internal static int AttackBonus(BattleState state, BattleUnitState unit) => ActiveForms(state, unit).Select(p => p.FormAttackBonus).DefaultIfEmpty().Max();
    internal static bool IsStatusImmune(BattleState state, BattleUnitState unit, StringName statusId) =>
        statusId != "" && ActiveForms(state, unit).Any(p => p.FormStatusImmunityId == statusId);
    private static IEnumerable<EquipmentBattleResourceProfileDefinition> ActiveForms(BattleState state, BattleUnitState unit)
    {
        if (state?.EquipmentResourceBindings == null || unit == null) yield break;
        int now = state.timeline?.current_tu ?? 0;
        foreach (var binding in state.EquipmentResourceBindings.Values)
            if (binding.GetProfiles<EquipmentBattleResourceProfileDefinition>().Count > 0 && SourceActive(unit, binding))
                foreach (var profile in binding.GetProfiles<EquipmentBattleResourceProfileDefinition>())
                    if (unit.HasEffectiveTrait(profile.FormRequiredTraitId)
                        && state.TryGetEquipmentResource(new(unit.unit_id, profile.GearSetId, profile.PoolId), out var pool)
                        && pool.IsFormActive(now)) yield return profile;
    }
}
