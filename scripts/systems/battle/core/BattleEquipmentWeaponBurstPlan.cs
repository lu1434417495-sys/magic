using Godot;

internal sealed record BattleEquipmentWeaponBurstPlan(
    int WeaponDiceCopies,
    DiceExpressionDefinition BonusDice,
    StringName DamageTag,
    string SourceKey);
