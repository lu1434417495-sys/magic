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
    string DisabledReason = "", bool HasOpportunity = false,
    string ActionLabel = "", string SkipLabel = "", string TooltipText = "",
    string ChoosingHintText = "", string ChoosingEmptyHintText = "") : IBattlePresentationSnapshotValue
{
    internal static BattleHudBonusStepSnapshot Empty { get; } = new(false, false, false, "", Array.Empty<BattleHudBonusStepChoice>());
    public IReadOnlyDictionary<string, object> CanonicalFacts => BattlePresentationSnapshotFacts.Map(
        ("visible", Visible), ("choosing", Choosing), ("enabled", Enabled), ("actor_id", ActorId), ("choices", Choices),
        ("cooldown_remaining_tu", CooldownRemainingTu), ("disabled_reason", DisabledReason), ("has_opportunity", HasOpportunity),
        ("action_label", ActionLabel ?? ""), ("skip_label", SkipLabel ?? ""),
        ("tooltip_text", TooltipText ?? ""), ("choosing_hint_text", ChoosingHintText ?? ""),
        ("choosing_empty_hint_text", ChoosingEmptyHintText ?? ""));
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
        string actionName = ResolveBonusStepDisplayLabel(anchor);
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
            choices.Add(new(command.target_coord, $"向{direction}{actionName} {distance} 格",
                _context?.PreviewBattleCommand(command)?.allowed == true));
        }
        bool hasOpportunity = state.BonusStep != null;
        string reason = hasOpportunity
            ? choices.Any(c => c.Allowed) ? "" : $"当前没有合法{actionName}落点，可跳过。"
            : cooldown > 0 ? $"{actionName}冷却剩余 {cooldown} TU。" : "需要本次正常行动的基础或已学近战主段真实命中。";
        string buttonLabel = cooldown > 0 && !hasOpportunity
            ? $"{actionName} · {cooldown} TU"
            : $"{actionName} · 0 AP";
        string skipLabel = $"跳过{actionName}";
        string tooltipText = !string.IsNullOrEmpty(reason)
            ? reason
            : $"选择远离命中目标的{actionName}落点（也可直接点击棋盘高亮落点）";
        string choosingHint = $"{actionName}：点击棋盘高亮落点或右侧“{actionName}”菜单；Enter / Esc 跳过。";
        string choosingEmptyHint = $"当前没有合法{actionName}落点；Enter / Esc 或点击“{skipLabel}”继续。";
        return new(true, state.PhaseKind == BattlePhaseKind.ChoosingBonusStep, enabled, actor.unit_id,
            choices.AsReadOnly(), cooldown, reason, hasOpportunity,
            ActionLabel: buttonLabel,
            SkipLabel: skipLabel,
            TooltipText: tooltipText,
            ChoosingHintText: choosingHint,
            ChoosingEmptyHintText: choosingEmptyHint);
    }

    private string ResolveBonusStepDisplayLabel(BattleEquipmentAbilitySourceReadView anchor)
    {
        if (anchor?.AbilityIds != null)
        {
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                GetEquipmentAbilityBindings();
            IReadOnlyDictionary<StringName, TraitDefinition> traits =
                _context?.GetTraitDefinitions();
            if (bindings != null && traits != null)
            {
                foreach (StringName bindingId in anchor.AbilityIds)
                {
                    if (bindings.TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding)
                        && !BattleHudFormatting.IsEmpty(binding?.TraitId)
                        && traits.TryGetValue(binding.TraitId, out TraitDefinition trait)
                        && !string.IsNullOrWhiteSpace(trait?.DisplayName))
                    {
                        return trait.DisplayName.Trim();
                    }
                }
            }
        }
        return "追加位移";
    }
}
