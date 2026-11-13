using System;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

[Flags]
public enum BattleCommandCategory { None = 0, Attack = 1, Spell = 2, Move = 4 }
public enum ResourceSiphonKind { Unknown, MpOrLife }
public sealed record ResourceSiphonDefinition(ResourceSiphonKind Kind, int HealPercent, int MaxHeal);
public sealed record SpatialFormUpgradeDefinition(StringName GroupId, int DiceCount, int SaveDc, int StatusDurationTu);

public sealed partial class CombatEffectDefinition
{
    public DamageNatureKind DamageNature { get; init; }
    public BattleCommandCategory CommandLockCategory { get; init; }
    public ResourceSiphonDefinition ResourceSiphon { get; init; }
    public SpatialFormUpgradeDefinition SpatialFormUpgrade { get; init; }

    internal CombatEffectDefinition WithSpatialFormUpgrade()
    {
        if (SpatialFormUpgrade == null) return this;
        var copy = (CombatEffectDefinition)MemberwiseClone();
        copy.DiceCount = SpatialFormUpgrade.DiceCount;
        copy.SaveDc = SpatialFormUpgrade.SaveDc;
        copy.AppliedStatusDurationTu = SpatialFormUpgrade.StatusDurationTu;
        return copy;
    }
}

internal static class BattleCommandCategoryContentRules
{
    internal static bool TryParse(string value, out BattleCommandCategory category)
    {
        category = value switch { "attack" => BattleCommandCategory.Attack, "spell" => BattleCommandCategory.Spell,
            "move" => BattleCommandCategory.Move, _ => BattleCommandCategory.None };
        return value is "" or "attack" or "spell" or "move";
    }
    internal static string ToWire(BattleCommandCategory value) => value switch
    { BattleCommandCategory.Attack => "attack", BattleCommandCategory.Spell => "spell", BattleCommandCategory.Move => "move", _ => "" };
}
