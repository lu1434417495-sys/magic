using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentHuntPresentation
{
    internal static BattleHuntDesignationPreview Preview(BattleState state, BattleGridService grid,
        BattleUnitState source, BattleUnitState target, StringName skill, int apCost)
    {
        var definition = BattleEquipmentHuntRules.FindDesignateProfile(state, source, skill);
        if (definition == null || !BattleEquipmentHuntRules.CanDesignate(state, grid, source, target, definition)) return null;
        int duration = Math.Max(BattleEquipmentHuntRules.DesignationExpiresAtTu(state, source, definition)
            - BattleObservationRules.Now(state), 0);
        var current = BattleEquipmentHuntRules.GetActiveMark(state, source, definition.LogicalGroupId);
        // This is a readiness benefit. Future damage or a future kill is not earned now.
        bool useful = current == null || (current.TargetUnitId == target.unit_id
            && current.ExpiresAtTu - BattleObservationRules.Now(state) <= Math.Max(source.GetActionThresholdTyped(), 1));
        return new(definition.LogicalGroupId, target.unit_id, duration, apCost, useful);
    }

    internal static string Summary(BattleState state, BattleUnitState source)
    {
        if (state == null || source == null) return "";
        var profiles = BattleEquipmentHuntRules.GetActiveProfiles(state, source);
        var parts = new List<string>();
        using var grid = new BattleGridService();
        foreach (var group in profiles.Where(p => p.Profile.DesignateSkillId != "")
            .Select(p => p.Profile.LogicalGroupId).Distinct())
        {
            var mark = state.GetEquipmentTargetMarksTyped().FirstOrDefault(m => m.SourceUnitId == source.unit_id
                && m.LogicalGroupId == group && m.ExpiresAtTu > BattleObservationRules.Now(state));
            if (mark != null)
            {
                var prey = state.GetUnit(mark.TargetUnitId);
                var progress = BattleEquipmentHuntRules.GetProgress(state, source, group);
                bool known = prey != null && BattleObservationRules.ResolveForFaction(state, grid,
                    source.faction_id, prey, revealDefeated: false).CanTarget;
                if (progress.Capacity > 0)
                    known &= BattleObservationRules.CanPersonallyObserve(state, grid, source, prey);
                parts.Add(known ? $"猎物：{prey.display_name} · {mark.ExpiresAtTu - BattleObservationRules.Now(state)} TU"
                    : "猎物已失去视野");
                int armorBonus = known ? BattleEquipmentHuntRules.ArmorClassBonus(state, grid, source, prey) : 0;
                if (armorBonus > 0)
                    parts.Add($"来自可观察猎物的攻击：条件 AC +{armorBonus}");
                if (progress.Capacity > 0)
                {
                    parts.Add($"缉捕 {progress.Points}/{progress.Capacity}");
                    bool suppression = profiles.Any(p => p.Profile.LogicalGroupId == group
                        && p.Profile.RequiredProgress > 0 && progress.Points >= p.Profile.RequiredProgress);
                    parts.Add(suppression ? "八件压制已激活" : "八件压制未激活");
                    parts.Add($"武器本行动 +1：{(progress.WeaponCreditUsedThisAction ? "已领（满池溢出不保留）" : "未领")}");
                    parts.Add($"本人控制本目标 +2：{(progress.ControlCreditUsedForTarget ? "已领" : "未领")}");
                    if (progress.CaptureLimit > 0)
                        parts.Add($"收网余 {Math.Max(progress.CaptureLimit - progress.CapturesUsed, 0)}/{progress.CaptureLimit} 战"
                            + $" · 本目标{(progress.CaptureUsedForTarget ? "已用" : "余 1 次")}");
                }
            }
            if (source.EquipmentTemporalState.RetargetTokens.TryGetValue(group, out var token))
            {
                parts.Add(BattleEquipmentRetargetRules.CanUse(state, source, group)
                    ? "接猎凭证：锁定 0 AP" : "接猎凭证：待下次正常行动");
                if (token.Policy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry)
                    parts.Add($"转标沿旧期限余 {Math.Max(token.OriginalMarkExpiresAtTu - BattleObservationRules.Now(state), 0)} TU"
                        + (token.ExpiresAfterNextNormalAction
                            ? (source.EquipmentTemporalState.NormalActionSerial > token.GeneratedActionSerial
                                ? " · 本正常行动结束前 · 新标 P=0"
                                : " · 本行动或紧接下一正常行动结束前 · 新标 P=0") : ""));
            }
        }
        return string.Join(" · ", parts);
    }
}
