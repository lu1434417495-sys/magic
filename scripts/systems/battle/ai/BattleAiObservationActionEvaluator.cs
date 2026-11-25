using System;
using Godot;

internal sealed class BattleAiObservationActionEvaluator
{
    internal BattleAiDecision Evaluate(BattleAiContext context)
    {
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (!view.IsValid || context.unit_state?.IsAlive() != true
            || context.unit_state.GetCurrentAp() < 1 || context.preview_command_callback == null) return null;
        var actor = context.unit_state;
        Vector2I? clue = null;
        int latest = -1;
        foreach (var target in BattleAiSanitizedEvalBridge.GetUnits(view))
        {
            if (target.faction_id == actor.faction_id || !target.IsAlive()) continue;
            if (BattleAiSanitizedEvalBridge.CanTarget(view, context.grid_service, actor, target)) return null;
        }
        foreach (var memory in context.ObservationClues)
            if (memory.ObservedAtTu >= latest) { clue = memory.Coord; latest = memory.ObservedAtTu; }
        if (!clue.HasValue) return null;
        int distance = BattleGridDistanceService.GetDistance(actor.GetAnchorCoord(), clue.Value);
        if (distance <= 6)
        {
            var command = new BattleCommand { CommandKind = BattleCommandKind.Search, unit_id = actor.unit_id };
            if (context.preview_command_callback(command)?.allowed == true)
                return new() { command = command, action_id = "observe_search", reason_text = "搜索最后已知位置附近的敌人。" };
        }

        BattleCommand best = null;
        int bestDistance = distance;
        foreach (BattleCellReadView cell in view.Cells())
        {
            int candidateDistance = BattleGridDistanceService.GetDistance(cell.Coord, clue.Value);
            if (candidateDistance >= bestDistance) continue;
            var command = new BattleCommand { CommandKind = BattleCommandKind.Move, unit_id = actor.unit_id,
                target_coord = cell.Coord };
            if (context.preview_command_callback(command)?.allowed != true) continue;
            best = command;
            bestDistance = candidateDistance;
        }
        return best == null ? null : new BattleAiDecision { command = best,
            action_id = "observe_investigate", reason_text = "向最后已知位置推进。" };
    }
}
