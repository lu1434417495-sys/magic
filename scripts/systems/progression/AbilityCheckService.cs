using System;
using System.Collections.Generic;
using Godot;

public enum AbilityCheckKind
{
    Unknown = 0,
    Strength,
    Perception,
    Arcana,
    Nature,
    Intimidation,
    Persuasion,
}

public interface IAbilityCheckD20Roller
{
    int RollD20();
}

internal sealed class TrueRandomAbilityCheckD20Roller : IAbilityCheckD20Roller
{
    public int RollD20() => TrueRandomSeedService.RandiRange(1, 20);
}

public sealed class AbilityCheckEquipmentBonus
{
    public StringName ModifierId { get; init; } = "";
    public StringName BindingId { get; init; } = "";
    public StringName SourceEquipmentInstanceId { get; init; } = "";
    public AbilityCheckKind CheckKind { get; init; }
    public int Bonus { get; init; }
    public StringName EnvironmentTag { get; init; } = "";
}

public sealed class AbilityCheckResult
{
    public static readonly AbilityCheckResult Invalid = new();

    public bool IsValid { get; init; }
    public AbilityCheckKind CheckKind { get; init; }
    public int NaturalRoll { get; init; }
    public int AttributeModifier { get; init; }
    public StringName AttributeModifierId { get; init; } = "";
    public int EquipmentBonus { get; init; }
    public int Total { get; init; }
    public int DifficultyClass { get; init; }
    public bool Success { get; init; }
    public IReadOnlyList<AbilityCheckEquipmentBonus> AppliedEquipmentBonuses { get; init; } =
        Array.Empty<AbilityCheckEquipmentBonus>();

    public string BuildDetailText()
    {
        if (!IsValid)
            return "检定参数无效。";
        string sign = EquipmentBonus >= 0 ? "+" : "";
        return $"{AbilityCheckService.GetDisplayName(CheckKind)}：d20 {NaturalRoll} + 属性调整 {AttributeModifier} + 装备 {sign}{EquipmentBonus} = {Total}，DC {DifficultyClass}，{(Success ? "成功" : "失败")}。";
    }
}

public static class AbilityCheckService
{
    private static readonly StringName Strength = "strength";
    private static readonly StringName Perception = "perception";
    private static readonly StringName Arcana = "arcana";
    private static readonly StringName Nature = "nature";
    private static readonly StringName Intimidation = "intimidation";
    private static readonly StringName Persuasion = "persuasion";

    public static AbilityCheckResult Resolve(
        AbilityCheckKind kind,
        int difficultyClass,
        AttributeSnapshot attributes,
        IEnumerable<AbilityCheckEquipmentBonus> equipmentBonuses,
        IReadOnlyCollection<StringName> environmentTags,
        IAbilityCheckD20Roller roller = null
    )
    {
        if (kind == AbilityCheckKind.Unknown || difficultyClass < 1 || attributes == null)
            return AbilityCheckResult.Invalid;

        StringName modifierId = GetAttributeModifierId(kind);
        if (modifierId == "")
            return AbilityCheckResult.Invalid;

        int naturalRoll = Math.Clamp((roller ?? new TrueRandomAbilityCheckD20Roller()).RollD20(), 1, 20);
        int attributeModifier = attributes.GetValue(modifierId);
        int equipmentBonus = 0;
        var applied = new List<AbilityCheckEquipmentBonus>();
        foreach (AbilityCheckEquipmentBonus bonus in equipmentBonuses ?? Array.Empty<AbilityCheckEquipmentBonus>())
        {
            if (bonus == null || bonus.CheckKind != kind || bonus.Bonus == 0)
                continue;
            if (
                bonus.EnvironmentTag != ""
                && !ContainsEnvironmentTag(environmentTags, bonus.EnvironmentTag)
            )
            {
                continue;
            }
            equipmentBonus += bonus.Bonus;
            applied.Add(bonus);
        }
        int total = naturalRoll + attributeModifier + equipmentBonus;
        return new AbilityCheckResult
        {
            IsValid = true,
            CheckKind = kind,
            NaturalRoll = naturalRoll,
            AttributeModifier = attributeModifier,
            AttributeModifierId = modifierId,
            EquipmentBonus = equipmentBonus,
            Total = total,
            DifficultyClass = difficultyClass,
            Success = total >= difficultyClass,
            AppliedEquipmentBonuses = applied.AsReadOnly(),
        };
    }

    public static AbilityCheckKind Parse(StringName value)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(value);
        if (normalized == Strength)
            return AbilityCheckKind.Strength;
        if (normalized == Perception)
            return AbilityCheckKind.Perception;
        if (normalized == Arcana)
            return AbilityCheckKind.Arcana;
        if (normalized == Nature)
            return AbilityCheckKind.Nature;
        if (normalized == Intimidation)
            return AbilityCheckKind.Intimidation;
        if (normalized == Persuasion)
            return AbilityCheckKind.Persuasion;
        return AbilityCheckKind.Unknown;
    }

    public static StringName ToStringName(AbilityCheckKind kind) =>
        kind switch
        {
            AbilityCheckKind.Strength => Strength,
            AbilityCheckKind.Perception => Perception,
            AbilityCheckKind.Arcana => Arcana,
            AbilityCheckKind.Nature => Nature,
            AbilityCheckKind.Intimidation => Intimidation,
            AbilityCheckKind.Persuasion => Persuasion,
            _ => "",
        };

    public static string GetDisplayName(AbilityCheckKind kind) =>
        kind switch
        {
            AbilityCheckKind.Strength => "力量检定",
            AbilityCheckKind.Perception => "感知检定",
            AbilityCheckKind.Arcana => "奥秘检定",
            AbilityCheckKind.Nature => "自然检定",
            AbilityCheckKind.Intimidation => "威吓检定",
            AbilityCheckKind.Persuasion => "说服检定",
            _ => "未知检定",
        };

    public static StringName GetAttributeModifierId(AbilityCheckKind kind) =>
        kind switch
        {
            AbilityCheckKind.Strength => AttributeService.STRENGTH_MODIFIER,
            AbilityCheckKind.Perception => AttributeService.PERCEPTION_MODIFIER,
            AbilityCheckKind.Arcana => AttributeService.INTELLIGENCE_MODIFIER,
            AbilityCheckKind.Nature => AttributeService.WILLPOWER_MODIFIER,
            AbilityCheckKind.Intimidation => AttributeService.WILLPOWER_MODIFIER,
            AbilityCheckKind.Persuasion => AttributeService.WILLPOWER_MODIFIER,
            _ => "",
        };

    private static bool ContainsEnvironmentTag(
        IReadOnlyCollection<StringName> environmentTags,
        StringName expected
    )
    {
        if (environmentTags == null || expected == "")
            return false;
        foreach (StringName tag in environmentTags)
            if (tag == expected)
                return true;
        return false;
    }
}
