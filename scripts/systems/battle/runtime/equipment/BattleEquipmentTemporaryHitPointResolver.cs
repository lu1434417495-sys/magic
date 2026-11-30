using System;
using System.Collections.Generic;
using Godot;
using BindingCapability = BattleEquipmentAbilityRuntimeService.BindingCapability;
using ActiveEquipmentAbilityBinding = BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding;

internal sealed class BattleEquipmentTemporaryHitPointResolver
{
    private const string EquipmentTemporaryHpSourcePrefix = "equipment_temporary_hp::";
    private readonly BattleEquipmentAbilityRuntimeService.ActiveBindingQuery _collectActiveBindings;
    private sealed record TemporaryHpTarget(StringName UnitId, int Amount);
    private sealed record TemporaryHpCandidate(BattleUnitState Holder, ActiveEquipmentAbilityBinding Active,
        EquipmentTemporaryHitPointDefinition Profile, IReadOnlyList<TemporaryHpTarget> Targets, int ExpiresTu);

    internal BattleEquipmentTemporaryHitPointResolver(
        BattleEquipmentAbilityRuntimeService.ActiveBindingQuery collectActiveBindings
    ) => _collectActiveBindings = collectActiveBindings;

    internal bool ResolveDamageThreshold(BattleEquipmentAbilityDamageAppliedContext context)
    {
        if (context == null || context.HpDamage <= 0) return false;
        BattleState state = context.BattleState;
        BattleUnitState hurt = context.SourceUnit;
        if (state == null || hurt?.IsAlive() != true || context.TargetUnit == null
            || (context.IsPreview && !context.IsBranchLocalProjection)
            || !BattleTargetTeamRules.IsUnitValidForFilter(hurt, context.TargetUnit, BattleTypedNames.TargetFilterEnemy)) return false;

        int maxHp = MaxHp(hurt);
        var groups = new SortedDictionary<string, TemporaryHpCandidate>(StringComparer.Ordinal);
        foreach (BattleUnitState holder in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (holder?.IsAlive() != true
                || !BattleTargetTeamRules.IsUnitValidForFilter(holder, hurt, BattleTypedNames.TargetFilterAlly)) continue;
            IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings =
                _collectActiveBindings(holder, BindingCapability.TemporaryHp);
            foreach (var active in activeBindings)
            foreach (var profile in active.Binding.GetProfiles<EquipmentTemporaryHitPointDefinition>())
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

    internal bool ResolveGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        if (context?.BattleState == null || context.SourceUnit?.IsAlive() != true
            || (context.IsPreview && !context.IsDetachedPreview)
            || !context.BattleState.TryGetUnitTyped(context.SourceUnit.unit_id, out BattleUnitState ownedSource)
            || !ReferenceEquals(ownedSource, context.SourceUnit)) return false;
        bool changed = false;
        foreach (var active in _collectActiveBindings(context.SourceUnit, BindingCapability.TemporaryHp))
        {
            if (active.Binding.BindingId != context.BindingId) continue;
            foreach (var profile in active.Binding.GetProfiles<EquipmentTemporaryHitPointDefinition>())
            {
                if (profile.Trigger != EquipmentTemporaryHitPointTriggerKind.GrantedAction
                    || profile.GrantedActionId != context.GrantedActionId) continue;
                int expires = checked(context.BattleState.timeline.current_tu + profile.DurationTu);
                var targets = SelectTemporaryHpTargets(context.BattleState, context.SourceUnit, active, profile,
                    expires, profile.GrantedSelectedTarget ? context.TargetUnit : null);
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

    internal bool ResolveFatalIntercept(
        ActiveEquipmentAbilityBinding active,
        EquipmentFatalInterceptDefinition intercept,
        BattleFatalInterceptContext context
    )
    {
        if (active.Binding == null || intercept == null
            || context?.TargetUnit?.IsAlive() != true || context.BattleState == null)
            return false;
        bool changed = false;
        foreach (EquipmentTemporaryHitPointDefinition profile in active.Binding.GetProfiles<EquipmentTemporaryHitPointDefinition>())
        {
            if (profile.Trigger != EquipmentTemporaryHitPointTriggerKind.FatalIntercept
                || profile.FatalInterceptId != intercept.InterceptId)
                continue;
            int expires = checked(context.BattleState.timeline.current_tu + profile.DurationTu);
            int amount = ResolveTemporaryHitPointAmount(context.TargetUnit, profile);
            var targets = new List<TemporaryHpTarget>();
            BattleTemporaryHitPointSourceIdentity identity = TemporaryHpIdentity(
                context.TargetUnit,
                active,
                profile
            );
            if (BattleTemporaryHitPointService.CanImprove(
                context.TargetUnit,
                amount,
                expires,
                identity,
                context.BattleState.timeline.current_tu
            ))
                targets.Add(new TemporaryHpTarget(context.TargetUnit.unit_id, amount));
            changed |= GrantTemporaryHpTargets(
                new TemporaryHpCandidate(context.TargetUnit, active, profile, targets, expires),
                context.BattleState,
                context.Batch
            );
        }
        return changed;
    }

    internal IReadOnlyList<BattleEquipmentAbilityActionPreviewResult>
        PreviewFatalIntercept(
            ActiveEquipmentAbilityBinding active,
            EquipmentFatalInterceptDefinition intercept,
            BattleFatalInterceptContext context,
            int triggerProbabilityBasisPoints,
            bool applyToBranchState
        )
    {
        var results = new List<BattleEquipmentAbilityActionPreviewResult>();
        if (active.Binding == null || intercept == null
            || context?.TargetUnit == null || context.BattleState == null)
            return results.AsReadOnly();
        foreach (EquipmentTemporaryHitPointDefinition profile in active.Binding.GetProfiles<EquipmentTemporaryHitPointDefinition>())
        {
            if (profile.Trigger != EquipmentTemporaryHitPointTriggerKind.FatalIntercept
                || profile.FatalInterceptId != intercept.InterceptId)
                continue;
            int expires = checked(context.BattleState.timeline.current_tu + profile.DurationTu);
            int amount = ResolveTemporaryHitPointAmount(context.TargetUnit, profile);
            int previous = BattleTemporaryHitPointService.Read(
                context.TargetUnit,
                context.BattleState.timeline.current_tu
            ).Remaining;
            BattleTemporaryHitPointSourceIdentity identity = TemporaryHpIdentity(
                context.TargetUnit,
                active,
                profile
            );
            bool canImprove = BattleTemporaryHitPointService.CanImprove(
                context.TargetUnit,
                amount,
                expires,
                identity,
                context.BattleState.timeline.current_tu
            );
            bool applied = false;
            if (applyToBranchState && canImprove)
            {
                applied = BattleTemporaryHitPointService.Grant(
                    context.TargetUnit,
                    amount,
                    expires,
                    identity,
                    context.BattleState.timeline.current_tu
                );
            }
            int projected = applyToBranchState
                ? BattleTemporaryHitPointService.Read(
                    context.TargetUnit,
                    context.BattleState.timeline.current_tu
                ).Remaining
                : canImprove ? amount : previous;
            results.Add(new BattleEquipmentAbilityActionPreviewResult
            {
                BindingId = active.Binding.BindingId,
                ActionId = profile.ProfileId,
                ActionKind = "temporary_hit_points",
                TriggerProbabilityBasisPoints = Math.Clamp(triggerProbabilityBasisPoints, 0, 10000),
                Guaranteed = triggerProbabilityBasisPoints >= 10000,
                Applied = applyToBranchState ? applied : canImprove,
                Conditional = triggerProbabilityBasisPoints > 0
                    && triggerProbabilityBasisPoints < 10000,
                Supported = true,
                TemporaryHitPointGrants = new[]
                {
                    new BattleTemporaryHitPointGrantPreviewResult(
                        context.TargetUnit.unit_id,
                        previous,
                        amount,
                        projected,
                        expires
                    ),
                },
            });
        }
        return results.AsReadOnly();
    }

    private static int ResolveTemporaryHitPointAmount(
        BattleUnitState target,
        EquipmentTemporaryHitPointDefinition profile
    )
    {
        int attribute = Math.Clamp(
            target?.attribute_snapshot?.GetValue(profile.AttributeModifierId) ?? 0,
            0,
            profile.AttributeMaximum
        );
        return (int)Math.Clamp(
            (long)MaxHp(target) * profile.TargetMaxHpPercent / 100
                + (long)attribute * profile.AttributeMultiplier,
            profile.Minimum,
            profile.Maximum
        );
    }

    private static IReadOnlyList<TemporaryHpTarget> SelectTemporaryHpTargets(BattleState state,
        BattleUnitState holder, ActiveEquipmentAbilityBinding active, EquipmentTemporaryHitPointDefinition profile,
        int expires, BattleUnitState preferred)
    {
        var result = new List<TemporaryHpTarget>();
        var identity = TemporaryHpIdentity(holder, active, profile);
        int attribute = Math.Clamp(holder.attribute_snapshot?.GetValue(profile.AttributeModifierId) ?? 0,
            0, profile.AttributeMaximum);
        foreach (BattleUnitState target in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (profile.GrantedSelectedTarget && target?.unit_id != preferred?.unit_id) continue;
            if (target?.IsAlive() != true || !BattleTargetTeamRules.IsUnitValidForFilter(holder, target, BattleTypedNames.TargetFilterAlly)
                || BattleGridDistanceService.GetDistanceBetweenUnits(holder, target) > profile.Radius) continue;
            int amount = (int)Math.Clamp((long)MaxHp(target) * profile.TargetMaxHpPercent / 100
                + (long)attribute * profile.AttributeMultiplier, profile.Minimum, profile.Maximum);
            if (profile.IncludeSourceFirst
                || BattleTemporaryHitPointService.CanImprove(target, amount, expires, identity, state.timeline.current_tu))
                result.Add(new(target.unit_id, amount));
        }
        result.Sort((a,b) =>
        {
            if (profile.IncludeSourceFirst)
            {
                if (a.UnitId == holder.unit_id && b.UnitId != holder.unit_id) return -1;
                if (b.UnitId == holder.unit_id && a.UnitId != holder.unit_id) return 1;
            }
            if (a.UnitId == preferred?.unit_id && b.UnitId != preferred?.unit_id) return -1;
            if (b.UnitId == preferred?.unit_id && a.UnitId != preferred?.unit_id) return 1;
            state.TryResolveUnitReadOnly(a.UnitId, out BattleUnitState leftUnit);
            state.TryResolveUnitReadOnly(b.UnitId, out BattleUnitState rightUnit);
            long left = (long)leftUnit.GetCurrentHp() * MaxHp(rightUnit);
            long right = (long)rightUnit.GetCurrentHp() * MaxHp(leftUnit);
            int c = left.CompareTo(right);
            return c != 0 ? c : string.CompareOrdinal(a.UnitId.ToString(), b.UnitId.ToString());
        });
        if (result.Count > profile.MaxTargets) result.RemoveRange(profile.MaxTargets, result.Count - profile.MaxTargets);
        if (profile.IncludeSourceFirst)
            result.RemoveAll(target => !(
                state.TryResolveUnitReadOnly(target.UnitId, out BattleUnitState targetUnit)
                && BattleTemporaryHitPointService.CanImprove(
                    targetUnit, target.Amount, expires, identity, state.timeline.current_tu)
            ));
        return result.AsReadOnly();
    }

    private static int MaxHp(BattleUnitState unit) => Math.Max(1, unit.attribute_snapshot?.GetValue("hp_max") ?? 1);
    private static BattleTemporaryHitPointSourceIdentity TemporaryHpIdentity(BattleUnitState holder,
        ActiveEquipmentAbilityBinding active, EquipmentTemporaryHitPointDefinition profile)
        => new(holder.unit_id, active.Source.SourceEquipmentInstanceId,
            profile.SourceBound ? new StringName($"{EquipmentTemporaryHpSourcePrefix}{active.Binding.BindingId}::{profile.ProfileId}") : profile.ProfileId);

    internal IReadOnlyList<StringName> PruneInactiveSources(BattleState state)
    {
        var changed = new List<StringName>();
        if (state == null) return changed;
        var activeIdentities = new HashSet<BattleTemporaryHitPointSourceIdentity>();
        foreach (var holder in state.GetUnitsTyped())
        {
            if (holder?.IsAlive() != true) continue;
            foreach (var active in _collectActiveBindings(holder, BindingCapability.TemporaryHp))
                foreach (var profile in active.Binding.GetProfiles<EquipmentTemporaryHitPointDefinition>())
                    if (profile.SourceBound)
                        activeIdentities.Add(TemporaryHpIdentity(holder, active, profile));
        }
        foreach (var target in state.GetUnitsTyped())
        {
            var source = target.GetTemporaryHitPointStateRawTyped().SourceIdentity;
            if (!(source.SourceAbilityId?.ToString() ?? "").StartsWith(EquipmentTemporaryHpSourcePrefix, StringComparison.Ordinal)
                || activeIdentities.Contains(source)) continue;
            // The pool may have been replaced by a spell or another equipment source;
            // only the exact surviving equipment-profile identity participates here.
            BattleTemporaryHitPointService.Clear(target);
            changed.Add(target.unit_id);
        }
        return changed.AsReadOnly();
    }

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
            BattleUnitState targetUnit = state.GetUnitForWrite(target.UnitId);
            if (targetUnit == null) continue;
            int previousAmount = BattleTemporaryHitPointService.Read(
                targetUnit,
                state.timeline.current_tu
            ).Remaining;
            if (!BattleTemporaryHitPointService.Grant(targetUnit, target.Amount, candidate.ExpiresTu,
                TemporaryHpIdentity(candidate.Holder, candidate.Active, candidate.Profile), state.timeline.current_tu)) continue;
            changed = true;
            previews?.Add(new BattleTemporaryHitPointGrantPreviewResult(
                targetUnit.unit_id,
                previousAmount,
                target.Amount,
                BattleTemporaryHitPointService.Read(targetUnit, state.timeline.current_tu).Remaining,
                candidate.ExpiresTu
            ));
            batch?.AddChangedUnitId(targetUnit.unit_id);
            batch?.AddLogLine($"{targetUnit.unit_id} 获得 {target.Amount} 点临时生命（{candidate.Profile.DurationTu} TU）。");
        }
        return changed;
    }

    private static bool TemporaryHpUsageAvailable(BattleUnitState holder, ActiveEquipmentAbilityBinding active,
        EquipmentTemporaryHitPointDefinition profile, BattleState state)
        => profile.PerBattleScopeId?.IsEmpty == false
            ? holder.GetPerBattleChargeTyped(TemporaryHpScopeKey(profile), profile.MaxUses) > 0
            : EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(holder, active.Source.SourceEquipmentInstanceId,
                profile.UsageKey, profile.UsagePeriod, profile.MaxUses, state.GetEnvironmentSnapshot().WorldStep);

    private static bool CommitTemporaryHpUsage(TemporaryHpCandidate candidate, BattleState state)
    {
        var p = candidate.Profile;
        if (p.PerBattleScopeId?.IsEmpty != false && p.UsagePeriod == EquipmentAbilityUsagePeriodKind.None)
            return p.MaxUses == 0;
        if (!state.TryResolveUnitReadOnly(candidate.Holder.unit_id, out BattleUnitState holder)
            || !TemporaryHpUsageAvailable(holder, candidate.Active, p, state))
            return false;
        holder = state.GetUnitForWrite(candidate.Holder.unit_id);
        if (holder == null) return false;
        if (p.PerBattleScopeId?.IsEmpty != false)
            return EquipmentAbilityUsageRuntime.TryCommitPeriodUse(holder,
                candidate.Active.Source.SourceEquipmentInstanceId, p.UsageKey, p.UsagePeriod, p.MaxUses,
                state.GetEnvironmentSnapshot().WorldStep);
        StringName key = TemporaryHpScopeKey(p);
        holder.SetPerBattleChargeTyped(key, holder.GetPerBattleChargeTyped(key, p.MaxUses) - 1);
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
