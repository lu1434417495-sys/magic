using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleMovementFollowupPlan(bool Allowed, string Message,
    string Group, BattleMovementFollowupToken Token, bool IsSideStep,
    IReadOnlyList<Vector2I> Path, StringName TargetId)
{
    internal static BattleMovementFollowupPlan Denied(string reason) =>
        new(false, reason, "", null, false, Array.Empty<Vector2I>(), "");
}

// Battle-only opportunity budgets. Every consumer shares the same source, action and target gates.
internal static class BattleEquipmentMovementFollowupRules
{
    private static bool StatusPasses(BattleUnitState actor, EquipmentMovementAttackProfileDefinition profile) =>
        profile.RequiredStatusId == "" || actor.HasStatusEffect(profile.RequiredStatusId);

    internal static bool IsFollowupSkill(BattleUnitState actor, StringName skill) => actor != null
        && actor.MovementAttackState.Sources.Any(s => s.Profile.SideStepSkillId == skill || s.Profile.FollowupSkillId == skill);

    internal static void OnSkillCommitted(BattleState state, BattleUnitState actor, SkillDefinition skill)
    {
        if (actor == null || skill == null) return;
        if (!IsFollowupSkill(actor, skill.SkillId)) actor.EquipmentTemporalState.ClearMovementFollowup();
        foreach (var source in actor.MovementAttackState.Sources)
        {
            var profile = source.Profile;
            if (profile.FormActivationSkillId == "" || profile.FormActivationSkillId != skill.SkillId) continue;
            var ledger = GetLedger(actor, profile.GroupId);
            if (ledger.FormStarted) continue;
            ledger.FormStarted = true;
            ledger.FirstFollowupReady = true;
            ledger.RemainingFollowups = profile.MaxFollowups;
        }
    }

    private static BattleMovementFollowupLedger GetLedger(BattleUnitState actor, StringName group)
    {
        string key = group.ToString();
        if (!actor.EquipmentTemporalState.MovementFollowups.TryGetValue(key, out var ledger))
            actor.EquipmentTemporalState.MovementFollowups.Add(key, ledger = new());
        return ledger;
    }

    internal static void CompleteRoot(BattleState state, BattleRootDamageCommandState root, BattleEventBatch batch)
    {
        if (state == null || root?.OrdinaryMeleeCommand != true || state.PhaseKind != BattlePhaseKind.UnitActing) return;
        var actor = state.GetUnit(state.active_unit_id);
        if (actor?.IsAlive() != true || actor.EquipmentTemporalState.EndedNormalActionSerial >= actor.EquipmentTemporalState.NormalActionSerial) return;
        var facts = root.GetAttackResolutions().Where(f => f.AttackerUnitId == actor.unit_id && f.AttackSucceeded
            && f.IncludesWeaponDamage && f.DeliveryKind == BattleAttackDeliveryKind.MeleeWeapon
            && f.SegmentRole == BattleAttackSegmentRole.Primary && f.Origin?.OriginKind == "player_command").ToArray();
        if (facts.Length == 0) return;
        foreach (var group in actor.MovementAttackState.Sources.Where(s => StatusPasses(actor, s.Profile))
            .GroupBy(s => s.Profile.GroupId))
        {
            var side = group.Where(s => s.Profile.SideStepSkillId != "")
                .OrderByDescending(s => s.Profile.ReplacementPriority).ThenBy(s => s.SourceKey, StringComparer.Ordinal).FirstOrDefault();
            var follow = group.Where(s => s.Profile.FollowupSkillId != "")
                .OrderByDescending(s => s.Profile.ReplacementPriority).ThenBy(s => s.SourceKey, StringComparer.Ordinal).FirstOrDefault();
            if (side == null && follow == null) continue;
            var ledger = GetLedger(actor, group.Key);
            long serial = actor.EquipmentTemporalState.NormalActionSerial;
            if (side != null && ledger.SideStepConsumedAction != serial)
                ledger.SideStep = new(side.SourceKey, side.BindingId, side.Profile, facts[0].DefenderUnitId, serial, ++ledger.NextVersion);
            if (follow != null && ledger.FormStarted && ledger.RemainingFollowups > 0)
            {
                BattleAttackResolutionFact? trigger = null;
                foreach (var fact in facts)
                {
                    bool firstPounce = ledger.FirstFollowupReady && root.EnumerateMovementAttackPlans()
                        .Where(p => p.ActorId == actor.unit_id).Any(p => p.Plan.Hits.Any(h => h.QualifiedHpDamage
                            && h.TargetUnitId == fact.DefenderUnitId && h.AttackActionId == fact.ActionId.Value));
                    if (firstPounce || fact.CriticalHit || root.IsMovementFollowupKill(fact)) { trigger = fact; break; }
                }
                if (trigger is { } hit)
                    ledger.Followup = new(follow.SourceKey, follow.BindingId, follow.Profile, hit.DefenderUnitId, serial, ++ledger.NextVersion);
            }
            if (ledger.SideStep != null || ledger.Followup != null) batch?.AddChangedUnitId(actor.unit_id);
        }
    }

    internal static bool TryGetSideStepOpportunity(BattleState state, BattleUnitState actor, StringName skill,
        out BattleMovementFollowupToken token)
    {
        return TryGetToken(state, actor, skill, out _, out token, out bool side) && side;
    }

    internal static bool CanUse(BattleState state, BattleUnitState actor, StringName skill, out StringName reason)
    {
        if (!IsFollowupSkill(actor, skill)) { reason = ""; return true; }
        if (TryGetToken(state, actor, skill, out _, out _, out _)) { reason = ""; return true; }
        reason = "equipment_movement_followup_unavailable";
        return false;
    }

    internal static StringName StampEntryId(BattleState state, BattleUnitState actor, StringName skill, StringName entryId)
    {
        if (!IsFollowupSkill(actor, skill)) return entryId;
        long version = TryGetToken(state, actor, skill, out _, out var token, out _) ? token.Version : 0;
        return new StringName($"{entryId}:movement_followup:{version}");
    }

    internal static bool HasOpportunity(BattleState state, BattleUnitState actor) => actor != null
        && actor.MovementAttackState.Sources.Any(s =>
            (s.Profile.SideStepSkillId != "" && CanUse(state, actor, s.Profile.SideStepSkillId, out _))
            || (s.Profile.FollowupSkillId != "" && CanUse(state, actor, s.Profile.FollowupSkillId, out _)));

    internal static void Reconcile(BattleState state)
    {
        if (state == null) return;
        foreach (var actor in state.GetUnitsTyped())
        foreach (var ledger in actor.EquipmentTemporalState.MovementFollowups.Values)
        {
            bool Valid(BattleMovementFollowupToken t) => t != null && actor.IsAlive()
                && !BattleStatusSemanticTable.HasSkipTurnControl(actor) && !BattleStatusSemanticTable.IsHardControlled(actor)
                && state.active_unit_id == actor.unit_id && t.ActionSerial == actor.EquipmentTemporalState.NormalActionSerial
                && actor.EquipmentTemporalState.EndedNormalActionSerial < t.ActionSerial
                && actor.MovementAttackState.Sources.Any(s => s.SourceKey == t.SourceKey
                    && s.Profile.ProfileId == t.Profile.ProfileId && StatusPasses(actor, s.Profile));
            if (!Valid(ledger.SideStep)) ledger.SideStep = null;
            if (!Valid(ledger.Followup)) ledger.Followup = null;
        }
    }

    private static bool TryGetToken(BattleState state, BattleUnitState actor, StringName skill,
        out string group, out BattleMovementFollowupToken token, out bool side)
    {
        group = ""; token = null; side = false;
        if (state?.PhaseKind != BattlePhaseKind.UnitActing || actor?.IsAlive() != true || state.active_unit_id != actor.unit_id
            || BattleStatusSemanticTable.HasSkipTurnControl(actor) || BattleStatusSemanticTable.IsHardControlled(actor)
            || actor.EquipmentTemporalState.EndedNormalActionSerial >= actor.EquipmentTemporalState.NormalActionSerial) return false;
        foreach (var pair in actor.EquipmentTemporalState.MovementFollowups.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var ledger = pair.Value;
            foreach (var candidate in new[] { ledger.SideStep, ledger.Followup })
            {
                if (candidate == null || candidate.ActionSerial != actor.EquipmentTemporalState.NormalActionSerial) continue;
                bool isSide = candidate.Profile.SideStepSkillId == skill;
                if (!isSide && candidate.Profile.FollowupSkillId != skill) continue;
                if (isSide ? ledger.SideStepConsumedAction == candidate.ActionSerial : ledger.RemainingFollowups <= 0) continue;
                if (!actor.MovementAttackState.Sources.Any(s => s.SourceKey == candidate.SourceKey
                    && s.Profile.ProfileId == candidate.Profile.ProfileId && StatusPasses(actor, s.Profile))) continue;
                group = pair.Key; token = candidate; side = isSide; return true;
            }
        }
        return false;
    }

    internal static BattleMovementFollowupPlan BuildPlan(BattleState state, BattleGridService grid,
        BattleUnitState actor, BattleCommand command, bool movementBlocked)
    {
        if (command == null || !TryGetToken(state, actor, command.skill_id, out string group, out var token, out bool side))
            return BattleMovementFollowupPlan.Denied("当前没有可用的侧步或连猎机会。");
        var ledger = actor.EquipmentTemporalState.MovementFollowups[group];
        var target = side ? null : state.GetUnit(command.target_unit_id != "" ? command.target_unit_id : command.TargetUnitIdsTyped.FirstOrDefault());
        if (!side && (target?.IsAlive() != true || target.unit_id == token.TriggerTargetId
            || ledger.FollowupTargets.Contains(target.unit_id) || target.faction_id == actor.faction_id
            || !BattleObservationRules.CanTarget(state, grid, actor, target)
            || new BattleUnitReadView(actor).WeaponRangeType != "melee"))
            return BattleMovementFollowupPlan.Denied("连猎需要尚未追击过的另一名可见敌人和近战武器。");
        int maxSteps = token.Profile.MaxBonusMoveDistance;
        var paths = new Queue<List<Vector2I>>();
        paths.Enqueue(new() { actor.GetAnchorCoord() });
        var visited = new HashSet<Vector2I> { actor.GetAnchorCoord() };
        while (paths.Count > 0)
        {
            var path = paths.Dequeue();
            var end = path[^1];
            bool arrived = side ? path.Count > 1 && end == command.target_coord
                : BattleBonusStepRules.Distance(grid.GetUnitTargetCoords(actor, end), target.GetOccupiedCoordsReadViewTyped())
                    <= BattleRangeService.GetWeaponAttackRange(actor);
            if (arrived)
            {
                var projected = BattleRearAttackRules.ProjectSource(actor, end);
                if (side || BattleSkillLineOfSightRules.HasClearTargetLine(state, grid, projected, target))
                    return new(true, "", group, token, side, path, target?.unit_id ?? new StringName(""));
            }
            if (movementBlocked || path.Count - 1 >= maxSteps) continue;
            foreach (var direction in BattleSourceRetreatRules.CardinalDirections)
            {
                var next = end + direction;
                if (visited.Contains(next) || !grid.CanUnitStepBetweenAnchors(state, actor, end, next)
                    || BattleBarrierBoundaryRules.HasUnitBoundaryBarrier(state, grid, actor, end, next)) continue;
                visited.Add(next);
                var longer = new List<Vector2I>(path) { next }; paths.Enqueue(longer);
            }
        }
        return BattleMovementFollowupPlan.Denied("没有可完成的两格奖励移动路径或近战落点。");
    }

    internal static bool Consume(BattleState state, BattleUnitState actor, BattleCommand command, BattleMovementFollowupPlan plan)
    {
        if (!plan.Allowed || !TryGetToken(state, actor, command.skill_id, out string group, out var token, out bool side)
            || group != plan.Group || !ReferenceEquals(token, plan.Token)) return false;
        var ledger = actor.EquipmentTemporalState.MovementFollowups[group];
        // Taking either reward closes this command's alternative opportunity.
        ledger.SideStep = null; ledger.Followup = null;
        if (side) ledger.SideStepConsumedAction = actor.EquipmentTemporalState.NormalActionSerial;
        else { ledger.RemainingFollowups--; ledger.FirstFollowupReady = false; ledger.FollowupTargets.Add(plan.TargetId); }
        return true;
    }
}
