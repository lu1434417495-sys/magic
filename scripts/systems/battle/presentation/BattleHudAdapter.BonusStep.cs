using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleHudBonusStepChoice(Vector2I Destination, string Label, bool Allowed)
    : IBattlePresentationSnapshotValue
{
    public IReadOnlyDictionary<string, object> CanonicalFacts => BattlePresentationSnapshotFacts.Map(
        ("destination", Destination), ("label", Label), ("allowed", Allowed));
}

internal sealed record BattleHudBonusStepSnapshot(bool Visible, bool Choosing, bool Enabled,
    StringName ActorId, IReadOnlyList<BattleHudBonusStepChoice> Choices, int CooldownRemainingTu = 0,
    string DisabledReason = "", bool HasOpportunity = false) : IBattlePresentationSnapshotValue
{
    internal static BattleHudBonusStepSnapshot Empty { get; } = new(false, false, false, "", Array.Empty<BattleHudBonusStepChoice>());
    public IReadOnlyDictionary<string, object> CanonicalFacts => BattlePresentationSnapshotFacts.Map(
        ("visible", Visible), ("choosing", Choosing), ("enabled", Enabled), ("actor_id", ActorId), ("choices", Choices),
        ("cooldown_remaining_tu", CooldownRemainingTu), ("disabled_reason", DisabledReason), ("has_opportunity", HasOpportunity));
}

public sealed partial class BattleHudAdapter
{
    private BattleHudBonusStepSnapshot BuildBonusStepDock(BattleState state, BattleUnitState actor)
    {
        if (state == null || actor == null)
            return BattleHudBonusStepSnapshot.Empty;
        var source = BattleEquipmentStealthRules.ActiveSources(actor)
            .Where(s => s.Profile.Operation == EquipmentStealthOperationKind.BonusStep && s.Profile.BonusStep != null)
            .OrderByDescending(s => s.Profile.BonusStep.MaxDistance)
            .ThenByDescending(s => s.Profile.BonusStep.SmokeDurationTu)
            .ThenBy(s => s.Key, StringComparer.Ordinal).FirstOrDefault();
        if (source == null && state.BonusStep == null && state.PhaseKind != BattlePhaseKind.ChoosingBonusStep)
            return BattleHudBonusStepSnapshot.Empty;
        var anchor = source == null ? null : actor.GetEquipmentAbilitySourcesReadViewTyped().FirstOrDefault(s =>
            s?.AbilityIds != null && s.AbilityIds.Any(binding => $"{s.EffectiveInstanceKey}::{binding}" == source.OwnerKey));
        int cooldown = anchor == null ? 0 : state.GetEquipmentPeriodCooldownRemainingTu(
            BattleEquipmentUsageOwnerKey.EquipmentInstance(anchor.SourceEquipmentInstanceId), source.Profile.UsageGroupId,
            state.timeline?.current_tu ?? 0);
        bool enabled = actor.ControlModeKind == BattleUnitControlMode.Manual
            && state.ModalStateKind == BattleModalStateKind.None
            && (state.BonusStep != null || state.PhaseKind == BattlePhaseKind.ChoosingBonusStep);
        var choices = new List<BattleHudBonusStepChoice>();
        foreach (var command in BattleBonusStepRules.Candidates(state, actor))
        {
            Vector2I delta = command.target_coord - actor.GetAnchorCoord();
            int distance = Math.Abs(delta.X) + Math.Abs(delta.Y);
            string direction = delta.X > 0 ? "东" : delta.X < 0 ? "西" : delta.Y > 0 ? "南" : "北";
            choices.Add(new(command.target_coord, $"向{direction}撤步 {distance} 格",
                _context?.PreviewBattleCommand(command)?.allowed == true));
        }
        string reason = state.BonusStep != null
            ? choices.Any(c => c.Allowed) ? "" : "当前没有合法撤步落点，可跳过。"
            : cooldown > 0 ? $"撤步冷却剩余 {cooldown} TU。" : "需要本次正常行动的基础或已学近战主段真实命中。";
        return new(true, state.PhaseKind == BattlePhaseKind.ChoosingBonusStep, enabled, actor.unit_id,
            choices.AsReadOnly(), cooldown, reason, state.BonusStep != null);
    }
}
