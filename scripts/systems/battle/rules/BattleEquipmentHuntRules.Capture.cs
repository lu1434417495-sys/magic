using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static partial class BattleEquipmentHuntRules
{
    internal static BattleHuntProgressView GetProgress(BattleState state, BattleUnitState owner, string group)
    {
        var profiles = GetActiveProfiles(state, owner).Where(p => p.Profile.LogicalGroupId == group).ToArray();
        int capacity = profiles.Select(p => p.Profile.ProgressCapacity).DefaultIfEmpty().Max();
        int limit = profiles.Select(p => p.Profile.CaptureBattleLimit).DefaultIfEmpty().Max();
        var mark = GetActiveMark(state, owner, group);
        BattleHuntProgressState ledger = null;
        owner?.EquipmentTemporalState.HuntProgress.TryGetValue(group, out ledger);
        bool current = ledger != null && mark != null && ledger.TargetUnitId == mark.TargetUnitId
            && ledger.MarkExpiresAtTu > BattleObservationRules.Now(state);
        return new(group, mark?.TargetUnitId ?? "", ledger?.MarkEpoch ?? 0,
            current && capacity > 0 ? ledger.Points : 0, capacity,
            ledger?.WeaponCreditActions.Contains(owner.EquipmentTemporalState.NormalActionSerial) == true,
            current && ledger.ControlCreditTargets.Contains(mark.TargetUnitId), ledger?.CapturesUsed ?? 0,
            limit, current && ledger.CapturedTargets.Contains(mark.TargetUnitId));
    }

    internal static void ReconcileProgress(BattleState state)
    {
        if (state == null) return;
        foreach (var owner in state.EnumerateUnitsReadOnly())
        {
            var profiles = GetActiveProfiles(state, owner);
            if (profiles.Count == 0 && owner.EquipmentTemporalState.HuntProgress.Count == 0)
                continue;
            var groups = profiles.Select(p => p.Profile.LogicalGroupId)
                .Concat(owner.EquipmentTemporalState.HuntProgress.Keys).Distinct().ToArray();
            BattleUnitState writable = state.GetUnitForWrite(owner.unit_id);
            foreach (var group in groups)
            {
                var mark = GetActiveMark(state, writable, group);
                bool enabled = profiles.Any(p => p.Profile.LogicalGroupId == group && p.Profile.ProgressCapacity > 0);
                if (!writable.EquipmentTemporalState.HuntProgress.TryGetValue(group, out var ledger))
                    writable.EquipmentTemporalState.HuntProgress.Add(group, ledger = new());
                bool preserve = ledger.TargetUnitId == (mark?.TargetUnitId ?? new StringName(""))
                    && (mark == null || ledger.MarkExpiresAtTu > BattleObservationRules.Now(state));
                ledger.Reconcile(mark?.TargetUnitId ?? "", mark?.ExpiresAtTu ?? 0, enabled, preserve);
            }
        }
    }

    internal static IReadOnlyList<BattleHuntCaptureQuote> GetCaptureOptions(BattleState state,
        BattleGridService grid, BattleUnitState owner, BattleUnitState target)
    {
        var result = new List<BattleHuntCaptureQuote>();
        if (owner?.IsAlive() != true || target?.IsAlive() != true || state?.PhaseKind != BattlePhaseKind.UnitActing
            || state.active_unit_id != owner.unit_id || !BattleObservationRules.CanPersonallyObserve(state, grid, owner, target)) return result;
        foreach (var source in GetActiveProfiles(state, owner))
        {
            var p = source.Profile;
            if (p.CaptureBattleLimit <= 0 || GetActiveMark(state, owner, p.LogicalGroupId)?.TargetUnitId != target.unit_id) continue;
            var progress = GetProgress(state, owner, p.LogicalGroupId);
            if (progress.CapturesUsed >= p.CaptureBattleLimit || progress.CaptureUsedForTarget || progress.Capacity <= 0) continue;
            int level = Math.Clamp(owner.CharacterLevel, 1, 20);
            if (p.CaptureCompleteCost > 0 && progress.Points >= p.CaptureCompleteCost)
                result.Add(new(p.LogicalGroupId, target.unit_id, progress.MarkEpoch, progress.Points,
                    EquipmentHuntCaptureMode.Complete, p.CaptureCompleteCost,
                    LevelDice(level, p.CaptureCompleteDiceCount, p.CaptureCompleteDiceCountLevel11, p.CaptureCompleteDiceCountLevel17), p.BonusDiceSides));
            int maximumHp = (target.attribute_snapshot?.GetValue("hp_max") ?? 0);
            if (p.CaptureQuickCost > 0 && progress.Points >= p.CaptureQuickCost && maximumHp > 0
                && 100L * target.GetCurrentHp() <= (long)p.CaptureQuickMaxHpPercent * maximumHp)
                result.Add(new(p.LogicalGroupId, target.unit_id, progress.MarkEpoch, progress.Points,
                    EquipmentHuntCaptureMode.Quick, p.CaptureQuickCost,
                    LevelDice(level, p.CaptureQuickDiceCount, p.CaptureQuickDiceCountLevel11, p.CaptureQuickDiceCountLevel17), p.BonusDiceSides));
        }
        return result.AsReadOnly();
    }

    private static int LevelDice(int level, int first, int middle, int last) => level >= 17 ? last : level >= 11 ? middle : first;

    private static bool MeetsProgress(BattleState state, BattleUnitState owner,
        BattleAttackActionContext action, EquipmentHuntProfileDefinition profile)
    {
        var root = RootPlan(action, owner, profile.LogicalGroupId);
        if (root != null && !IsCurrentPlan(state, owner, root)) return false;
        return profile.RequiredProgress <= (root?.PointsBefore ?? GetProgress(state, owner, profile.LogicalGroupId).Points);
    }

    private static bool CaptureAttackCandidate(BattleState state, BattleUnitState owner, BattleUnitState target,
        BattleAttackActionContext action, EquipmentHuntProfileDefinition p)
    {
        if (p.CaptureBattleLimit <= 0) return false;
        var root = RootPlan(action, owner, p.LogicalGroupId);
        if (root != null) return root.Capture != null && root.FirstWeaponActionId == 0
            && root.TargetId == target.unit_id && IsCurrentPlan(state, owner, root);
        return owner.EquipmentTemporalState.HuntPreviewQuote is { } quote
            && quote.GroupId == p.LogicalGroupId && quote.TargetUnitId == target.unit_id;
    }

    internal static void PreparePreviewRoot(BattleState state, BattleUnitState actor, BattleRootDamageCommandState root)
    {
        if (root == null || root.AcceptedCharacterLevels.ContainsKey(actor.unit_id)) return;
        AcceptRoot(state, actor, root, actor.EquipmentTemporalState.HuntPreviewQuote);
    }

    private static bool CaptureEligible(BattleState state, BattleUnitState owner, BattleUnitState target,
        BattleAttackActionContext action, EquipmentHuntProfileDefinition p)
    {
        var plan = RootPlan(action, owner, p.LogicalGroupId);
        return p.CaptureBattleLimit > 0 && plan?.Capture != null && plan.TargetId == target.unit_id
            && plan.FirstWeaponActionId == action.ActionId.Value && plan.CaptureStageActive
            && IsCurrentPlan(state, owner, plan)
            && plan.CaptureSourceRevision == owner.EquipmentTemporalState.RetargetContinuityRevision.GetValueOrDefault(p.LogicalGroupId);
    }

    private static void AddCaptureDamage(BattleEquipmentAbilityDirectDamageContext context,
        List<BattleEquipmentAbilityBonusDamageDiceResult> result)
    {
        if (!context.IncludesWeaponDamage) return;
        foreach (var source in GetActiveProfiles(context.BattleState, context.SourceUnit))
        {
            var p = source.Profile;
            if (!CaptureEligible(context.BattleState, context.SourceUnit, context.TargetUnit, context.AttackAction, p)) continue;
            var plan = RootPlan(context.AttackAction, context.SourceUnit, p.LogicalGroupId);
            if (plan.CaptureDamageConsumed) continue;
            var prior = result.FirstOrDefault(d => d.DamageSourceGroup == p.LogicalGroupId);
            if (prior != null) result.Remove(prior);
            result.Add(new()
            {
                SourceKey = source.SourceKey, BindingId = source.BindingId, ActionId = p.ProfileId,
                ReplacementGroupId = p.BonusReplacementGroup, ReplacementPriority = Math.Max(p.BonusPriority, prior?.ReplacementPriority ?? 0),
                DamageSourceGroup = p.LogicalGroupId, DiceCount = plan.Capture.DiceCount + (prior?.DiceCount ?? 0),
                DiceSides = plan.Capture.DiceSides, DamageType = p.BonusDamageType,
            });
        }
    }

    internal static void ReserveHuntDamage(BattleUnitState owner, BattleUnitState target,
        BattleAttackActionContext action, IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> bonuses)
    {
        if (action == null) return;
        foreach (var bonus in bonuses)
        {
            var plan = RootPlan(action, owner, bonus.DamageSourceGroup.ToString());
            if (plan == null || plan.TargetId != target.unit_id) continue;
            plan.BaseBonusConsumed = true;
            if (plan.Capture != null && plan.FirstWeaponActionId == action.ActionId.Value && plan.CaptureStageActive)
                plan.CaptureDamageConsumed = true;
        }
    }

    internal static bool IsCaptureCommand(BattleCommand command, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects)
        => command?.CommandKind == BattleCommandKind.Skill && command.target_unit_id != ""
            && command.TargetUnitIdsTyped.All(id => id == command.target_unit_id)
            && command.TargetCoordsTyped.Count == 0 && skill?.CombatProfile != null
            && skill.CombatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.SingleUnit
            && skill.CombatProfile.DirectionalPiercing == null && skill.CombatProfile.LineThroughAttack == null
            && skill.CombatProfile.SequentialLineHit == null
            && BattleAttackDeliveryRules.IncludesWeaponDamage(effects)
            && command.GetEquipmentRangedAugmentMode() != BattleEquipmentRangedAugmentMode.Scatter;

    internal static bool TryQuoteCapture(BattleState state, BattleGridService grid, BattleUnitState owner,
        BattleCommand command, out BattleHuntCaptureQuote quote)
    {
        quote = null;
        EquipmentHuntCaptureMode captureMode = command.GetHuntCaptureMode();
        BattleHuntCaptureQuote captureQuote = command.GetHuntCaptureQuote();
        if (captureMode == EquipmentHuntCaptureMode.None) return captureQuote == null;
        quote = GetCaptureOptions(state, grid, owner, state.GetUnit(command.target_unit_id))
            .FirstOrDefault(q => q.Mode == captureMode
                && (captureQuote == null || q == captureQuote));
        return quote != null;
    }

    internal static void AcceptRoot(BattleState state, BattleUnitState owner, BattleRootDamageCommandState root,
        BattleHuntCaptureQuote capture = null)
    {
        if (root == null || owner?.IsAlive() != true || state?.active_unit_id != owner.unit_id) return;
        ReconcileProgress(state);
        root.AcceptedCharacterLevels.TryAdd(owner.unit_id, Math.Clamp(owner.CharacterLevel, 1, 20));
        foreach (var group in GetActiveProfiles(state, owner).Select(p => p.Profile.LogicalGroupId).Distinct())
        {
            var mark = GetActiveMark(state, owner, group);
            if (mark == null || root.HuntPlans.ContainsKey((owner.unit_id, group))) continue;
            var view = GetProgress(state, owner, group);
            root.HuntPlans.Add((owner.unit_id, group), new()
            {
                OwnerId = owner.unit_id, GroupId = group, TargetId = mark.TargetUnitId,
                MarkEpoch = view.MarkEpoch, PointsBefore = view.Points,
                AcceptedActionSerial = owner.EquipmentTemporalState.NormalActionSerial,
                Capture = capture?.GroupId == group ? capture : null,
                CaptureSourceRevision = owner.EquipmentTemporalState.RetargetContinuityRevision.GetValueOrDefault(group),
            });
        }
        if (capture == null || root.HuntCaptureRoot) return;
        var ledger = owner.EquipmentTemporalState.HuntProgress[capture.GroupId];
        ledger.Points -= capture.PointCost;
        ledger.CapturesUsed++;
        ledger.CapturedTargets.Add(capture.TargetUnitId);
        root.HuntCaptureRoot = true;
    }

    internal static void BeginWeaponStage(BattleUnitState owner, BattleUnitState target,
        BattleAttackActionContext action, bool includesWeaponDamage)
    {
        if (action == null) return;
        if (!includesWeaponDamage || !IsQualifiedWeaponSegment(owner, target, action,
            action.DeliveryKind, BattleDamageOriginKind.MainDirectEffect)) return;
        foreach (var plan in action.RootDamageState.HuntPlans.Values)
        {
            if (plan.OwnerId != owner.unit_id || plan.TargetId != target.unit_id) continue;
            bool first = plan.FirstWeaponActionId == 0;
            if (first) plan.FirstWeaponActionId = action.ActionId.Value;
            plan.CaptureStageActive = first;
        }
    }

    internal static BattleHuntRootPlan RootPlan(BattleAttackActionContext action, BattleUnitState owner, string group)
        => action?.RootDamageState.HuntPlans.GetValueOrDefault((owner.unit_id, group));

    internal static bool IsCurrentPlan(BattleState state, BattleUnitState owner, BattleHuntRootPlan plan)
        => plan != null && GetActiveMark(state, owner, plan.GroupId)?.TargetUnitId == plan.TargetId
            && owner.EquipmentTemporalState.HuntProgress.TryGetValue(plan.GroupId, out var ledger)
            && ledger.MarkEpoch == plan.MarkEpoch;

    internal static void ObserveWeaponDamage(BattleEquipmentAbilityDamageAppliedContext context)
    {
        ObserveCaptureLethal(context);
        if (context == null || context.HpDamage <= 0 || !context.IncludesWeaponDamage || context.AttackAction == null || context.AttackAction.RootDamageState.HuntCaptureRoot
            || context.IsEquipmentGenerated || context.IsPreview && !context.IsBranchLocalProjection
            || !IsQualifiedWeaponSegment(context.SourceUnit, context.TargetUnit, context.AttackAction,
                context.AttackAction.DeliveryKind, context.DamageOriginKind)) return;
        foreach (var plan in context.AttackAction.RootDamageState.HuntPlans.Values)
            if (plan.OwnerId == context.SourceUnit.unit_id && plan.TargetId == context.TargetUnit.unit_id)
                plan.WeaponDamageFact = true;
    }

    private static void ObserveCaptureLethal(BattleEquipmentAbilityDamageAppliedContext context)
    {
        if (context?.AttackAction == null || context.HpDamage <= 0 || context.TargetUnit == null
            || context.TargetUnit.IsAlive() || BattleNonlethalDefeatRules.IsNonlethalDefeated(context.TargetUnit)
            || context.IsPreview && !context.IsBranchLocalProjection) return;
        foreach (var source in GetActiveProfiles(context.BattleState, context.SourceUnit))
        {
            var p = source.Profile;
            if (p.CaptureBattleLimit <= 0) continue;
            var plan = RootPlan(context.AttackAction, context.SourceUnit, p.LogicalGroupId);
            // The target has just died, so the live-mark query is intentionally not used here.
            if (plan?.Capture == null || plan.TargetId != context.TargetUnit.unit_id || !plan.CaptureStageActive
                || plan.FirstWeaponActionId != context.AttackAction.ActionId.Value
                || plan.CaptureSourceRevision != context.SourceUnit.EquipmentTemporalState.RetargetContinuityRevision.GetValueOrDefault(p.LogicalGroupId)
                || !context.SourceUnit.EquipmentTemporalState.HuntProgress.TryGetValue(p.LogicalGroupId, out var ledger)
                || ledger.MarkEpoch != plan.MarkEpoch
                || context.AttackAction.Origin.OriginKind != "player_command"
                || context.AttackAction.SegmentRole != BattleAttackSegmentRole.Primary) continue;
            if (context.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect && context.IncludesWeaponDamage
                || context.DamageOriginKind == BattleDamageOriginKind.EquipmentBonus && context.DamageSourceGroup == p.LogicalGroupId)
                plan.CaptureLethalFact = true;
        }
    }

    internal static void ObserveControl(BattleState state, BattleUnitState owner, BattleUnitState target,
        BattleAttackActionContext action, StringName statusId, int priorDuration, int duration,
        bool equipmentGenerated, BattleDamageOriginKind origin)
    {
        if (action == null || action.RootDamageState.HuntCaptureRoot || equipmentGenerated || owner == null || target == null
            || action.Origin.OriginKind != "player_command" || action.SegmentRole != BattleAttackSegmentRole.Primary
            || origin != BattleDamageOriginKind.MainDirectEffect || duration == 0
            || priorDuration < 0 || priorDuration > 0 && duration >= 0 && duration <= priorDuration) return;
        foreach (var source in GetActiveProfiles(state, owner))
            if (source.Profile.ControlProgressStatusId == statusId.ToString()
                && RootPlan(action, owner, source.Profile.LogicalGroupId) is { } plan && plan.TargetId == target.unit_id)
                plan.ControlFact = true;
    }

    internal static void SettleProgress(BattleState state, BattleRootDamageCommandState root, BattleEventBatch batch)
    {
        if (root == null || root.HuntCaptureRoot) return;
        ReconcileProgress(state);
        foreach (var plan in root.HuntPlans.Values)
        {
            var owner = state.GetUnit(plan.OwnerId);
            if (owner?.IsAlive() != true || state.GetUnit(plan.TargetId)?.IsAlive() != true || !IsCurrentPlan(state, owner, plan)) continue;
            var p = GetActiveProfiles(state, owner).Select(x => x.Profile)
                .FirstOrDefault(x => x.LogicalGroupId == plan.GroupId && x.ProgressCapacity > 0);
            if (p == null) continue;
            var ledger = owner.EquipmentTemporalState.HuntProgress[plan.GroupId];
            int income = 0;
            if (plan.WeaponDamageFact && ledger.WeaponCreditActions.Add(plan.AcceptedActionSerial)) income += p.WeaponProgressGain;
            if (plan.ControlFact && ledger.ControlCreditTargets.Add(plan.TargetId)) income += p.ControlProgressGain;
            ledger.Points = Math.Clamp(ledger.Points + income, 0, p.ProgressCapacity);
            if (income > 0) batch?.AddChangedUnitId(owner.unit_id);
            plan.WeaponDamageFact = false;
            plan.ControlFact = false;
        }
    }
}
