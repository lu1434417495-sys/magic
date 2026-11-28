using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleHuntProfileSource(StringName BindingId, string SourceKey,
    EquipmentHuntProfileDefinition Profile);

internal sealed record BattleHuntSegmentSource(BattleHuntProfileSource Source, bool Specialized,
    int CharacterLevel, int PerceptionModifier);
internal sealed record BattleHuntSegmentPlan(StringName SourceUnitId, StringName TargetUnitId,
    IReadOnlyList<BattleHuntSegmentSource> Sources);

/// <summary>Pure hunt queries; writes occur only at successful command and lifecycle boundaries.</summary>
internal static partial class BattleEquipmentHuntRules
{
    internal static BattleHuntSegmentPlan CaptureSegment(BattleState state, BattleUnitState owner,
        BattleUnitState target, BattleAttackActionContext action, BattleDamageOriginKind origin)
    {
        var sources = new List<BattleHuntSegmentSource>();
        if (IsQualifiedWeaponSegment(owner, target, action, action?.DeliveryKind ?? BattleAttackDeliveryKind.Unknown, origin))
            foreach (var source in GetActiveProfiles(state, owner))
                if (GetActiveMark(state, owner, source.Profile.LogicalGroupId)?.TargetUnitId == target.unit_id
                    && MeetsProgress(state, owner, action, source.Profile))
                    sources.Add(new(source, Specialized(source.Profile, target), action.RootDamageState.AcceptedCharacterLevels.GetValueOrDefault(owner.unit_id, Math.Clamp(owner.CharacterLevel, 1, 20)),
                        Math.Max(new BattleUnitReadView(owner).GetAttributeValue("perception_modifier", 0), 0)));
        return new(owner?.unit_id ?? "", target?.unit_id ?? "", sources.AsReadOnly());
    }
    internal static void ProjectBindings(BattleUnitState unit,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> index)
    {
        if (unit == null) return;
        var bindings = new List<EquipmentAbilityBindingDefinition>();
        if (index != null)
            foreach (var b in index.Values) if (b?.GetProfiles<EquipmentHuntProfileDefinition>().Count > 0) bindings.Add(b);
        unit.EquipmentTemporalState.HuntBindings = bindings.AsReadOnly();
    }

    internal static IReadOnlyList<BattleHuntProfileSource> GetActiveProfiles(BattleState state, BattleUnitState owner)
    {
        if (owner?.IsAlive() != true || owner.EquipmentTemporalState.HuntBindings.Count == 0)
            return Array.Empty<BattleHuntProfileSource>();
        var result = new List<BattleHuntProfileSource>();
        foreach (var b in owner.EquipmentTemporalState.HuntBindings)
        {
            bool traits = true;
            foreach (var id in b.RequiredEffectiveTraitIds) traits &= owner.HasEffectiveTrait(id);
            foreach (var id in b.ExcludedEffectiveTraitIds) traits &= !owner.HasEffectiveTrait(id);
            if (!traits) continue;
            string key = "";
            foreach (var source in owner.GetEquipmentAbilitySourcesReadViewTyped())
                if (source?.AbilityIds != null)
                    foreach (var id in source.AbilityIds)
                        if (id == b.BindingId) { key = source.EffectiveInstanceKey.ToString(); break; }
            if (b.ActivationStatusId != "")
            {
                var status = owner.GetStatusEffect(b.ActivationStatusId);
                if (status == null || status.stacks <= 0 || status.duration == 0) continue;
                key = "";
                foreach (var bound in owner.EquipmentTemporalState.BoundStatuses.Values)
                    if (bound.StatusId == b.ActivationStatusId && bound.ExpiresAtTu > BattleObservationRules.Now(state))
                    {
                        foreach (var source in owner.GetEquipmentAbilitySourcesReadViewTyped())
                            if (source?.EffectiveInstanceKey.ToString() == bound.EffectiveKey
                                && source.AbilityIds != null)
                                foreach (var id in source.AbilityIds)
                                    if (id == bound.BindingId) key = bound.EffectiveKey;
                    }
            }
            if (key == "") continue;
            foreach (var profile in b.GetProfiles<EquipmentHuntProfileDefinition>()) result.Add(new(b.BindingId, key, profile));
        }
        return result.AsReadOnly();
    }

    internal static BattleEquipmentTargetMarkState GetActiveMark(BattleState state, BattleUnitState owner, string logicalGroupId)
    {
        if (state == null || owner?.IsAlive() != true) return null;
        foreach (var mark in state.GetEquipmentTargetMarksTyped())
            if (mark.SourceUnitId == owner.unit_id && mark.LogicalGroupId == logicalGroupId
                && mark.ExpiresAtTu > BattleObservationRules.Now(state)
                && state.TryResolveUnitReadOnly(mark.TargetUnitId, out BattleUnitState target)
                && target?.IsAlive() == true) return mark;
        return null;
    }

    internal static EquipmentHuntProfileDefinition FindDesignateProfile(BattleState state, BattleUnitState owner, StringName skillId)
    {
        foreach (var source in GetActiveProfiles(state, owner))
            if (source.Profile.DesignateSkillId == skillId.ToString()) return source.Profile;
        return null;
    }

    internal static bool IsValidPrey(BattleState state, BattleGridService grid, BattleUnitState owner, BattleUnitState target, int range)
        => owner?.IsAlive() == true && target?.IsAlive() == true && owner.faction_id != target.faction_id
            && owner.faction_id != "" && target.faction_id != ""
            && BattleGridDistanceService.GetDistanceBetweenUnits(owner, target) <= range
            && BattleObservationRules.CanTarget(state, grid, owner, target)
            && BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, new BattleUnitReadView(owner), new BattleUnitReadView(target)).Count > 0;

    internal static bool CanDesignate(BattleState state, BattleGridService grid, BattleUnitState owner,
        BattleUnitState target, EquipmentHuntProfileDefinition profile)
    {
        if (profile == null || !IsValidPrey(state, grid, owner, target, profile.DesignateRange)) return false;
        if (profile.RequirePersonalObservation)
        {
            if (!BattleObservationRules.CanPersonallyObserve(state, grid, owner, target)) return false;
            bool unblocked = false;
            foreach (var ray in BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, owner, target))
                if (!BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(state, grid,
                    ray.SourceCell, ray.TargetCell, Array.Empty<StringName>())) { unblocked = true; break; }
            if (!unblocked) return false;
        }
        if (profile.RetargetPolicy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry)
        {
            if (GetActiveMark(state, owner, profile.LogicalGroupId) != null) return false;
            if (state?.PhaseKind != BattlePhaseKind.UnitActing || state.active_unit_id != owner.unit_id
                || owner.IsTurnCastingExhaustedTyped() || BattleStatusSemanticTable.HasSkipTurnControl(owner)
                ) return false;
            // An existing ticket must be usable; a blocked ticket cannot become a fresh designation.
            if (owner.EquipmentTemporalState.RetargetTokens.ContainsKey(profile.LogicalGroupId)
                && !BattleEquipmentRetargetRules.CanUse(state, owner, profile.LogicalGroupId)) return false;
        }
        return true;
    }

    internal static int DesignationExpiresAtTu(BattleState state, BattleUnitState owner,
        EquipmentHuntProfileDefinition profile)
    {
        if (BattleEquipmentRetargetRules.CanUse(state, owner, profile.LogicalGroupId)
            && owner.EquipmentTemporalState.RetargetTokens.TryGetValue(profile.LogicalGroupId, out var token)
            && token.Policy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry)
            return token.OriginalMarkExpiresAtTu;
        int duration = profile.MarkDurationTu;
        foreach (var source in GetActiveProfiles(state, owner))
            if (source.Profile.LogicalGroupId == profile.LogicalGroupId)
                duration = Math.Max(duration, source.Profile.MarkDurationTu);
        return checked(BattleObservationRules.Now(state) + duration);
    }

    internal static bool TryDesignate(BattleState state, BattleGridService grid, BattleUnitState owner,
        BattleUnitState target, StringName skillId, out string groupId)
    {
        groupId = "";
        var profile = FindDesignateProfile(state, owner, skillId);
        if (!CanDesignate(state, grid, owner, target, profile)) return false;
        groupId = profile.LogicalGroupId;
        bool free = BattleEquipmentRetargetRules.CanUse(state, owner, groupId);
        bool changed = state.SetEquipmentTargetMark(new BattleEquipmentTargetMarkState
        {
            SourceUnitId = owner.unit_id, TargetUnitId = target.unit_id,
            BindingId = profile.MarkBindingId, StateKey = profile.MarkStateKey,
            LogicalGroupId = groupId, ExpiresAtTu = DesignationExpiresAtTu(state, owner, profile),
            Stacks = 1, RemoveOnSourceMissing = true,
        }, true, out _);
        if (changed)
        {
            ReconcileProgress(state);
            BattleEquipmentRetargetRules.OnDesignated(owner, groupId, free);
        }
        return changed;
    }

    internal static void ReconcileMarks(BattleState state)
    {
        if (state == null) return;
        foreach (var mark in state.GetEquipmentTargetMarksTyped())
        {
            if (mark.LogicalGroupId == "") continue;
            var owner = state.GetUnit(mark.SourceUnitId);
            bool active = false;
            foreach (var p in GetActiveProfiles(state, owner))
                if (p.Profile.LogicalGroupId == mark.LogicalGroupId && p.Profile.DesignateSkillId != "") active = true;
            // Death removal remains at the final death boundary, which first captures continuation eligibility.
            if (active && mark.ExpiresAtTu > BattleObservationRules.Now(state)) continue;
            state.RemoveEquipmentTargetMark(mark.SourceUnitId, mark.SourceEquipmentInstanceId, mark.BindingId, mark.StateKey);
        }
    }

    internal static void ExtendMarkForActiveForm(BattleState state, BattleUnitState owner)
    {
        foreach (var p in GetActiveProfiles(state, owner))
        {
            if (p.Profile.FormStatusId == "") continue;
            var mark = GetActiveMark(state, owner, p.Profile.LogicalGroupId);
            if (mark == null) continue;
            foreach (var bound in owner.EquipmentTemporalState.BoundStatuses.Values)
                if (bound.StatusId == p.Profile.FormStatusId && bound.EffectiveKey == p.SourceKey
                    && bound.ExpiresAtTu > BattleObservationRules.Now(state))
                    state.SetEquipmentTargetMark(mark.WithExpiresAtTu(Math.Max(mark.ExpiresAtTu,
                        bound.ExpiresAtTu)), true, out _);
        }
    }

    internal static bool IsQualifiedWeaponSegment(BattleUnitState owner, BattleUnitState target,
        BattleAttackActionContext action, BattleAttackDeliveryKind delivery, BattleDamageOriginKind origin)
        => owner?.IsAlive() == true && owner.SummonState?.IsSummoned != true && target != null && owner.unit_id != target.unit_id
            && owner.faction_id != "" && target.faction_id != "" && owner.faction_id != target.faction_id
            && action?.Origin?.OriginKind == "player_command" && action.SegmentRole == BattleAttackSegmentRole.Primary
            && origin == BattleDamageOriginKind.MainDirectEffect
            && delivery is BattleAttackDeliveryKind.MeleeWeapon or BattleAttackDeliveryKind.RangedWeapon
            && owner.GetWeaponProjectionReadViewTyped().Values.ProfileKind is var kind
            && (kind == "equipped" || kind == "natural");

    private static bool Specialized(EquipmentHuntProfileDefinition p, BattleUnitState target)
        => p.SpecializedCreatureTag != "" && target.HasCreatureTypeTag(p.SpecializedCreatureTag);

    internal static void CollectBonusDamage(BattleEquipmentAbilityDirectDamageContext context,
        List<BattleEquipmentAbilityBonusDamageDiceResult> result)
    {
        if (context == null || !context.IsMainDirectEffect
            || (context.HasAttackCheck ? !context.AttackSucceeded : !context.IsPreview)
            || !IsQualifiedWeaponSegment(context.SourceUnit, context.TargetUnit, context.AttackAction,
                context.DeliveryKind, context.DamageOriginKind)) return;
        var plan = context.HuntPlan ?? CaptureSegment(context.BattleState, context.SourceUnit, context.TargetUnit, context.AttackAction, context.DamageOriginKind);
        foreach (var frozen in plan.Sources)
        {
            var source = frozen.Source;
            var p = source.Profile;
            var rootPlan = RootPlan(context.AttackAction, context.SourceUnit, p.LogicalGroupId);
            if (p.BonusDiceCount <= 0 || p.BonusOncePerRoot && !context.IncludesWeaponDamage || p.BonusOncePerRoot && (rootPlan == null || rootPlan.BaseBonusConsumed)
                || !MeetsProgress(context.BattleState, context.SourceUnit, context.AttackAction, p)) continue;
            int level = frozen.CharacterLevel;
            int dice = level >= 17 ? p.DiceCountLevel17 : level >= 11 ? p.DiceCountLevel11 : p.BonusDiceCount;
            if (dice <= 0) dice = p.BonusDiceCount;
            if (frozen.Specialized) dice += p.SpecializedBonusDiceCount;
            BattleEquipmentAbilityBonusDamageReplacementRules.AddCandidateBundle(result, new[] { new BattleEquipmentAbilityBonusDamageDiceResult
            {
                SourceKey = source.SourceKey, BindingId = source.BindingId, ActionId = p.ProfileId,
                ReplacementGroupId = p.BonusReplacementGroup, ReplacementPriority = p.BonusPriority,
                DamageSourceGroup = p.LogicalGroupId, DiceCount = dice, DiceSides = p.BonusDiceSides,
                FlatBonus = p.AddPerceptionModifier ? frozen.PerceptionModifier : 0,
                DamageType = p.BonusDamageType,
            }});
        }
        AddCaptureDamage(context, result);
    }

    internal static string AttackGroup(EquipmentHuntProfileDefinition p) => p.AttackReplacementGroup != "" ? p.AttackReplacementGroup : p.LogicalGroupId;

    internal static int AttackBonus(BattleState state, BattleGridService grid, BattleUnitState owner,
        BattleUnitState target, BattleAttackActionContext action, BattleAttackDeliveryKind delivery, string replacementGroup = null, bool firstWeaponStage = true)
    {
        if (owner?.IsAlive() != true || owner.SummonState?.IsSummoned == true || target == null
            || owner.faction_id == "" || target.faction_id == "" || owner.faction_id == target.faction_id
            || action?.Origin?.OriginKind != "player_command" || action.SegmentRole != BattleAttackSegmentRole.Primary) return 0;
        bool qualifiedWeapon = IsQualifiedWeaponSegment(owner, target, action, delivery, BattleDamageOriginKind.MainDirectEffect);
        int bonus = 0;
        foreach (var source in GetActiveProfiles(state, owner))
        {
            var p = source.Profile;
            if (replacementGroup != null && AttackGroup(p) != replacementGroup) continue;
            if (qualifiedWeapon && GetActiveMark(state, owner, p.LogicalGroupId)?.TargetUnitId == target.unit_id
                && MeetsProgress(state, owner, action, p))
                bonus = Math.Max(bonus, Specialized(p, target) ? Math.Max(p.AttackBonus, p.SpecializedAttackBonus) : p.AttackBonus);
            if (p.LowestVisibleHpAttackBonus > 0 && BattleGridDistanceService.GetDistanceBetweenUnits(owner, target) <= p.AuraRadius && BattleObservationRules.CanTarget(state, grid, owner, target))
            {
                bool lowest = true;
                foreach (var enemy in state.Units())
                    if (enemy.IsAlive() && enemy.faction_id != owner.faction_id && enemy.GetCurrentHp() < target.GetCurrentHp()
                        && BattleGridDistanceService.GetDistanceBetweenUnits(owner, enemy) <= p.AuraRadius
                        && BattleObservationRules.CanTarget(state, grid, owner, enemy)) { lowest = false; break; }
                if (lowest) bonus = Math.Max(bonus, p.LowestVisibleHpAttackBonus);
            }
        }
        if (qualifiedWeapon)
            foreach (var source in GetActiveProfiles(state, owner))
                if (firstWeaponStage && CaptureAttackCandidate(state, owner, target, action, source.Profile)) bonus = Math.Max(bonus, source.Profile.CaptureAttackBonus);
        foreach (var ally in state.Units())
        {
            if (!ally.IsAlive() || ally.faction_id != owner.faction_id) continue;
            foreach (var source in GetActiveProfiles(state, ally))
            {
                var p = source.Profile;
                if (replacementGroup != null && AttackGroup(p) != replacementGroup) continue;
                if (p.AlliedPreyAttackBonus > 0 && GetActiveMark(state, ally, p.LogicalGroupId)?.TargetUnitId == target.unit_id
                    && BattleObservationRules.CanTarget(state, grid, owner, target)
                    && BattleEquipmentDefenseRules.InReach(state, grid, ally, owner, p.AuraRadius))
                    bonus = Math.Max(bonus, p.AlliedPreyAttackBonus);
            }
        }
        return bonus;
    }

    internal static int ArmorClassBonus(BattleState state, BattleGridService grid, BattleUnitState owner, BattleUnitState attacker)
    {
        if (owner == null || attacker == null || !BattleObservationRules.CanTarget(state, grid, owner, attacker)) return 0;
        int bonus = 0;
        foreach (var source in GetActiveProfiles(state, owner))
            if (GetActiveMark(state, owner, source.Profile.LogicalGroupId)?.TargetUnitId == attacker.unit_id
                && GetProgress(state, owner, source.Profile.LogicalGroupId).Points >= source.Profile.RequiredProgress)
                bonus = Math.Max(bonus, source.Profile.ConditionalArmorClassBonus);
        return bonus;
    }

    internal static bool ApplyWound(BattleEquipmentAbilityDamageAppliedContext context)
    {
        if (context == null || context.IsPreview && !context.IsBranchLocalProjection || context.HpDamage <= 0
            || context.TargetUnit?.IsAlive() != true || context.HuntPlan == null
            || context.HuntPlan.TargetUnitId != context.TargetUnit.unit_id
            || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect) return false;
        bool changed = false;
        foreach (var frozen in context.HuntPlan?.Sources ?? Array.Empty<BattleHuntSegmentSource>())
        {
            var source = frozen.Source;
            var p = source.Profile;
            if (p.PeriodicHealingStatusId == "") continue;
            changed |= BattlePeriodicHealingSuppressionRules.Apply(context.TargetUnit, p.PeriodicHealingStatusId,
                context.SourceUnit.unit_id, source.SourceKey + ":" + source.BindingId,
                frozen.Specialized ? p.SpecializedPeriodicHealingMultiplierPercent : p.PeriodicHealingMultiplierPercent,
                BattleObservationRules.Now(context.BattleState), p.WoundDurationTu, p.PeriodicHealingDisplayName);
        }
        if (changed) context.Batch?.AddChangedUnitId(context.TargetUnit.unit_id);
        return changed;
    }
}
