using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleHudAdapter
{
    internal IReadOnlyDictionary<Vector2I, string> BuildRevivalTargetBadges(
        StringName selectedSkillId, IReadOnlyCollection<Vector2I> validCoords)
    {
        BattleState state = _context?.GetBattleState();
        var badges = new Dictionary<Vector2I, string>();
        if (state == null || validCoords == null
            || !GetSkillDefinitions().TryGetValue(selectedSkillId, out SkillDefinition skill)
            || skill.CombatProfile == null
            || !skill.CombatProfile.EffectDefinitions.Concat(skill.CombatProfile.CastVariants
                .SelectMany(variant => variant.EffectDefinitions)).Any(effect => effect?.HealFatalDeadOnly == true))
            return badges;
        var valid = new HashSet<Vector2I>(validCoords);
        foreach (StringName id in state.GetUnitIdsTyped(sorted: true))
        {
            BattleUnitState unit = state.GetUnit(id);
            if (unit?.IsAlive() != false) continue;
            foreach (Vector2I coord in unit.GetOccupiedCoordsReadViewTyped())
                if (valid.Contains(coord) && !badges.ContainsKey(coord)) badges[coord] = "可复起 · " + FormatUnitName(unit, "友方");
        }
        return badges;
    }

    private readonly record struct HealingPreviewSummary(string Text, int MinimumHealing,
        int MaximumHealing, bool Revives, int ReviveRecoveryDelayTu);

    private static BattleUnitState FindHealingHoverTarget(BattleState state, Vector2I coord, BattlePreview preview)
    {
        foreach (BattleHealingPreviewEntry entry in preview?.HealingPreviews ?? Array.Empty<BattleHealingPreviewEntry>())
        {
            if (entry == null) continue;
            BattleUnitState target = state?.GetUnit(entry.TargetUnitId);
            if (entry.Revives && target != null && target.OccupiesCoord(coord))
                return target;
        }
        return null;
    }

    private static HealingPreviewSummary BuildHealingPreviewSummary(BattleState state,
        BattlePreview preview, StringName hoveredUnitId)
    {
        BattleHealingPreviewEntry[] entries = (preview?.HealingPreviews ?? Array.Empty<BattleHealingPreviewEntry>())
            .Where(entry => entry != null).GroupBy(entry => entry.TargetUnitId)
            .Select(group => new BattleHealingPreviewEntry(group.Key,
                group.Sum(entry => entry.MinimumHealing), group.Sum(entry => entry.MaximumHealing),
                group.Any(entry => entry.Revives),
                group.SelectMany(entry => entry.CleansedStatusIds).Distinct().ToArray(),
                group.SelectMany(entry => entry.ProtectedStatusIds).Distinct().ToArray(),
                group.Max(entry => entry.ReviveRecoveryDelayTu))).ToArray();
        if (entries.Length == 0) return new("", 0, 0, false, 0);
        var lines = new List<string>();
        BattleHealingPreviewEntry hovered = null;
        foreach (BattleHealingPreviewEntry entry in entries)
        {
            if (entry == null) continue;
            if (entry.TargetUnitId == hoveredUnitId) hovered = entry;
            string name = FormatUnitName(state?.GetUnit(entry.TargetUnitId), entry.TargetUnitId.ToString());
            var effects = new List<string>();
            string amount = entry.MinimumHealing == entry.MaximumHealing
                ? entry.MaximumHealing.ToString() : $"{entry.MinimumHealing}–{entry.MaximumHealing}";
            if (entry.Revives)
            {
                effects.Add($"复起 {amount} HP");
                if (entry.ReviveRecoveryDelayTu > 0)
                    effects.Add($"正常等待（行动阈值 {entry.ReviveRecoveryDelayTu} TU）");
            }
            else effects.Add($"有效治疗 +{amount}");
            if (entry.CleansedStatusIds.Count > 0)
                effects.Add("净化：" + FormatHealingStatusLabels(entry.CleansedStatusIds));
            if (entry.ProtectedStatusIds.Count > 0)
                effects.Add("保留受保护状态：" + FormatHealingStatusLabels(entry.ProtectedStatusIds));
            lines.Add(name + "：" + string.Join(" · ", effects));
        }
        string text = (entries.Length > 1 ? $"治疗与净化 · {entries.Length} 名友方\n" : "") + string.Join("\n", lines);
        return new(text, hovered?.MinimumHealing ?? 0, hovered?.MaximumHealing ?? 0,
            hovered?.Revives ?? false, hovered?.ReviveRecoveryDelayTu ?? 0);
    }

    private static string FormatHealingStatusLabels(IReadOnlyList<StringName> ids)
    {
        var names = new List<string>();
        foreach (StringName id in ids) names.Add(BattleStatusSemanticTable.GetDisplayLabel(id));
        return string.Join("、", names);
    }
}
