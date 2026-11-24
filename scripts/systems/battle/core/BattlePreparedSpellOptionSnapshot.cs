using Godot;

public sealed record BattlePreparedSpellOptionSnapshot(
    StringName ModifierId,
    int ReductionPercent,
    int RemainingUses,
    bool Available,
    bool Selected = false)
{
    public string DisplayName { get; init; } = "";
    internal static BattlePreparedSpellOptionSnapshot None { get; } = new("", 0, 0, false);
    internal bool IsValid => ModifierId != "" && ReductionPercent > 0;
    internal string Label
    {
        get
        {
            string name = !string.IsNullOrEmpty(DisplayName) ? DisplayName : "法术减耗";
            return $"{name} {ReductionPercent}%（本战剩余 {RemainingUses} 次）";
        }
    }
    internal string TooltipText => "本次法术在常规减耗后再减少 MP 费用，向上取整；多目标先计算总费用。"
        + "不改变 AP、体力、灵气、冷却或施法时间。正式支付费用时消耗次数，中断不返还。";
}
