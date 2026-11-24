using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    internal void BindGrantedEquipmentStatusLifetimes(BattleEquipmentAbilityGrantedSkillUsedContext context) =>
        _equipmentTemporalRuntime?.BindGrantedStatusLifetimes(context);

    internal bool HasUsablePreparedMovement(BattleUnitState actor) =>
        BattlePreparedMovementRules.Candidates(_state, actor).Any();

    private void HandlePreparedMovementCommand(BattleCommand command, BattleEventBatch batch)
    {
        var actor = _state.GetUnit(command.unit_id);
        var plan = BattlePreparedMovementRules.BuildPlan(_state, _grid_service, actor, command.target_coord, observed: true);
        if (!plan.Allowed) { batch.AddLogLine(plan.Message); return; }
        if (!BattlePreparedMovementRules.TryGetPreparation(_state, actor, out var preparation)) return;
        actor.EquipmentTemporalState.PreparedMovements.Remove(preparation.GroupId.ToString());
        actor.EquipmentTemporalState.PreparedMovementLastConsumedAction[preparation.GroupId.ToString()] = actor.EquipmentTemporalState.NormalActionSerial;
        Vector2I start = actor.GetAnchorCoord();
        var result = _movement_service.MoveUnitAlongValidatedPathTyped(actor, plan.Path, plan.FinalCoord,
            batch, BattleMovementFacingPolicy.FollowPath, specialStep: BattleSpecialStepKind.PreparedMovement);
        batch.AddMovement(actor.unit_id, result.ExecutedPath, result.ExecutedFacings,
            result.ExecutedFacingLocks, result.BarrierPassages);
        batch.AddChangedUnitId(actor.unit_id);
        foreach (var anchor in plan.Path)
            foreach (var coord in _grid_service.GetUnitTargetCoords(actor, anchor)) batch.AddChangedCoord(coord);
        if (actor.IsAlive() && actor.GetAnchorCoord() != start)
            EmitContingencyPositionChanged(actor, start, actor.GetAnchorCoord(), AllocateContingencySourceEventId("position_changed"));
        batch.AddLogLine($"{actor.display_name} 预备移动 {System.Math.Max(result.ExecutedPath.Count - 1, 0)} 格；不消耗 AP 或普通移动点。");
        BattlePreparedMovementRules.Reconcile(_state);
    }
}
