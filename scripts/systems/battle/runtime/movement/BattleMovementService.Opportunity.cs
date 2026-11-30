using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal partial class BattleMovementService
{
    private bool RevealMovementCollision(BattleUnitState mover, Vector2I destination, BattleEventBatch batch)
    {
        bool blocked = false;
        foreach (var coord in GridService.GetUnitTargetCoords(mover, destination))
        {
            var occupant = GridService.GetUnitAtCoord(State, coord);
            if (occupant == null || occupant == mover) continue;
            _runtime.GetConcealmentService()?.OnCollision(mover, occupant);
            blocked = true;
        }
        if (blocked) batch?.AddLogLine($"{mover.display_name} 的移动在占用格之前中止，碰撞位置已被察觉。");
        return blocked;
    }

    internal IReadOnlyList<string> BuildOpportunityPreviewLines(BattleUnitState mover, IReadOnlyList<Vector2I> path, StringName ignoredObserverId = default)
    {
        var lines = new List<string>();
        if (mover == null || path == null || path.Count < 2) return lines;
        if (BattleEquipmentStealthRules.OpportunityImmune(mover))
        {
            lines.Add("装备效果：此次自愿移动免疫借机攻击。");
            return lines;
        }
        foreach (var observer in State.EnumerateUnitsReadOnly().OrderBy(u => u.unit_id.ToString(), StringComparer.Ordinal))
        {
            if (observer.unit_id == ignoredObserverId) continue;
            var view = new BattleUnitReadView(observer);
            if (!observer.IsAlive() || observer.faction_id == mover.faction_id || view.WeaponProfileKind != "equipped"
                || view.WeaponRangeType != "melee" || !BattleObservationRules.CanTarget(State, GridService, mover, observer)) continue;
            int range = ResolveThreatRange(observer);
            if (range <= 0) continue;
            for (int i = 1; i < path.Count; i++)
                if (DistanceAt(observer, mover, path[i - 1]) <= range && DistanceAt(observer, mover, path[i]) > range)
                {
                    bool ready = observer.EquipmentStealthState.OpportunityAvailable && !BattleStatusSemanticTable.IsHardControlled(observer)
                        && !BattleTemporalStatusService.HasTimeStasis(observer) && !_runtime.HasCounterattackLockStatus(observer);
                    lines.Add($"{observer.display_name}：近战威胁范围 {range} 格；借机机会{(ready ? "可用，离开时可能受到攻击" : "不可用")}。");
                    break;
                }
        }
        return lines;
    }

    internal bool ResolveOpportunityAttacksBeforeStep(BattleUnitState mover, Vector2I destination, BattleEventBatch batch)
    {
        if (mover?.IsAlive() != true) return false;
        if (BattleEquipmentStealthRules.OpportunityImmune(mover)) return true;
        var state = State;
        if (state == null || batch == null || _runtime.GetEffectExecutionContext().CurrentForReporting?.OriginKind == "opportunity_attack") return true;
        Vector2I origin = mover.GetAnchorCoord();
        foreach (var observer in state.GetUnitsTyped()
            .Where(u => u != mover && u.faction_id != "" && u.faction_id != mover.faction_id)
            .OrderBy(u => Math.Max(u.GetActionThresholdTyped() - u.GetActionProgressTyped(), 0))
            .ThenBy(u => u.unit_id.ToString(), StringComparer.Ordinal))
        {
            if (observer.unit_id == _followupOpportunityExemptUnitId) continue;
            if (!CanMakeOpportunityAttack(observer, mover, destination)) continue;
            if (_runtime.GetImmediateWeaponAttackService().ExecuteOpportunityAttack(state, observer, mover, batch))
                _runtime.DrainBeforeMovementContinues(batch);
            if (!mover.IsAlive() || BattleStatusSemanticTable.IsHardControlled(mover) || IsMovementBlocked(mover)
                || mover.GetAnchorCoord() != origin) return false;
        }
        return true;
    }

    private bool CanMakeOpportunityAttack(BattleUnitState observer, BattleUnitState mover, Vector2I destination)
    {
        if (observer?.IsAlive() != true || !observer.EquipmentStealthState.OpportunityAvailable
            || BattleStatusSemanticTable.IsHardControlled(observer) || _runtime.HasCounterattackLockStatus(observer)
            || BattleTemporalStatusService.HasTimeStasis(observer)) return false;
        var view = new BattleUnitReadView(observer);
        if (view.WeaponProfileKind != "equipped" || view.WeaponRangeType != "melee" || view.WeaponAttackRange <= 0) return false;
        if (!BattleObservationRules.CanTarget(State, GridService, observer, mover)) return false;
        int range = ResolveThreatRange(observer);
        if (range <= 0 || GridService.GetDistanceBetweenUnits(observer, mover) > range) return false;
        return DistanceAt(observer, mover, destination) > range;
    }

    private int ResolveThreatRange(BattleUnitState observer)
    {
        var skill = _runtime.GetSkillDefinitionTyped(_runtime.GetBasicAttackSkillId());
        return skill == null ? 0 : BattleRangeService.GetEffectiveSkillRange(observer, skill);
    }

    private int DistanceAt(BattleUnitState observer, BattleUnitState mover, Vector2I destination)
    {
        int afterDistance = int.MaxValue;
        foreach (var from in observer.GetOccupiedCoordsReadViewTyped())
        foreach (var to in GridService.GetUnitTargetCoords(mover, destination))
            afterDistance = Math.Min(afterDistance, GridService.GetDistance(from, to));
        return afterDistance;
    }
}
