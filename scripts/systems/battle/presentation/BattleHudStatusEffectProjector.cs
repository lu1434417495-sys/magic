using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleHudStatusEffectProjector
{
    internal static IReadOnlyList<BattleHudStatusEffectSnapshot> BuildStatusEffectSnapshots(
        BattleUnitState unitState,
        BattleState battleState = null
    )
    {
        var results = new List<BattleHudStatusEffectSnapshot>();
        if (unitState == null)
            return results.AsReadOnly();
        foreach (BattleStatusEffectState status in unitState.GetStatusEffectsTyped())
        {
            if (status == null || status.IsEmpty())
                continue;
            string label = BattleStatusSemanticTable.GetDisplayLabel(status);
            bool isDebuff = BattleStatusSemanticTable.IsHarmfulStatusEntry(status);
            results.Add(
                new BattleHudStatusEffectSnapshot(
                    status.status_id.ToString(),
                    label,
                    Mathf.Max(status.stacks, 0),
                    status.duration,
                    isDebuff,
                    BuildStatusEffectTooltip(label, status, isDebuff),
                    status.GetSourceContributionsTyped().Count
                )
            );
        }
        if (battleState != null)
        {
            results.AddRange(BuildCommandSupportStatusSnapshots(unitState, battleState));
            results.AddRange(BuildConcealmentStatusSnapshots(unitState, battleState));
            results.AddRange(BattleHudAdapter.BuildSpatialStatusSnapshots(unitState, battleState));
        }
        return results.AsReadOnly();
    }

    internal static IReadOnlyList<BattleHudStatusEffectSnapshot>
        BuildStatusEffectSnapshotsWithPredetermined(
            IBattleHudContext context,
            BattleUnitState unitState,
            BattleState battleState
        )
    {
        var results = new List<BattleHudStatusEffectSnapshot>(
            BuildStatusEffectSnapshots(unitState, battleState)
        );
        IReadOnlyList<BattlePredeterminedRollAssignmentView> assignments =
            context?.GetPredeterminedRollAssignments(unitState?.unit_id ?? "")
            ?? Array.Empty<BattlePredeterminedRollAssignmentView>();
        foreach (BattlePredeterminedRollAssignmentView assignment in assignments)
        {
            if (assignment == null || assignment.RemainingTu <= 0)
                continue;
            string kindLabel = assignment.CheckKind == PredeterminedCheckKind.Attack
                ? "攻击"
                : "豁免";
            results.Add(
                new BattleHudStatusEffectSnapshot(
                    $"predetermined_roll::{assignment.CheckKind}",
                    $"预兆 · {kindLabel} {assignment.NaturalRoll}",
                    1,
                    assignment.RemainingTu,
                    false,
                    $"下一次{kindLabel}：固定自然骰 {assignment.NaturalRoll}，剩余 {assignment.RemainingTu} TU。"
                )
            );
        }
        return results.AsReadOnly();
    }

    internal static IReadOnlyList<BattleHudStatusEffectSnapshot> BuildHoverStatusEffectSnapshots(
        IBattleHudContext context,
        BattleUnitState unitState,
        BattleState battleState
    )
    {
        var results = new List<BattleHudStatusEffectSnapshot>(
            BuildStatusEffectSnapshotsWithPredetermined(context, unitState, battleState)
        );
        IReadOnlyList<BattleEquipmentRangedMarkView> marks =
            context?.CollectEquipmentRangedMarksForTarget(unitState)
            ?? Array.Empty<BattleEquipmentRangedMarkView>();
        foreach (BattleEquipmentRangedMarkView mark in marks)
        {
            if (mark == null)
                continue;
            string displayName = string.IsNullOrWhiteSpace(mark.DisplayName)
                ? "远程标记"
                : mark.DisplayName;
            string damageText = FormatEquipmentRangedMarkDamage(mark);
            string damageTagLabel = BattleHudFormatting.FormatDamageTag(mark.DamageTag);
            BattleUnitState sourceUnit = BattleHudFormatting.GetUnit(battleState, mark.SourceUnitId);
            string sourceText = sourceUnit != null
                ? $"来源：{BattleHudFormatting.FormatUnitName(sourceUnit, "未知来源")}"
                : "未知来源";
            string extraDamagePart = string.IsNullOrEmpty(damageText)
                ? ""
                : string.IsNullOrEmpty(damageTagLabel)
                    ? $" · 追加 {damageText} 伤害"
                    : $" · 追加 {damageText} {damageTagLabel}伤害";
            results.Add(
                new BattleHudStatusEffectSnapshot(
                    $"equipment_ranged_mark::{mark.SourceUnitId}",
                    string.IsNullOrEmpty(damageText)
                        ? displayName
                        : $"{displayName} {damageText}",
                    1,
                    Math.Max(mark.RemainingTu, 0),
                    true,
                    $"下次被该来源的远程命令命中时消费{extraDamagePart} · 剩余 {Math.Max(mark.RemainingTu, 0)} TU · {sourceText}"
                )
            );
        }
        return results.AsReadOnly();
    }

    private static IReadOnlyList<BattleHudStatusEffectSnapshot> BuildCommandSupportStatusSnapshots(
        BattleUnitState unit,
        BattleState state
    )
    {
        var result = new List<BattleHudStatusEffectSnapshot>();
        int now = Math.Max(state?.timeline?.current_tu ?? 0, 0);
        foreach (
            KeyValuePair<string, BattleEquipmentCommandSupportPreparation> entry
            in unit.EquipmentTemporalState.CommandSupportPreparations
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
        )
        {
            BattleEquipmentCommandSupportPreparation preparation = entry.Value;
            if (
                preparation == null
                || preparation.TargetUnitId != unit.unit_id
                || preparation.ExpiresAtTu <= now
                || !BattleEquipmentCommandSupportRules.IsPreparationSourceActive(
                    state,
                    preparation
                )
            )
            {
                continue;
            }
            int remaining = preparation.ExpiresAtTu - now;
            (string label, string purpose) = preparation.Kind switch
            {
                EquipmentCommandSupportKind.Guard => (
                    "赦免准备",
                    "免疫下一次敌方主动命令造成的直接伤害包"
                ),
                EquipmentCommandSupportKind.Pursuit => (
                    "征伐准备",
                    "下一次普通主动武器命令命中后，对首个仍可攻击的命中目标追加一次标准武器攻击"
                ),
                _ => ("", ""),
            };
            if (label == "")
                continue;
            result.Add(
                new BattleHudStatusEffectSnapshot(
                    $"equipment_command_support::{entry.Key}",
                    label,
                    1,
                    remaining,
                    false,
                    $"{purpose}。触发一次后消耗，剩余 {remaining} TU。"
                )
            );
        }
        return result.AsReadOnly();
    }

    private static IReadOnlyList<BattleHudStatusEffectSnapshot> BuildConcealmentStatusSnapshots(
        BattleUnitState unit,
        BattleState state
    )
    {
        var result = new List<BattleHudStatusEffectSnapshot>();
        if (!unit.IsAlive() || unit.ConcealmentState == null)
            return result;
        int now = BattleObservationRules.Now(state);
        StringName playerFaction = BattleObservationRules.GetPlayerFaction(state);
        bool friendly = unit.faction_id == playerFaction;
        using var grid = new BattleGridService();
        if (!friendly)
        {
            if (
                BattleObservationRules.ResolveForFaction(state, grid, playerFaction, unit).Kind
                == BattleObservationKind.LocatedInvisible
            )
            {
                int remaining = unit.ConcealmentState.Observations.TryGetValue(
                    playerFaction,
                    out var memory
                )
                    ? Math.Max(memory.SearchLocatedUntilTu - now, 0)
                    : 0;
                result.Add(
                    new(
                        "observation::located",
                        "被定位（隐形）",
                        1,
                        remaining > 0 ? remaining : -1,
                        false,
                        "被定位（隐形）：可锁定，视觉攻击承受劣势。"
                            + (remaining > 0 ? $"搜索定位剩余 {remaining} TU。" : "近身感知定位。")
                    )
                );
            }
            return result;
        }

        void AddSource(BattleConcealmentSource source, string id, string label)
        {
            int remaining = Math.Max((source?.ExpiresAtTu ?? now) - now, 0);
            if (remaining > 0)
                result.Add(
                    new(
                        $"observation::{id}",
                        label,
                        1,
                        remaining,
                        false,
                        $"{label}：剩余 {remaining} TU。"
                    )
                );
        }
        AddSource(unit.ConcealmentState.Hidden, "hidden", "隐匿");
        AddSource(unit.ConcealmentState.Invisible, "invisible", "隐形");
        if (unit.ConcealmentState.Invisible?.ExpiresAtTu > now)
        {
            var factions = new HashSet<StringName>();
            foreach (var observer in state.AliveUnits())
                if (observer.faction_id != unit.faction_id)
                    factions.Add(observer.faction_id);
            int locatedCount = 0, longestRemaining = 0;
            foreach (var faction in factions)
            {
                if (
                    BattleObservationRules.ResolveForFaction(state, grid, faction, unit).Kind
                    != BattleObservationKind.LocatedInvisible
                )
                    continue;
                locatedCount++;
                if (unit.ConcealmentState.Observations.TryGetValue(faction, out var memory))
                    longestRemaining = Math.Max(
                        longestRemaining,
                        memory.SearchLocatedUntilTu - now
                    );
            }
            if (locatedCount > 0)
                result.Add(
                    new(
                        "observation::located",
                        "被定位",
                        1,
                        longestRemaining > 0 ? longestRemaining : -1,
                        true,
                        $"被定位：{locatedCount} 个敌方阵营可锁定，仍保持隐形。"
                            + (
                                longestRemaining > 0
                                    ? $"搜索定位最长剩余 {longestRemaining} TU。"
                                    : "近身感知定位。"
                            )
                    )
                );
        }
        return result;
    }

    private static string FormatEquipmentRangedMarkDamage(BattleEquipmentRangedMarkView mark)
    {
        if (mark == null)
            return "";
        var parts = new List<string>();
        foreach (
            DiceExpressionTermDefinition term
            in mark.DamageDice?.Terms ?? Array.Empty<DiceExpressionTermDefinition>()
        )
        {
            if (term != null && term.DiceCount > 0 && term.DiceSides > 0)
                parts.Add($"{term.DiceCount}D{term.DiceSides}");
        }
        int flatBonus = Math.Max(mark.FlatBonus, 0);
        if (flatBonus > 0)
            parts.Add($"+{flatBonus}");
        return string.Join("", parts);
    }

    private static string BuildStatusEffectTooltip(
        string label,
        BattleStatusEffectState status,
        bool isDebuff
    )
    {
        var parts = new List<string> { isDebuff ? "减益状态" : "增益状态" };
        parts.Add(status.HasDuration() ? $"剩余 {status.duration} TU" : "持续到战斗结束或被解除");
        if (status.lock_facing)
            parts.Add("防御朝向已锁定；仍可移动和攻击，受伤不解除，重复施加不延长");
        if (status.consume_after_normal_turn)
            parts.Add("下次正常行动结束时解除；TU 耗尽或被净化可提前解除");
        IReadOnlyList<BattleStatusSourceContributionState> contributions =
            status.GetSourceContributionsTyped();
        if (contributions.Count > 0)
        {
            parts.Add($"{contributions.Count} 个独立来源");
            for (int index = 0; index < contributions.Count; index++)
            {
                BattleStatusSourceContributionState contribution = contributions[index];
                string durationText = contribution.DurationTu >= 0
                    ? $"剩余 {contribution.DurationTu} TU"
                    : "持续到战斗结束或被解除";
                parts.Add(
                    $"来源 {index + 1}：{contribution.Stacks} 层，{durationText}，每 {contribution.TickIntervalTu} TU 结算"
                );
            }
            parts.Add("不同来源分别叠加和计时；解除该状态会清除全部来源");
        }
        return string.Join(" · ", parts);
    }
}
