using System;
using System.Collections.Generic;
using System.Linq;

public sealed partial class BattleHudAdapter
{
    private string BuildBattleResourceSummary(BattleState state, BattleUnitState unit, bool includeActions = false)
    {
        var parts = new List<string>();
        foreach (var group in BattleEquipmentResourceRules.EnumerateViews(state, unit, GetEquipmentAbilityBindings())
            .GroupBy(view => view.Key))
        {
            BattleEquipmentResourceActionView view = group.First();
            string label = view.Profile.DisplayName;
            parts.Add($"{label} {view.Amount}/{view.Capacity}");
            if (view.FormRemainingTu > 0) parts.Add($"过载余 {view.FormRemainingTu} TU");
            if (view.CoolingRemainingTu > 0)
                parts.Add($"散热余 {view.CoolingRemainingTu} TU：暂停承伤产压，仍可装填和消耗压力");
            else
                parts.Add(view.NextGainRemainingTu > 0 ? $"承伤产压余 {view.NextGainRemainingTu} TU" : "承伤产压就绪");
            if (!includeActions) continue;
            foreach (BattleEquipmentResourceActionView action in group)
                parts.Add($"{BattleResourceActionLabel(action.Action.Kind)}：{FormatBattleResourceCost(action)}"
                    + (action.CooldownRemainingTu > 0 ? $" · 冷却 {action.CooldownRemainingTu} TU" : ""));
        }
        return string.Join(" · ", parts);
    }

    private static string BattleResourceActionLabel(EquipmentBattleResourceActionKind kind) => kind switch
    {
        EquipmentBattleResourceActionKind.Gain => "装填",
        EquipmentBattleResourceActionKind.TemporaryHitPoints => "护板",
        EquipmentBattleResourceActionKind.MovementPreparation => "推进",
        EquipmentBattleResourceActionKind.Damage => "排放",
        EquipmentBattleResourceActionKind.Overdrive => "过载",
        _ => "资源动作",
    };

    private static string FormatBattleResourceCost(BattleEquipmentResourceActionView view) =>
        view.BaseCost != view.EffectiveCost
            ? $"{view.BaseCost}→{view.EffectiveCost} {view.Profile.DisplayName}"
            : $"{view.EffectiveCost} {view.Profile.DisplayName}";

    private static SkillSlotState ApplyBattleResourceSlotState(SkillSlotState state, BattleEquipmentResourceActionView view)
    {
        if (view == null) return state;
        string cost = FormatBattleResourceCost(view);
        int cooldown = Math.Max(state.Cooldown, view.CooldownRemainingTu);
        return state with { FooterText = state.FooterText + " · " + cost, Cooldown = cooldown };
    }

    private string BuildBattleResourceTooltip(BattleUnitState unit, BattleEquipmentResourceActionView view)
    {
        if (view == null) return "";
        var parts = new List<string>
        {
            $"{view.Profile.DisplayName} {view.Amount}/{view.Capacity} · {FormatBattleResourceCost(view)}（AP 不减费）",
            $"动作冷却 {view.CooldownRemainingTu} TU / {view.Action.CooldownTu} TU",
        };
        switch (view.Action.Kind)
        {
            case EquipmentBattleResourceActionKind.Gain:
                parts.Add($"本次实际增加 {Math.Min(view.Action.GainAmount, Math.Max(view.Capacity - view.Amount, 0))} {view.Profile.DisplayName}；过载与散热期间仍可装填。");
                break;
            case EquipmentBattleResourceActionKind.TemporaryHitPoints:
                parts.Add(view.GuardRange > 0 ? $"高压护板：自身或 {view.GuardRange} 格友方" : "基础护板：仅自身");
                parts.Add($"授予 {view.GuardAmount} 临时生命，持续 {view.Action.DurationTu} TU；同池取较高值，不相加。");
                parts.Add($"自身当前剩余 {unit?.GetTemporaryHitPointStateTyped(_context?.GetBattleState()?.timeline?.current_tu ?? 0).Remaining ?? 0} 临时生命；目标预览显示实际替换量与期限。");
                break;
            case EquipmentBattleResourceActionKind.MovementPreparation:
                parts.Add($"下一次正常行动移动 +{view.Action.MoveBonus}，不是当前移动点。");
                break;
            case EquipmentBattleResourceActionKind.Overdrive:
                parts.Add($"启动后余量 {Math.Max(view.Amount - view.EffectiveCost, 0)}；形态持续 {view.Profile.FormDurationTu} TU，结束后散热 {view.Profile.CoolingDurationTu} TU。");
                parts.Add($"工程动作资源费用减 {view.Profile.FormCostReduction}，最低 {view.Profile.MinimumCost}；AP 与冷却不变。形态临时生命与护板共用一个池。");
                break;
        }
        if (view.FormRemainingTu > 0) parts.Add($"过载余 {view.FormRemainingTu} TU。");
        if (view.CoolingRemainingTu > 0) parts.Add($"散热余 {view.CoolingRemainingTu} TU：暂停承伤产压，仍可装填和消耗压力。");
        return string.Join("\n", parts) + "\n\n";
    }
}
