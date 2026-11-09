using Godot;

public sealed record BattleEquipmentSpellOptionSnapshot(
    StringName ModifierId,
    int DiceCount,
    int DiceSides,
    int RemainingUses,
    bool Available,
    bool Selected = false
)
{
    public BattlePreparedSpellOptionSnapshot Prepared { get; init; } = BattlePreparedSpellOptionSnapshot.None;
    internal static BattleEquipmentSpellOptionSnapshot None { get; } =
        new("", 0, 0, 0, false, false);

    internal bool IsValid => ModifierId != "" && DiceCount > 0 && DiceSides > 0;

    internal string Label => IsValid
        ? $"燃烧强化 +{DiceCount}D{DiceSides}（剩余 {RemainingUses} 次）"
        : "";

    internal string TooltipText => IsValid
        ? $"本次法术对每个目标的首次火焰伤害额外附加 {DiceCount}D{DiceSides}；"
            + $"不额外消耗 AP/MP。今日剩余 {RemainingUses} 次。"
        : "当前技能没有可用的燃烧戒指强化。";
}
