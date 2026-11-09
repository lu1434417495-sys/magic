using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattlePreparedMovementChoice(Vector2I Coord, int Distance, bool Enabled, string Reason)
    : IBattlePresentationSnapshotValue
{
    public IReadOnlyDictionary<string, object> CanonicalFacts => BattlePresentationSnapshotFacts.Map(
        ("coord", Coord), ("distance", Distance), ("enabled", Enabled), ("reason", Reason ?? ""));
}

internal sealed record BattlePreparedMovementView(bool Visible, bool Enabled, StringName ActorId,
    StringName TargetUnitId, string TargetDisplayName, int RemainingTu, string Reason,
    IReadOnlyList<BattlePreparedMovementChoice> Choices) : IBattlePresentationSnapshotValue
{
    internal static BattlePreparedMovementView Empty { get; } = new(false, false, "", "", "", 0, "",
        Array.Empty<BattlePreparedMovementChoice>());
    public IReadOnlyDictionary<string, object> CanonicalFacts => BattlePresentationSnapshotFacts.Map(
        ("visible", Visible), ("enabled", Enabled), ("actor_id", ActorId), ("target_unit_id", TargetUnitId),
        ("target_display_name", TargetDisplayName ?? ""), ("remaining_tu", RemainingTu),
        ("reason", Reason ?? ""), ("choices", Choices));
}

public sealed partial class BattleHudAdapter
{
    private BattlePreparedMovementView BuildPreparedMovementDock(BattleState state, BattleUnitState actor)
    {
        if (state == null || actor == null || actor.ControlModeKind != BattleUnitControlMode.Manual
            || !BattlePreparedMovementRules.TryGetPreparation(state, actor, out var preparation))
            return BattlePreparedMovementView.Empty;
        using var grid = new BattleGridService();
        BattleUnitState target = state.GetUnit(preparation.TargetUnitId);
        bool observed = target != null && BattleObservationRules.ResolveForFaction(
            state, grid, actor.faction_id, target).IsVisible;
        bool acting = IsManualUnitActing(state, actor);
        var choices = new List<BattlePreparedMovementChoice>();
        foreach (BattleCommand command in BattlePreparedMovementRules.Candidates(state, actor))
        {
            var plan = BattlePreparedMovementRules.BuildPlan(state, grid, actor, command.target_coord, observed: true);
            BattlePreview preview = _context?.PreviewBattleCommand(command);
            bool allowed = preview?.allowed == true;
            string reason = preview?.LogLinesTyped?.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))
                ?? plan.Message ?? "";
            choices.Add(new(command.target_coord, plan.Distance, acting && allowed, reason));
        }
        bool enabled = acting && choices.Any(choice => choice.Enabled);
        string unavailable = !acting ? "等待自身正常行动。"
            : !observed ? "指定目标当前不可观察。"
            : enabled ? "0 AP · 不推进 TU · 可忽略；结束正常行动后失效。"
            : "当前没有合法登船落点；可继续其他行动或直接结束。";
        return new(true, enabled, actor.unit_id, observed ? target.unit_id : new StringName(""),
            observed ? target.display_name : "未观察目标",
            Math.Max(preparation.ExpiresAtTu - (state.timeline?.current_tu ?? 0), 0), unavailable,
            choices.AsReadOnly());
    }
}
