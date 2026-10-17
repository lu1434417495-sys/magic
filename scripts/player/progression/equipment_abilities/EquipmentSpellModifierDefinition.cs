using Godot;

public sealed class EquipmentSpellModifierDefinition
{
    public StringName ModifierId { get; init; } = "";
    public StringName DamageTag { get; init; } = "";
    public int AttackBonus { get; init; } = 0;
    public bool DamageSaveOnly { get; init; }
    public int DynamicSaveDcBonus { get; init; } = 0;
    public int DamagePercentBonus { get; init; } = 0;
    public int MpCostReductionPercent { get; init; } = 0;
    public int MainDamageFlatBonus { get; init; } = 0;
    public int MainDamageDiceCount { get; init; } = 0;
    public int MainDamageDiceSides { get; init; } = 0;
    public int FollowupDamageDiceCount { get; init; } = 0;
    public int FollowupDamageDiceSides { get; init; } = 0;
    public int FollowupDurationTu { get; init; } = 0;
    public int NextCastReductionTu { get; init; } = 0;
    public int NextCastDurationTu { get; init; } = 0;
    public int RefundPaidMpPercent { get; init; } = 0;
    public int RefundMinDamagedEnemies { get; init; } = 0;
    public int RefundMaxMp { get; init; } = 0;
    public int RefundCooldownTu { get; init; } = 0;
    public int RefundMaxUsesPerBattle { get; init; } = 0;
    public int OptionalDamageDiceCount { get; init; } = 0;
    public int OptionalDamageDiceSides { get; init; } = 0;
    public int OptionalUsesPerDay { get; init; } = 0;
    public bool IgnoreHalfResistance { get; init; } = false;
    public StringName OptionalUsageKey { get; init; } = "";
}
