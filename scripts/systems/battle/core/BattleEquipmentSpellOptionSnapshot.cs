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
    public string DisplayName { get; init; } = "";
    public string DamageTagLabel { get; init; } = "";
    public string CustomLabel { get; init; } = "";
    public string CustomTooltipText { get; init; } = "";
    internal static BattleEquipmentSpellOptionSnapshot None { get; } =
        new("", 0, 0, 0, false, false);

    internal bool IsValid => ModifierId != "" && DiceCount > 0 && DiceSides > 0;

    internal string Label
    {
        get
        {
            if (!IsValid)
                return "";
            if (!string.IsNullOrEmpty(CustomLabel))
                return CustomLabel;
            string prefix = !string.IsNullOrEmpty(DisplayName) ? DisplayName : "燃烧强化";
            return $"{prefix} +{DiceCount}D{DiceSides}（剩余 {RemainingUses} 次）";
        }
    }

    internal string TooltipText
    {
        get
        {
            if (!string.IsNullOrEmpty(CustomTooltipText))
                return CustomTooltipText;
            if (!IsValid)
            {
                string unavailableName = !string.IsNullOrEmpty(DisplayName) ? DisplayName : "法术装备强化";
                return $"当前技能没有可用的{unavailableName}。";
            }
            string damageLabel = !string.IsNullOrEmpty(DamageTagLabel) ? DamageTagLabel : "火焰伤害";
            return $"本次法术对每个目标的首次{damageLabel}额外附加 {DiceCount}D{DiceSides}；"
                + $"不额外消耗 AP/MP。今日剩余 {RemainingUses} 次。";
        }
    }
}
