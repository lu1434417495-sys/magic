using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    private sealed record TemporaryHpTarget(BattleUnitState Unit, int Amount);
    private sealed record TemporaryHpCandidate(BattleUnitState Holder, ActiveEquipmentAbilityBinding Active,
        EquipmentTemporaryHitPointDefinition Profile, IReadOnlyList<TemporaryHpTarget> Targets, int ExpiresTu);

    private bool ResolveThresholdTemporaryHitPoints(BattleEquipmentAbilityDamageAppliedContext context)
    {
        BattleState state = context?.BattleState;
        BattleUnitState hurt = context?.SourceUnit;
        if (state == null || hurt?.IsAlive() != true || context.TargetUnit == null || context.HpDamage <= 0
            || (context.IsPreview && !context.IsBranchLocalProjection)
            || !BattleTargetTeamRules.IsUnitValidForFilter(hurt, context.TargetUnit, "enemy")) return false;

        int maxHp = MaxHp(hurt);
        var groups = new SortedDictionary<string, TemporaryHpCandidate>(StringComparer.Ordinal);
        foreach (StringName id in state.GetUnitIdsTyped(sorted: true))
        {
            if (!state.TryGetUnitTyped(id, out BattleUnitState holder) || holder?.IsAlive() != true
                || !BattleTargetTeamRules.IsUnitValidForFilter(holder, hurt, "ally")) continue;
            foreach (var active in CollectActiveBindings(holder))
            foreach (var profile in active.Binding.TemporaryHitPoints)
            {
                if (profile.Trigger != EquipmentTemporaryHitPointTriggerKind.DamageThreshold
                    || (profile.TriggerSelfOnly && holder.unit_id != hurt.unit_id)
                    || BattleGridDistanceService.GetDistanceBetweenUnits(holder, hurt) > profile.Radius
                    || 100L * context.HpBefore < (long)profile.ThresholdPercent * maxHp
                    || 100L * hurt.GetCurrentHp() >= (long)profile.ThresholdPercent * maxHp
                    || !TemporaryHpUsageAvailable(holder, active, profile, state)) continue;
                int expires = checked(state.timeline.current_tu + profile.DurationTu);
                var targets = SelectTemporaryHpTargets(state, holder, active, profile, expires, hurt);
                if (targets.Count == 0) continue;
                var candidate = new TemporaryHpCandidate(holder, active, profile, targets, expires);
                string group = profile.ReplacementGroupId.ToString();
                if (!groups.TryGetValue(group, out var previous)
                    || profile.Priority > previous.Profile.Priority
                    || (profile.Priority == previous.Profile.Priority && CompareTemporaryHpSource(candidate, previous) < 0))
                    groups[group] = candidate;
            }
        }
        bool changed = false;
        foreach (var candidate in groups.Values)
        {
            // Commit before granting: synchronous nested damage cannot consume the same allowance twice.
            if (!CommitTemporaryHpUsage(candidate, state)) continue;
            changed |= GrantTemporaryHpTargets(candidate, state, context.Batch);
        }
        return changed;
    }

    private bool ResolveGrantedTemporaryHitPoints(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (context?.BattleState == null || context.SourceUnit?.IsAlive() != true
            || (context.IsPreview && !context.IsDetachedPreview)
            || !context.BattleState.TryGetUnitTyped(context.SourceUnit.unit_id, out BattleUnitState ownedSource)
            || !ReferenceEquals(ownedSource, context.SourceUnit)) return false;
        bool changed = false;
        foreach (var active in CollectActiveBindings(context.SourceUnit))
        {
            if (active.Binding.BindingId != context.BindingId) continue;
            foreach (var profile in active.Binding.TemporaryHitPoints)
            {
                if (profile.Trigger != EquipmentTemporaryHitPointTriggerKind.GrantedAction
                    || profile.GrantedActionId != context.GrantedActionId) continue;
                int expires = checked(context.BattleState.timeline.current_tu + profile.DurationTu);
                var targets = SelectTemporaryHpTargets(context.BattleState, context.SourceUnit, active, profile, expires, null);
                var previews = context.IsPreview
                    ? new List<BattleTemporaryHitPointGrantPreviewResult>()
                    : null;
                bool profileChanged = GrantTemporaryHpTargets(
                    new(context.SourceUnit, active, profile, targets, expires),
                    context.BattleState,
                    context.Batch,
                    previews
                );
                changed |= profileChanged;
                if (context.IsPreview && context.PreviewActionSink != null)
                {
                    context.PreviewActionSink(new BattleEquipmentAbilityActionPreviewResult
                    {
                        BindingId = active.Binding.BindingId,
                        ActionId = profile.ProfileId,
                        ActionKind = "temporary_hit_points",
                        TriggerSkillId = context.SkillId,
                        TriggerProbabilityBasisPoints = 10000,
                        Guaranteed = true,
                        Applied = profileChanged,
                        TemporaryHitPointGrants = previews.AsReadOnly(),
                    });
                }
            }
        }
        return changed;
    }

    private static IReadOnlyList<TemporaryHpTarget> SelectTemporaryHpTargets(BattleState state,
        BattleUnitState holder, ActiveEquipmentAbilityBinding active, EquipmentTemporaryHitPointDefinition profile,
        int expires, BattleUnitState preferred)
    {
        var result = new List<TemporaryHpTarget>();
        var identity = TemporaryHpIdentity(holder, active, profile);
        int attribute = Math.Clamp(holder.attribute_snapshot?.GetValue(profile.AttributeModifierId) ?? 0,
            0, profile.AttributeMaximum);
        foreach (BattleUnitState target in state.GetUnitsTyped())
        {
            if (target?.IsAlive() != true || !BattleTargetTeamRules.IsUnitValidForFilter(holder, target, "ally")
                || BattleGridDistanceService.GetDistanceBetweenUnits(holder, target) > profile.Radius) continue;
            int amount = (int)Math.Clamp((long)MaxHp(target) * profile.TargetMaxHpPercent / 100
                + (long)attribute * profile.AttributeMultiplier, profile.Minimum, profile.Maximum);
            if (BattleTemporaryHitPointService.CanImprove(target, amount, expires, identity, state.timeline.current_tu))
                result.Add(new(target, amount));
        }
        result.Sort((a,b) =>
        {
            if (a.Unit.unit_id == preferred?.unit_id && b.Unit.unit_id != preferred?.unit_id) return -1;
            if (b.Unit.unit_id == preferred?.unit_id && a.Unit.unit_id != preferred?.unit_id) return 1;
            long left = (long)a.Unit.GetCurrentHp() * MaxHp(b.Unit);
            long right = (long)b.Unit.GetCurrentHp() * MaxHp(a.Unit);
            int c = left.CompareTo(right);
            return c != 0 ? c : string.CompareOrdinal(a.Unit.unit_id.ToString(), b.Unit.unit_id.ToString());
        });
        if (result.Count > profile.MaxTargets) result.RemoveRange(profile.MaxTargets, result.Count - profile.MaxTargets);
        return result.AsReadOnly();
    }

    private static int MaxHp(BattleUnitState unit) => Math.Max(1, unit.attribute_snapshot?.GetValue("hp_max") ?? 1);
    private static BattleTemporaryHitPointSourceIdentity TemporaryHpIdentity(BattleUnitState holder,
        ActiveEquipmentAbilityBinding active, EquipmentTemporaryHitPointDefinition profile)
        => new(holder.unit_id, active.Source.SourceEquipmentInstanceId, profile.ProfileId);

    private static bool GrantTemporaryHpTargets(
        TemporaryHpCandidate candidate,
        BattleState state,
        BattleEventBatch batch,
        List<BattleTemporaryHitPointGrantPreviewResult> previews = null
    )
    {
        bool changed = false;
        foreach (var target in candidate.Targets)
        {
            int previousAmount = BattleTemporaryHitPointService.Read(
                target.Unit,
                state.timeline.current_tu
            ).Remaining;
            if (!BattleTemporaryHitPointService.Grant(target.Unit, target.Amount, candidate.ExpiresTu,
                TemporaryHpIdentity(candidate.Holder, candidate.Active, candidate.Profile), state.timeline.current_tu)) continue;
            changed = true;
            previews?.Add(new BattleTemporaryHitPointGrantPreviewResult(
                target.Unit.unit_id,
                previousAmount,
                target.Amount,
                BattleTemporaryHitPointService.Read(target.Unit, state.timeline.current_tu).Remaining,
                candidate.ExpiresTu
            ));
            batch?.AddChangedUnitId(target.Unit.unit_id);
            batch?.AddLogLine($"{target.Unit.unit_id} 获得 {target.Amount} 点临时生命（{candidate.Profile.DurationTu} TU）。");
        }
        return changed;
    }

    private static bool TemporaryHpUsageAvailable(BattleUnitState holder, ActiveEquipmentAbilityBinding active,
        EquipmentTemporaryHitPointDefinition profile, BattleState state)
        => profile.PerBattleScopeId != ""
            ? holder.GetPerBattleChargeTyped(TemporaryHpScopeKey(profile), profile.MaxUses) > 0
            : EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(holder, active.Source.SourceEquipmentInstanceId,
                profile.UsageKey, profile.UsagePeriod, profile.MaxUses, state.GetEnvironmentSnapshot().WorldStep);

    private static bool CommitTemporaryHpUsage(TemporaryHpCandidate candidate, BattleState state)
    {
        var p = candidate.Profile;
        if (!TemporaryHpUsageAvailable(candidate.Holder, candidate.Active, p, state)) return false;
        if (p.PerBattleScopeId == "")
            return EquipmentAbilityUsageRuntime.TryCommitPeriodUse(candidate.Holder,
                candidate.Active.Source.SourceEquipmentInstanceId, p.UsageKey, p.UsagePeriod, p.MaxUses,
                state.GetEnvironmentSnapshot().WorldStep);
        StringName key = TemporaryHpScopeKey(p);
        candidate.Holder.SetPerBattleChargeTyped(key, candidate.Holder.GetPerBattleChargeTyped(key, p.MaxUses) - 1);
        return true;
    }

    private static StringName TemporaryHpScopeKey(EquipmentTemporaryHitPointDefinition p)
        => $"equipment_scope::{p.PerBattleScopeId}::{p.UsageKey}";
    private static int CompareTemporaryHpSource(TemporaryHpCandidate a, TemporaryHpCandidate b)
    {
        int c = string.CompareOrdinal(a.Holder.unit_id.ToString(), b.Holder.unit_id.ToString());
        if (c != 0) return c;
        c = string.CompareOrdinal(a.Active.Binding.BindingId.ToString(), b.Active.Binding.BindingId.ToString());
        return c != 0 ? c : string.CompareOrdinal(a.Profile.ProfileId.ToString(), b.Profile.ProfileId.ToString());
    }
}
