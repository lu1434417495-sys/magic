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
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName AttrPerceptionModifier = "perception_modifier";
    private static readonly StringName OriginKindPlayerCommand = "player_command";
    private static readonly StringName WeaponProfileEquipped = "equipped";
    private static readonly StringName WeaponProfileNatural = "natural";

    internal static BattleHuntSegmentPlan CaptureSegment(BattleState state, BattleUnitState owner,
        BattleUnitState target, BattleAttackActionContext action, BattleDamageOriginKind origin)
    {
        List<BattleHuntSegmentSource> sources = null;
        if (state != null
            && state.GetEquipmentTargetMarksTyped().Count > 0
            && IsQualifiedWeaponSegment(owner, target, action, action?.DeliveryKind ?? BattleAttackDeliveryKind.Unknown, origin))
            foreach (var source in GetActiveProfiles(state, owner))
                if (GetActiveMark(state, owner, source.Profile.LogicalGroupId)?.TargetUnitId == target.unit_id
                    && MeetsProgress(state, owner, action, source.Profile))
                    (sources ??= new List<BattleHuntSegmentSource>()).Add(new(source, Specialized(source.Profile, target), action.RootDamageState.AcceptedCharacterLevels.GetValueOrDefault(owner.unit_id, Math.Clamp(owner.CharacterLevel, 1, 20)),
                        Math.Max(new BattleUnitReadView(owner).GetAttributeValue(AttrPerceptionModifier, 0), 0)));
        return new(owner?.unit_id ?? EmptyStringName, target?.unit_id ?? EmptyStringName,
            sources != null ? sources.AsReadOnly() : Array.Empty<BattleHuntSegmentSource>());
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

    private static bool CanHaveActiveHuntProfiles(BattleUnitState owner) =>
        owner?.IsAlive() == true
        && owner.EquipmentTemporalState.HuntBindings.Count > 0
        && owner.GetEquipmentAbilitySourcesReadViewTyped().Count > 0;

    private static bool TryResolveActiveBindingKey(
        BattleState state,
        BattleUnitState owner,
        EquipmentAbilityBindingDefinition b,
        bool resolveStringKey,
        out string key
    )
    {
        key = "";
        if (!PassesTraitGate(owner, b.RequiredEffectiveTraitIds, requirePresent: true)
            || !PassesTraitGate(owner, b.ExcludedEffectiveTraitIds, requirePresent: false))
            return false;
        if (b.ActivationStatusId is not null && !b.ActivationStatusId.IsEmpty)
        {
            var status = owner.GetStatusEffect(b.ActivationStatusId);
            if (status == null || status.stacks <= 0 || status.duration == 0) return false;
            var boundStatuses = owner.EquipmentTemporalState.BoundStatuses;
            if (boundStatuses.Count == 0) return false;
            int now = BattleObservationRules.Now(state);
            foreach (var bound in boundStatuses.Values)
            {
                if (bound.StatusId != b.ActivationStatusId || bound.ExpiresAtTu <= now) continue;
                string boundEffectiveKey = bound.EffectiveKey;
                if (boundEffectiveKey == null) continue;
                foreach (var source in owner.GetEquipmentAbilitySourcesReadViewTyped())
                {
                    if (source?.AbilityIds == null) continue;
                    bool hasBinding = false;
                    foreach (var id in source.AbilityIds)
                        if (id == bound.BindingId) { hasBinding = true; break; }
                    if (!hasBinding) continue;
                    StringName sourceKey = source.EffectiveInstanceKey;
                    bool keyMatches = boundEffectiveKey.Length == 0
                        ? (sourceKey is not null && sourceKey.IsEmpty)
                        : (sourceKey is not null && !sourceKey.IsEmpty && sourceKey.ToString() == boundEffectiveKey);
                    if (keyMatches) key = boundEffectiveKey;
                }
            }
            return key != "";
        }
        StringName matchedKey = null;
        foreach (var source in owner.GetEquipmentAbilitySourcesReadViewTyped())
            if (source?.AbilityIds != null)
                foreach (var id in source.AbilityIds)
                    if (id == b.BindingId) { matchedKey = source.EffectiveInstanceKey; break; }
        if (matchedKey is null || matchedKey.IsEmpty) return false;
        if (resolveStringKey) key = matchedKey.ToString();
        return true;
    }

    private static bool PassesTraitGate(
        BattleUnitState owner,
        IReadOnlySet<StringName> traitIds,
        bool requirePresent
    )
    {
        if (traitIds.Count == 0)
            return true;
        if (traitIds is EquipmentAbilityReadOnlySet<StringName> projected)
        {
            HashSet<StringName>.Enumerator enumerator = projected.GetValueEnumerator();
            while (enumerator.MoveNext())
                if (owner.HasEffectiveTrait(enumerator.Current) != requirePresent)
                    return false;
            return true;
        }
        foreach (StringName id in traitIds)
            if (owner.HasEffectiveTrait(id) != requirePresent)
                return false;
        return true;
    }

    internal static bool HasActiveHuntForm(BattleState state, BattleUnitState owner)
    {
        if (!CanHaveActiveHuntProfiles(owner)) return false;
        foreach (var b in owner.EquipmentTemporalState.HuntBindings)
        {
            if (!TryResolveActiveBindingKey(state, owner, b, resolveStringKey: false, out _)) continue;
            foreach (var profile in b.GetProfiles<EquipmentHuntProfileDefinition>())
                if (profile.FormStatusId != "") return true;
        }
        return false;
    }

    internal static IReadOnlyList<BattleHuntProfileSource> GetActiveProfiles(BattleState state, BattleUnitState owner)
    {
        if (!CanHaveActiveHuntProfiles(owner))
            return Array.Empty<BattleHuntProfileSource>();
        List<BattleHuntProfileSource> result = null;
        foreach (var b in owner.EquipmentTemporalState.HuntBindings)
        {
            if (!TryResolveActiveBindingKey(state, owner, b, resolveStringKey: true, out string key)) continue;
            foreach (var profile in b.GetProfiles<EquipmentHuntProfileDefinition>())
                (result ??= new List<BattleHuntProfileSource>()).Add(new(b.BindingId, key, profile));
        }
        return result != null ? result.AsReadOnly() : Array.Empty<BattleHuntProfileSource>();
    }

    internal static BattleEquipmentTargetMarkState GetActiveMark(BattleState state, BattleUnitState owner, string logicalGroupId)
    {
        if (state == null || owner?.IsAlive() != true) return null;
        var marks = state.GetEquipmentTargetMarksTyped();
        if (marks.Count == 0) return null;
        int now = BattleObservationRules.Now(state);
        foreach (var mark in marks)
            if (mark.SourceUnitId == owner.unit_id && mark.LogicalGroupId == logicalGroupId
                && mark.ExpiresAtTu > now
                && state.TryResolveUnitReadOnly(mark.TargetUnitId, out BattleUnitState target)
                && target?.IsAlive() == true) return mark;
        return null;
    }

    internal static EquipmentHuntProfileDefinition FindDesignateProfile(BattleState state, BattleUnitState owner, StringName skillId)
    {
        if (!CanHaveActiveHuntProfiles(owner)) return null;
        string skillIdText = null;
        foreach (var b in owner.EquipmentTemporalState.HuntBindings)
        {
            if (!TryResolveActiveBindingKey(state, owner, b, resolveStringKey: false, out _)) continue;
            foreach (var profile in b.GetProfiles<EquipmentHuntProfileDefinition>())
            {
                string designateSkillId = profile.DesignateSkillId;
                if (skillId is not null)
                {
                    if (skillId.IsEmpty)
                    {
                        if (designateSkillId == "") return profile;
                        continue;
                    }
                    if (string.IsNullOrEmpty(designateSkillId)) continue;
                }
                skillIdText ??= skillId.ToString();
                if (designateSkillId == skillIdText) return profile;
            }
        }
        return null;
    }

    internal static bool IsValidPrey(BattleState state, BattleGridService grid, BattleUnitState owner, BattleUnitState target, int range)
        => owner?.IsAlive() == true && target?.IsAlive() == true && owner.faction_id != target.faction_id
            && owner.faction_id is not null && !owner.faction_id.IsEmpty
            && target.faction_id is not null && !target.faction_id.IsEmpty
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
        if (CanHaveActiveHuntProfiles(owner))
            foreach (var b in owner.EquipmentTemporalState.HuntBindings)
                if (TryResolveActiveBindingKey(state, owner, b, resolveStringKey: false, out _))
                    foreach (var p in b.GetProfiles<EquipmentHuntProfileDefinition>())
                        if (p.LogicalGroupId == profile.LogicalGroupId)
                            duration = Math.Max(duration, p.MarkDurationTu);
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
        var marks = state.GetEquipmentTargetMarksTyped();
        if (marks.Count == 0) return;
        int now = BattleObservationRules.Now(state);
        foreach (var mark in marks)
        {
            if (mark.LogicalGroupId == "") continue;
            var owner = state.GetUnit(mark.SourceUnitId);
            bool active = false;
            if (CanHaveActiveHuntProfiles(owner))
                foreach (var b in owner.EquipmentTemporalState.HuntBindings)
                    if (TryResolveActiveBindingKey(state, owner, b, resolveStringKey: false, out _))
                        foreach (var p in b.GetProfiles<EquipmentHuntProfileDefinition>())
                            if (p.LogicalGroupId == mark.LogicalGroupId && p.DesignateSkillId != "") active = true;
            // Death removal remains at the final death boundary, which first captures continuation eligibility.
            if (active && mark.ExpiresAtTu > now) continue;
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
            && owner.faction_id is not null && !owner.faction_id.IsEmpty
            && target.faction_id is not null && !target.faction_id.IsEmpty
            && owner.faction_id != target.faction_id
            && action?.Origin?.OriginKind == OriginKindPlayerCommand && action.SegmentRole == BattleAttackSegmentRole.Primary
            && origin == BattleDamageOriginKind.MainDirectEffect
            && delivery is BattleAttackDeliveryKind.MeleeWeapon or BattleAttackDeliveryKind.RangedWeapon
            && owner.GetWeaponProjectionReadViewTyped().Values.ProfileKind is var kind
            && (kind == WeaponProfileEquipped || kind == WeaponProfileNatural);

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
            || owner.faction_id is null || owner.faction_id.IsEmpty
            || target.faction_id is null || target.faction_id.IsEmpty
            || owner.faction_id == target.faction_id
            || action?.Origin?.OriginKind != OriginKindPlayerCommand || action.SegmentRole != BattleAttackSegmentRole.Primary) return 0;
        bool qualifiedWeapon = IsQualifiedWeaponSegment(owner, target, action, delivery, BattleDamageOriginKind.MainDirectEffect);
        int bonus = 0;
        if (CanHaveActiveHuntProfiles(owner))
        {
            foreach (var b in owner.EquipmentTemporalState.HuntBindings)
            {
                if (!TryResolveActiveBindingKey(state, owner, b, resolveStringKey: false, out _)) continue;
                foreach (var p in b.GetProfiles<EquipmentHuntProfileDefinition>())
                {
                    if (qualifiedWeapon && firstWeaponStage && CaptureAttackCandidate(state, owner, target, action, p))
                        bonus = Math.Max(bonus, p.CaptureAttackBonus);
                    if (replacementGroup != null && AttackGroup(p) != replacementGroup) continue;
                    if (qualifiedWeapon && GetActiveMark(state, owner, p.LogicalGroupId)?.TargetUnitId == target.unit_id
                        && MeetsProgress(state, owner, action, p))
                        bonus = Math.Max(bonus, Specialized(p, target) ? Math.Max(p.AttackBonus, p.SpecializedAttackBonus) : p.AttackBonus);
                    if (p.LowestVisibleHpAttackBonus > 0 && BattleGridDistanceService.GetDistanceBetweenUnits(owner, target) <= p.AuraRadius && BattleObservationRules.CanTarget(state, grid, owner, target))
                    {
                        bool lowest = true;
                        foreach (var enemy in state.EnumerateUnitsReadOnly())
                            if (enemy.IsAlive() && enemy.faction_id != owner.faction_id && enemy.GetCurrentHp() < target.GetCurrentHp()
                                && BattleGridDistanceService.GetDistanceBetweenUnits(owner, enemy) <= p.AuraRadius
                                && BattleObservationRules.CanTarget(state, grid, owner, enemy)) { lowest = false; break; }
                        if (lowest) bonus = Math.Max(bonus, p.LowestVisibleHpAttackBonus);
                    }
                }
            }
        }
        if (state != null && state.GetEquipmentTargetMarksTyped().Count > 0)
        {
            foreach (var ally in state.EnumerateUnitsReadOnly())
            {
                if (!ally.IsAlive() || ally.faction_id != owner.faction_id || !CanHaveActiveHuntProfiles(ally)) continue;
                foreach (var b in ally.EquipmentTemporalState.HuntBindings)
                {
                    if (!TryResolveActiveBindingKey(state, ally, b, resolveStringKey: false, out _)) continue;
                    foreach (var p in b.GetProfiles<EquipmentHuntProfileDefinition>())
                    {
                        if (replacementGroup != null && AttackGroup(p) != replacementGroup) continue;
                        if (p.AlliedPreyAttackBonus > 0 && GetActiveMark(state, ally, p.LogicalGroupId)?.TargetUnitId == target.unit_id
                            && BattleObservationRules.CanTarget(state, grid, owner, target)
                            && BattleEquipmentDefenseRules.InReach(state, grid, ally, owner, p.AuraRadius))
                            bonus = Math.Max(bonus, p.AlliedPreyAttackBonus);
                    }
                }
            }
        }
        return bonus;
    }

    internal static int ArmorClassBonus(BattleState state, BattleGridService grid, BattleUnitState owner, BattleUnitState attacker)
    {
        if (state == null || owner == null || attacker == null
            || state.GetEquipmentTargetMarksTyped().Count == 0
            || !CanHaveActiveHuntProfiles(owner)
            || !BattleObservationRules.CanTarget(state, grid, owner, attacker)) return 0;
        int bonus = 0;
        foreach (var b in owner.EquipmentTemporalState.HuntBindings)
        {
            if (!TryResolveActiveBindingKey(state, owner, b, resolveStringKey: false, out _)) continue;
            foreach (var p in b.GetProfiles<EquipmentHuntProfileDefinition>())
                if (GetActiveMark(state, owner, p.LogicalGroupId)?.TargetUnitId == attacker.unit_id
                    && GetProgress(state, owner, p.LogicalGroupId).Points >= p.RequiredProgress)
                    bonus = Math.Max(bonus, p.ConditionalArmorClassBonus);
        }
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
