using System;
using System.Collections.Generic;
using System.Linq;

public sealed partial class BattleHudAdapter
{
    internal string BuildBattleResourceSummary(BattleState state, BattleUnitState unit, bool includeActions = false)
    {
        var parts = new List<string>();
        foreach (var group in BattleEquipmentResourceRules.EnumerateViews(state, unit, GetEquipmentAbilityBindings())
            .GroupBy(view => view.Key))
        {
            BattleEquipmentResourceActionView view = group.First();
            string label = ResolveResourceDisplayName(view.Profile);
            string shortLabel = ResolveShortResourceLabel(label);
            string gainVerb = ResolveProfileGainVerb(view.Binding, view.Profile);
            parts.Add($"{label} {view.Amount}/{view.Capacity}");
            if (view.FormRemainingTu > 0) parts.Add($"过载余 {view.FormRemainingTu} TU");
            if (view.CoolingRemainingTu > 0)
                parts.Add($"散热余 {view.CoolingRemainingTu} TU：暂停承伤产{shortLabel}，仍可{gainVerb}和消耗{label}");
            else
                parts.Add(view.NextGainRemainingTu > 0 ? $"承伤产{shortLabel}余 {view.NextGainRemainingTu} TU" : $"承伤产{shortLabel}就绪");
            if (!includeActions) continue;
            foreach (BattleEquipmentResourceActionView action in group)
                parts.Add($"{ResolveBattleResourceActionLabel(action)}：{FormatBattleResourceCost(action)}"
                    + (action.CooldownRemainingTu > 0 ? $" · 冷却 {action.CooldownRemainingTu} TU" : ""));
        }
        return string.Join(" · ", parts);
    }

    private static string ResolveResourceDisplayName(EquipmentBattleResourceProfileDefinition profile) =>
        !string.IsNullOrWhiteSpace(profile?.DisplayName) ? profile.DisplayName.Trim() : "战斗资源";

    private static string ResolveShortResourceLabel(string resourceName) =>
        !string.IsNullOrEmpty(resourceName) ? resourceName.Substring(0, 1) : "源";

    private string ResolveGrantedActionSkillDisplayName(
        EquipmentAbilityBindingDefinition binding,
        Godot.StringName grantedActionId
    )
    {
        if (binding?.GrantedActions == null)
            return "";
        var grant = binding.GrantedActions.FirstOrDefault(g => g?.GrantedActionId == grantedActionId);
        if (grant == null || BattleHudFormatting.IsEmpty(grant.SkillId))
            return "";
        SkillDefinition skill = BattleHudFormatting.GetSkillDefinition(
            BattleHudFormatting.GetSkillDefinitions(_context),
            grant.SkillId
        );
        return !string.IsNullOrWhiteSpace(skill?.DisplayName) ? skill.DisplayName.Trim() : "";
    }

    private string ResolveProfileGainVerb(
        EquipmentAbilityBindingDefinition binding,
        EquipmentBattleResourceProfileDefinition profile
    )
    {
        EquipmentBattleResourceActionDefinition gainAction = profile?.Actions?.FirstOrDefault(
            a => a?.Kind == EquipmentBattleResourceActionKind.Gain
        );
        if (gainAction != null)
        {
            string skillName = ResolveGrantedActionSkillDisplayName(binding, gainAction.GrantedActionId);
            if (!string.IsNullOrEmpty(skillName))
            {
                if (skillName.StartsWith("手动", StringComparison.Ordinal) && skillName.Length > 2)
                    return skillName.Substring(2);
                return skillName;
            }
        }
        return "充能";
    }

    private string ResolveGuardNoun(
        EquipmentAbilityBindingDefinition binding,
        EquipmentBattleResourceProfileDefinition profile,
        EquipmentBattleResourceActionDefinition guardAction,
        string resourceName
    )
    {
        if (guardAction != null)
        {
            string skillName = ResolveGrantedActionSkillDisplayName(binding, guardAction.GrantedActionId);
            if (!string.IsNullOrEmpty(skillName))
            {
                if (!string.IsNullOrEmpty(resourceName)
                    && skillName.StartsWith(resourceName, StringComparison.Ordinal)
                    && skillName.Length > resourceName.Length)
                {
                    return skillName.Substring(resourceName.Length);
                }
                return skillName;
            }
        }
        return "防护";
    }

    private string ResolveBattleResourceActionLabel(BattleEquipmentResourceActionView view)
    {
        if (view?.Action != null)
        {
            string skillName = ResolveGrantedActionSkillDisplayName(view.Binding, view.Action.GrantedActionId);
            if (!string.IsNullOrEmpty(skillName))
                return skillName;
        }
        return view?.Action?.Kind switch
        {
            EquipmentBattleResourceActionKind.Gain => "充能",
            EquipmentBattleResourceActionKind.TemporaryHitPoints => "防护",
            EquipmentBattleResourceActionKind.MovementPreparation => "移动准备",
            EquipmentBattleResourceActionKind.Damage => "释放",
            EquipmentBattleResourceActionKind.Overdrive => "过载",
            _ => "资源动作",
        };
    }

    private static string FormatBattleResourceCost(BattleEquipmentResourceActionView view)
    {
        string resourceName = ResolveResourceDisplayName(view?.Profile);
        return view.BaseCost != view.EffectiveCost
            ? $"{view.BaseCost}→{view.EffectiveCost} {resourceName}"
            : $"{view.EffectiveCost} {resourceName}";
    }

    internal static BattleHudSkillSlotState ApplyBattleResourceSlotState(BattleHudSkillSlotState state, BattleEquipmentResourceActionView view)
    {
        if (view == null) return state;
        string cost = FormatBattleResourceCost(view);
        int cooldown = Math.Max(state.Cooldown, view.CooldownRemainingTu);
        return state with { FooterText = state.FooterText + " · " + cost, Cooldown = cooldown };
    }

    internal string BuildBattleResourceTooltip(BattleUnitState unit, BattleEquipmentResourceActionView view)
    {
        if (view == null) return "";
        string resourceName = ResolveResourceDisplayName(view.Profile);
        string shortLabel = ResolveShortResourceLabel(resourceName);
        string gainVerb = ResolveProfileGainVerb(view.Binding, view.Profile);
        EquipmentBattleResourceActionDefinition guardAction = view.Action.Kind == EquipmentBattleResourceActionKind.TemporaryHitPoints
            ? view.Action
            : view.Profile?.Actions?.FirstOrDefault(a => a?.Kind == EquipmentBattleResourceActionKind.TemporaryHitPoints);
        string guardNoun = ResolveGuardNoun(view.Binding, view.Profile, guardAction, resourceName);
        var parts = new List<string>
        {
            $"{resourceName} {view.Amount}/{view.Capacity} · {FormatBattleResourceCost(view)}（AP 不减费）",
            $"动作冷却 {view.CooldownRemainingTu} TU / {view.Action.CooldownTu} TU",
        };
        switch (view.Action.Kind)
        {
            case EquipmentBattleResourceActionKind.Gain:
                parts.Add($"本次实际增加 {Math.Min(view.Action.GainAmount, Math.Max(view.Capacity - view.Amount, 0))} {resourceName}；过载与散热期间仍可{gainVerb}。");
                break;
            case EquipmentBattleResourceActionKind.TemporaryHitPoints:
                parts.Add(view.GuardRange > 0
                    ? $"高{shortLabel}{guardNoun}：自身或 {view.GuardRange} 格友方"
                    : $"基础{guardNoun}：仅自身");
                parts.Add($"授予 {view.GuardAmount} 临时生命，持续 {view.Action.DurationTu} TU；同池取较高值，不相加。");
                parts.Add($"自身当前剩余 {unit?.GetTemporaryHitPointStateTyped(_context?.GetBattleState()?.timeline?.current_tu ?? 0).Remaining ?? 0} 临时生命；目标预览显示实际替换量与期限。");
                break;
            case EquipmentBattleResourceActionKind.MovementPreparation:
                parts.Add($"下一次正常行动移动 +{view.Action.MoveBonus}，不是当前移动点。");
                break;
            case EquipmentBattleResourceActionKind.Overdrive:
                parts.Add($"启动后余量 {Math.Max(view.Amount - view.EffectiveCost, 0)}；形态持续 {view.Profile.FormDurationTu} TU，结束后散热 {view.Profile.CoolingDurationTu} TU。");
                parts.Add($"{resourceName}动作资源费用减 {view.Profile.FormCostReduction}，最低 {view.Profile.MinimumCost}；AP 与冷却不变。形态临时生命与{guardNoun}共用一个池。");
                break;
        }
        if (view.FormRemainingTu > 0) parts.Add($"过载余 {view.FormRemainingTu} TU。");
        if (view.CoolingRemainingTu > 0) parts.Add($"散热余 {view.CoolingRemainingTu} TU：暂停承伤产{shortLabel}，仍可{gainVerb}和消耗{resourceName}。");
        return string.Join("\n", parts) + "\n\n";
    }
}
