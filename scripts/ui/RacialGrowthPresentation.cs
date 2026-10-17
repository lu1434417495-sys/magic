using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record RacialGrowthAttributeDelta(
    StringName AttributeId,
    StringName Mode,
    int Value,
    int ValuePerRank
);

internal sealed record RacialGrowthDisplaySnapshot(
    int Points,
    int Cap,
    RacialGrowthStageDefinition CurrentStage,
    int CurrentHitDieCount,
    int HitDieSides,
    RacialGrowthStageDefinition NextStage,
    int NextHitDieCount,
    IReadOnlyList<RacialGrowthAttributeDelta> FutureAttributeDeltas
);

/// <summary>Read-only current and next racial-growth facts for player presentation.</summary>
internal static class RacialGrowthPresentation
{
    internal static RacialGrowthDisplaySnapshot Build(
        ProgressionIdentityCatalogData catalog,
        StringName raceId,
        StringName subraceId,
        int points
    )
    {
        if (catalog == null || !catalog.RaceDefs.TryGetValue(raceId, out RaceDefinition race))
            return null;
        RacialGrowthProfileDefinition profile = RacialGrowthRules.ResolveGrowthProfile(
            catalog, raceId, subraceId);
        if (profile == null || points < 0 || points > profile.Cap)
            return null;

        RacialGrowthStageDefinition current = RacialGrowthRules.ResolveStage(profile, points);
        int nextIndex = 0;
        while (nextIndex < profile.Stages.Count
            && profile.Stages[nextIndex].MinimumPoints <= points)
            nextIndex++;
        RacialGrowthStageDefinition next = nextIndex < profile.Stages.Count
            ? profile.Stages[nextIndex] : null;
        int currentCount = current.RacialHitDieCount ?? race.HitDieCount;
        int nextCount = next?.RacialHitDieCount ?? race.HitDieCount;
        return new RacialGrowthDisplaySnapshot(
            points, profile.Cap, current, currentCount, race.HitDieSides,
            next, nextCount, BuildFutureAttributeDeltas(current, next));
    }

    internal static void AppendLines(ICollection<string> lines, RacialGrowthDisplaySnapshot snapshot)
    {
        if (lines == null || snapshot == null)
            return;
        lines.Add($"种族成长度：G {snapshot.Points}/{snapshot.Cap}");
        lines.Add($"成熟阶段：{StageLabel(snapshot.CurrentStage)}");
        lines.Add($"当前种族生命骰：{HitDice(snapshot.CurrentHitDieCount, snapshot.HitDieSides)}");
        if (snapshot.NextStage == null)
        {
            lines.Add("下一阶段：已达成长上限");
            return;
        }

        int nextPoints = snapshot.NextStage.MinimumPoints;
        lines.Add($"下一阶段：G {nextPoints} · {StageLabel(snapshot.NextStage)} · "
            + HitDice(snapshot.NextHitDieCount, snapshot.HitDieSides));
        var gains = new List<string>();
        foreach (RacialGrowthAttributeDelta delta in snapshot.FutureAttributeDeltas)
        {
            string value = delta.Mode == (StringName)"percent"
                ? $"{delta.Value:+0;-0;0}%"
                : $"{delta.Value:+0;-0;0}";
            string rank = delta.ValuePerRank == 0
                ? "" : $"，每阶 {delta.ValuePerRank:+0;-0;0}";
            gains.Add($"{CharacterAttributeDisplayText.GetLabel(delta.AttributeId)} {value}{rank}");
        }
        int dieGain = snapshot.NextHitDieCount - snapshot.CurrentHitDieCount;
        if (dieGain != 0)
            gains.Add($"种族生命骰 {dieGain:+0;-0;0}d{snapshot.HitDieSides}");
        lines.Add($"未来收益（达到 G {nextPoints} 后）："
            + (gains.Count == 0 ? "无额外属性或生命骰收益" : string.Join("；", gains)));
    }

    private static IReadOnlyList<RacialGrowthAttributeDelta> BuildFutureAttributeDeltas(
        RacialGrowthStageDefinition current,
        RacialGrowthStageDefinition next
    )
    {
        if (next == null)
            return Array.Empty<RacialGrowthAttributeDelta>();
        var currentValues = Aggregate(current.AttributeModifiers);
        var nextValues = Aggregate(next.AttributeModifiers);
        var keys = currentValues.Keys.Concat(nextValues.Keys).Distinct()
            .OrderBy(key => key.AttributeId.ToString(), StringComparer.Ordinal)
            .ThenBy(key => key.Mode.ToString(), StringComparer.Ordinal);
        var result = new List<RacialGrowthAttributeDelta>();
        foreach ((StringName attributeId, StringName mode) in keys)
        {
            currentValues.TryGetValue((attributeId, mode), out var before);
            nextValues.TryGetValue((attributeId, mode), out var after);
            int value = after.Value - before.Value;
            int perRank = after.PerRank - before.PerRank;
            if (value != 0 || perRank != 0)
                result.Add(new RacialGrowthAttributeDelta(attributeId, mode, value, perRank));
        }
        return result.AsReadOnly();
    }

    private static Dictionary<(StringName AttributeId, StringName Mode), (int Value, int PerRank)>
        Aggregate(IReadOnlyList<AttributeModifierDefinition> modifiers)
    {
        var result = new Dictionary<(StringName, StringName), (int Value, int PerRank)>();
        foreach (AttributeModifierDefinition modifier in modifiers)
        {
            var key = (modifier.AttributeId, modifier.Mode);
            result.TryGetValue(key, out var prior);
            result[key] = (prior.Value + modifier.Value, prior.PerRank + modifier.ValuePerRank);
        }
        return result;
    }

    private static string StageLabel(RacialGrowthStageDefinition stage) =>
        !string.IsNullOrWhiteSpace(stage?.DisplayName)
            ? stage.DisplayName : stage?.StageId.ToString() ?? "未知阶段";

    private static string HitDice(int count, int sides) => $"{count}d{sides}";
}
