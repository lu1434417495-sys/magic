using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public enum EquipmentSpellRefundCapKind { FixedAmount, PaidCostPercentOnly }
public enum EquipmentSpellRefundTrigger { DamagedEnemies, InsightConsumed }

public sealed class EquipmentSpellModifierDefinition
{
    public StringName ModifierId { get; init; } = "";
    public StringName DamageTag { get; init; } = "";
    private IReadOnlyList<StringName> _qualifiedDamageTagsAny = Array.Empty<StringName>();
    private IReadOnlyList<StringName> _qualifiedEffectCategoriesAny = Array.Empty<StringName>();
    public IReadOnlyList<StringName> QualifiedDamageTagsAny
    {
        get => _qualifiedDamageTagsAny;
        init => _qualifiedDamageTagsAny = Array.AsReadOnly((value ?? Array.Empty<StringName>()).ToArray());
    }
    public IReadOnlyList<StringName> QualifiedEffectCategoriesAny
    {
        get => _qualifiedEffectCategoriesAny;
        init => _qualifiedEffectCategoriesAny = Array.AsReadOnly((value ?? Array.Empty<StringName>()).ToArray());
    }
    public int AttackBonus { get; init; } = 0;
    public int InsightDurationTu { get; init; }
    public int InsightSavePenalty { get; init; }
    private IReadOnlyList<StringName> _insightEquipmentSkillIds = Array.Empty<StringName>();
    public IReadOnlyList<StringName> InsightEquipmentSkillIds
    {
        get => _insightEquipmentSkillIds;
        init => _insightEquipmentSkillIds = Array.AsReadOnly((value ?? Array.Empty<StringName>()).ToArray());
    }
    public EquipmentSpellRefundTrigger RefundTrigger { get; init; }
    public bool DamageSaveOnly { get; init; }
    public int DynamicSaveDcBonus { get; init; } = 0;
    public int DamagePercentBonus { get; init; } = 0;
    public int DirectHealPercentBonus { get; init; }
    public int MpCostReductionPercent { get; init; } = 0;
    public int PreparedMpCostReductionPercent { get; init; }
    public int PreparedMaxUsesPerBattle { get; init; }
    public StringName PreparedUsageKey { get; init; } = "";
    public int CompletedPaidSpellTemporaryHpAmount { get; init; }
    public int CompletedPaidSpellTemporaryHpDurationTu { get; init; }
    public int CompletedPaidSpellTemporaryHpMaxUsesPerBattle { get; init; }
    public StringName CompletedPaidSpellTemporaryHpUsageKey { get; init; } = "";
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
    public EquipmentSpellRefundCapKind RefundCapKind { get; init; }
    public int RefundCooldownTu { get; init; } = 0;
    public int RefundMaxUsesPerBattle { get; init; } = 0;
    public int OptionalDamageDiceCount { get; init; } = 0;
    public int OptionalDamageDiceSides { get; init; } = 0;
    public int OptionalUsesPerDay { get; init; } = 0;
    public bool IgnoreHalfResistance { get; init; } = false;
    public StringName OptionalUsageKey { get; init; } = "";
}
