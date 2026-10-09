using Godot;

internal partial class BattleMovementService
{
    internal BattleRearAttackPlan BuildRearAttackPlan(
        BattleUnitReadView source, BattleUnitReadView target, SkillDefinition skill) =>
        BattleRearAttackRules.BuildPlan(State, GridService, source, target, skill, IsMovementBlocked(source));

    internal bool ExecuteRearAttackLanding(
        BattleUnitState source, BattleUnitState target, SkillDefinition skill,
        BattleRearAttackPlan committedPlan, BattleEventBatch batch, System.Action landingCompleted = null)
    {
        BattleRearAttackPlan current = BattleRearAttackRules.BuildPlan(State, GridService,
            source, target, skill, IsMovementBlocked(source), committedPlan?.Destination);
        if (committedPlan?.Allowed != true || !current.Allowed
            || current.Origin != committedPlan.Origin || current.Destination != committedPlan.Destination)
        {
            AppendLog(batch, "切入攻击的落点已失效，后续攻击取消；已支付费用与冷却不返还。");
            return false;
        }
        if (current.Destination == current.Origin)
        {
            landingCompleted?.Invoke();
            return true;
        }
        var previousCoords = CloneCoords(source.GetOccupiedCoordsReadViewTyped());
        if (!GridService.MoveUnitForce(State, source, current.Destination)) return false;
        landingCompleted?.Invoke();
        batch?.AddChangedUnitId(source.unit_id);
        AppendChangedCoords(batch, previousCoords);
        AppendChangedUnitCoords(batch, source);
        string side = BattleRearAttackRules.SideLabel(BattleFacingRules.GetAttackSide(source, target));
        AppendLog(batch, $"{source.display_name} 切入目标{side} ({current.Destination.X}, {current.Destination.Y})。");
        _runtime?.EmitContingencyPositionChanged(source, current.Origin, current.Destination,
            _runtime.AllocateContingencySourceEventId("position_changed"));
        // Once landed, validate the actual attack position without selecting another
        // preferred position from the new origin or granting a second blink.
        BattleRearAttackPlan afterReaction = BattleRearAttackRules.BuildPlan(State, GridService,
            source, target, skill, movementBlocked: true, requiredDestination: current.Destination);
        return afterReaction.Allowed && afterReaction.Destination == source.GetAnchorCoord()
            && source.GetAnchorCoord() == current.Destination;
    }
}
