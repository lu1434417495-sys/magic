using System;
using System.Collections.Generic;
using Godot;

// 战斗战报摘要（只读脱离态 DTO）：在战斗状态销毁前采集耗时、伤亡与输出统计，
// 供胜利/撤退/败北结算 UI 展示，绝不修改任何战斗规则或持有运行时引用。
public sealed class BattleReportSummary
{
    public static BattleReportSummary Empty { get; } = new(
        isEmpty: true,
        battleName: "",
        outcomeTitle: "",
        isVictory: false,
        isRetreat: false,
        isDefeat: false,
        elapsedTu: 0,
        enemiesDefeated: 0,
        totalEnemies: 0,
        allySurvivors: 0,
        totalAllies: 0,
        totalDamageDealt: 0,
        totalDamageTaken: 0,
        summaryText: ""
    );

    private BattleReportSummary(
        bool isEmpty,
        string battleName,
        string outcomeTitle,
        bool isVictory,
        bool isRetreat,
        bool isDefeat,
        int elapsedTu,
        int enemiesDefeated,
        int totalEnemies,
        int allySurvivors,
        int totalAllies,
        int totalDamageDealt,
        int totalDamageTaken,
        string summaryText
    )
    {
        IsEmpty = isEmpty;
        BattleName = battleName ?? "";
        OutcomeTitle = outcomeTitle ?? "";
        IsVictory = isVictory;
        IsRetreat = isRetreat;
        IsDefeat = isDefeat;
        ElapsedTu = Math.Max(elapsedTu, 0);
        EnemiesDefeated = Math.Max(enemiesDefeated, 0);
        TotalEnemies = Math.Max(totalEnemies, 0);
        AllySurvivors = Math.Max(allySurvivors, 0);
        TotalAllies = Math.Max(totalAllies, 0);
        TotalDamageDealt = Math.Max(totalDamageDealt, 0);
        TotalDamageTaken = Math.Max(totalDamageTaken, 0);
        SummaryText = summaryText ?? "";
    }

    public bool IsEmpty { get; }
    public string BattleName { get; }
    public string OutcomeTitle { get; }
    public bool IsVictory { get; }
    public bool IsRetreat { get; }
    public bool IsDefeat { get; }
    public int ElapsedTu { get; }
    public int EnemiesDefeated { get; }
    public int TotalEnemies { get; }
    public int AllySurvivors { get; }
    public int TotalAllies { get; }
    public int TotalDamageDealt { get; }
    public int TotalDamageTaken { get; }
    public string SummaryText { get; }

    internal static BattleReportSummary Build(
        BattleState state,
        BattleResolutionResult resolutionResult,
        BattleMetricsState metrics = null,
        bool isRetreat = false,
        string battleName = ""
    )
    {
        if (state == null && resolutionResult == null)
            return Empty;

        BattleOutcomeKind outcome =
            resolutionResult != null && resolutionResult.outcome != BattleOutcomeKind.Unknown
                ? resolutionResult.outcome
                : state?.FinalDecision?.Outcome ?? BattleOutcomeKind.Unknown;

        bool resolvedVictory = !isRetreat && outcome == BattleOutcomeKind.PlayerSuccess;
        bool resolvedDefeat = !isRetreat && outcome == BattleOutcomeKind.PlayerFailure;
        string outcomeTitle = isRetreat
            ? "战斗撤退"
            : outcome switch
            {
                BattleOutcomeKind.PlayerSuccess => "战斗胜利",
                BattleOutcomeKind.PlayerFailure => "战斗败北",
                BattleOutcomeKind.Draw => "战斗平局",
                _ => "战斗结束",
            };

        int timelineTu = state?.timeline?.current_tu ?? 0;
        int decisionTu =
            resolutionResult?.final_decision?.DecisionTu
            ?? state?.FinalDecision?.DecisionTu
            ?? 0;
        int elapsedTu = Math.Max(0, Math.Max(timelineTu, decisionTu));

        int totalAllies = 0;
        int allySurvivors = 0;
        int allyHpLossFallback = 0;
        var seenAllyIds = new HashSet<StringName>();
        if (state?.ally_unit_ids != null)
        {
            foreach (StringName allyId in state.ally_unit_ids)
            {
                if (allyId == "" || !seenAllyIds.Add(allyId))
                    continue;
                totalAllies++;
                if (state.TryGetUnitTyped(allyId, out BattleUnitState unit) && unit != null)
                {
                    if (unit.IsAlive())
                        allySurvivors++;
                    allyHpLossFallback += ComputeUnitHpLossFallback(unit);
                }
            }
        }

        int totalEnemies = 0;
        int enemiesDefeated = 0;
        int enemyHpLossFallback = 0;
        var seenEnemyIds = new HashSet<StringName>();
        if (state?.enemy_unit_ids != null)
        {
            foreach (StringName enemyId in state.enemy_unit_ids)
            {
                if (enemyId == "" || !seenEnemyIds.Add(enemyId))
                    continue;
                totalEnemies++;
                if (state.TryGetUnitTyped(enemyId, out BattleUnitState unit) && unit != null)
                {
                    if (!unit.IsAlive())
                        enemiesDefeated++;
                    enemyHpLossFallback += ComputeUnitHpLossFallback(unit);
                }
                else
                {
                    enemiesDefeated++;
                }
            }
        }

        (int totalDamageDealt, int totalDamageTaken) = ResolvePlayerSideDamageTotals(
            metrics,
            seenAllyIds,
            enemyHpLossFallback,
            allyHpLossFallback
        );

        string normalizedBattleName = (battleName ?? "").Trim();
        string headerLine = string.IsNullOrEmpty(normalizedBattleName)
            ? outcomeTitle
            : $"{outcomeTitle} · {normalizedBattleName}";

        string summaryText = string.Join(
            "\n",
            new[]
            {
                headerLine,
                $"耗时：{elapsedTu} TU",
                $"击破敌军：{enemiesDefeated} / {totalEnemies}",
                $"己方存活：{allySurvivors} / {totalAllies}",
                $"己方总输出：{totalDamageDealt}",
                $"己方承伤：{totalDamageTaken}",
            }
        );

        return new BattleReportSummary(
            isEmpty: false,
            battleName: normalizedBattleName,
            outcomeTitle: outcomeTitle,
            isVictory: resolvedVictory,
            isRetreat: isRetreat,
            isDefeat: resolvedDefeat,
            elapsedTu: elapsedTu,
            enemiesDefeated: enemiesDefeated,
            totalEnemies: totalEnemies,
            allySurvivors: allySurvivors,
            totalAllies: totalAllies,
            totalDamageDealt: totalDamageDealt,
            totalDamageTaken: totalDamageTaken,
            summaryText: summaryText
        );
    }

    private static (int DamageDealt, int DamageTaken) ResolvePlayerSideDamageTotals(
        BattleMetricsState metrics,
        HashSet<StringName> allyUnitIds,
        int enemyHpLossFallback,
        int allyHpLossFallback
    )
    {
        if (metrics != null && (metrics.Units.Count > 0 || metrics.Factions.Count > 0))
        {
            bool matchedUnit = false;
            int dealt = 0;
            int taken = 0;
            foreach (StringName allyId in allyUnitIds)
            {
                if (metrics.Units.TryGetValue(allyId.ToString(), out BattleMetricEntry entry) && entry != null)
                {
                    matchedUnit = true;
                    dealt += Math.Max(entry.TotalDamageDone, 0);
                    taken += Math.Max(entry.TotalDamageTaken, 0);
                }
            }
            if (matchedUnit)
                return (dealt, taken);

            if (metrics.Factions.TryGetValue("player", out BattleMetricEntry factionEntry) && factionEntry != null)
            {
                return (
                    Math.Max(factionEntry.TotalDamageDone, 0),
                    Math.Max(factionEntry.TotalDamageTaken, 0)
                );
            }
        }

        return (Math.Max(enemyHpLossFallback, 0), Math.Max(allyHpLossFallback, 0));
    }

    private static int ComputeUnitHpLossFallback(BattleUnitState unit)
    {
        if (unit == null)
            return 0;
        int currentHp = Math.Max(unit.GetCurrentHp(), 0);
        int maxHp = unit.attribute_snapshot?.GetValue("hp_max") ?? currentHp;
        if (maxHp <= 0)
            maxHp = currentHp;
        return Math.Max(maxHp - currentHp, 0);
    }
}
