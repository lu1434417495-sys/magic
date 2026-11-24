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
    Religion,
    Athletics,
    Stealth,
    SleightOfHand,
    Survival,
    Medicine,
    Insight,
    Deception,
    Performance,
    Acrobatics,
    AnimalHandling,
    Investigation,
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
    public StringName RequiredTargetCreatureTag { get; init; } = "";
    public StringName ModifierId { get; init; } = "";
    public StringName BindingId { get; init; } = "";
    public StringName SourceEquipmentInstanceId { get; init; } = "";
    public AbilityCheckKind CheckKind { get; init; }
    public int Bonus { get; init; }
    public StringName EnvironmentTag { get; init; } = "";
    public StringName ReplacementGroupId { get; init; } = "";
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
    private static readonly StringName Religion = "religion";
    private static readonly StringName Athletics = "athletics";
    private static readonly StringName Stealth = "stealth";
    private static readonly StringName SleightOfHand = "sleight_of_hand";
    private static readonly StringName Survival = "survival";
    private static readonly StringName Medicine = "medicine";
    private static readonly StringName Insight = "insight";
    private static readonly StringName Deception = "deception";
    private static readonly StringName Performance = "performance";
    private static readonly StringName Acrobatics = "acrobatics";
    private static readonly StringName AnimalHandling = "animal_handling";
    private static readonly StringName Investigation = "investigation";

    public static AbilityCheckResult Resolve(
        AbilityCheckKind kind,
        int difficultyClass,
        AttributeSnapshot attributes,
        IEnumerable<AbilityCheckEquipmentBonus> equipmentBonuses,
        IReadOnlyCollection<StringName> environmentTags,
        IAbilityCheckD20Roller roller = null,
        IReadOnlyCollection<StringName> knownTargetCreatureTags = null
    )
    {
        if (kind == AbilityCheckKind.Unknown || difficultyClass < 1 || attributes == null)
            return AbilityCheckResult.Invalid;

        StringName modifierId = GetAttributeModifierId(kind);
        if (modifierId == "")
            return AbilityCheckResult.Invalid;

        int naturalRoll = Math.Clamp((roller ?? new TrueRandomAbilityCheckD20Roller()).RollD20(), 1, 20);
        int attributeModifier = attributes.GetValue(modifierId);
        IReadOnlyList<AbilityCheckEquipmentBonus> applied = GetAppliedEquipmentBonuses(
            kind, equipmentBonuses, environmentTags, knownTargetCreatureTags);
        int equipmentBonus = 0;
        foreach (AbilityCheckEquipmentBonus bonus in applied)
            equipmentBonus += bonus.Bonus;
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
            AppliedEquipmentBonuses = applied,
        };
    }

    public static IReadOnlyList<AbilityCheckEquipmentBonus> GetAppliedEquipmentBonuses(
        AbilityCheckKind kind,
        IEnumerable<AbilityCheckEquipmentBonus> equipmentBonuses,
        IReadOnlyCollection<StringName> environmentTags,
        IReadOnlyCollection<StringName> knownTargetCreatureTags = null)
    {
        var applicable = new List<AbilityCheckEquipmentBonus>();
        foreach (AbilityCheckEquipmentBonus bonus in equipmentBonuses ?? Array.Empty<AbilityCheckEquipmentBonus>())
        {
            if (bonus == null || bonus.CheckKind != kind || bonus.Bonus == 0)
                continue;
            if (bonus.RequiredTargetCreatureTag != ""
                && !ContainsEnvironmentTag(knownTargetCreatureTags, bonus.RequiredTargetCreatureTag)) continue;
            if (
                bonus.EnvironmentTag != ""
                && !ContainsEnvironmentTag(environmentTags, bonus.EnvironmentTag)
            )
            {
                continue;
            }
            applicable.Add(bonus);
        }
        return SelectApplicableBonuses(applicable).AsReadOnly();
    }

    private static List<AbilityCheckEquipmentBonus> SelectApplicableBonuses(
        IReadOnlyList<AbilityCheckEquipmentBonus> applicable
    )
    {
        var selected = new List<AbilityCheckEquipmentBonus>();
        var grouped = new Dictionary<StringName, AbilityCheckEquipmentBonus>();
        foreach (AbilityCheckEquipmentBonus bonus in applicable)
        {
            if (bonus.ReplacementGroupId == "")
            {
                selected.Add(bonus);
                continue;
            }
            if (!grouped.TryGetValue(bonus.ReplacementGroupId, out AbilityCheckEquipmentBonus current)
                || CompareReplacementCandidate(bonus, current) > 0)
                grouped[bonus.ReplacementGroupId] = bonus;
        }
        selected.AddRange(grouped.Values);
        selected.Sort(CompareAppliedBonuses);
        return selected;
    }

    private static int CompareReplacementCandidate(
        AbilityCheckEquipmentBonus left,
        AbilityCheckEquipmentBonus right
    )
    {
        int bonus = left.Bonus.CompareTo(right.Bonus);
        if (bonus != 0)
            return bonus;
        int binding = -string.CompareOrdinal(left.BindingId.ToString(), right.BindingId.ToString());
        if (binding != 0)
            return binding;
        int modifier = -string.CompareOrdinal(left.ModifierId.ToString(), right.ModifierId.ToString());
        return modifier != 0
            ? modifier
            : -string.CompareOrdinal(left.SourceEquipmentInstanceId.ToString(), right.SourceEquipmentInstanceId.ToString());
    }

    private static int CompareAppliedBonuses(
        AbilityCheckEquipmentBonus left,
        AbilityCheckEquipmentBonus right
    )
    {
        int kind = left.CheckKind.CompareTo(right.CheckKind);
        if (kind != 0)
            return kind;
        int binding = string.CompareOrdinal(left.BindingId.ToString(), right.BindingId.ToString());
        if (binding != 0)
            return binding;
        int modifier = string.CompareOrdinal(left.ModifierId.ToString(), right.ModifierId.ToString());
        return modifier != 0
            ? modifier
            : string.CompareOrdinal(left.SourceEquipmentInstanceId.ToString(), right.SourceEquipmentInstanceId.ToString());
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
        if (normalized == Religion)
            return AbilityCheckKind.Religion;
        if (normalized == Athletics)
            return AbilityCheckKind.Athletics;
        if (normalized == Stealth)
            return AbilityCheckKind.Stealth;
        if (normalized == SleightOfHand)
            return AbilityCheckKind.SleightOfHand;
        if (normalized == Survival)
            return AbilityCheckKind.Survival;
        if (normalized == Medicine)
            return AbilityCheckKind.Medicine;
        if (normalized == Insight)
            return AbilityCheckKind.Insight;
        if (normalized == Deception)
            return AbilityCheckKind.Deception;
        if (normalized == Performance)
            return AbilityCheckKind.Performance;
        if (normalized == Acrobatics)
            return AbilityCheckKind.Acrobatics;
        if (normalized == AnimalHandling)
            return AbilityCheckKind.AnimalHandling;
        if (normalized == Investigation)
            return AbilityCheckKind.Investigation;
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
            AbilityCheckKind.Religion => Religion,
            AbilityCheckKind.Athletics => Athletics,
            AbilityCheckKind.Stealth => Stealth,
            AbilityCheckKind.SleightOfHand => SleightOfHand,
            AbilityCheckKind.Survival => Survival,
            AbilityCheckKind.Medicine => Medicine,
            AbilityCheckKind.Insight => Insight,
            AbilityCheckKind.Deception => Deception,
            AbilityCheckKind.Performance => Performance,
            AbilityCheckKind.Acrobatics => Acrobatics,
            AbilityCheckKind.AnimalHandling => AnimalHandling,
            AbilityCheckKind.Investigation => Investigation,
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
            AbilityCheckKind.Religion => "宗教检定",
            AbilityCheckKind.Athletics => "运动检定",
            AbilityCheckKind.Stealth => "隐匿检定",
            AbilityCheckKind.SleightOfHand => "巧手检定",
            AbilityCheckKind.Survival => "生存检定",
            AbilityCheckKind.Medicine => "医疗检定",
            AbilityCheckKind.Insight => "洞悉检定",
            AbilityCheckKind.Deception => "欺瞒检定",
            AbilityCheckKind.Performance => "\u8868\u6f14\u68c0\u5b9a",
            AbilityCheckKind.Acrobatics => "杂技检定",
            AbilityCheckKind.AnimalHandling => "驯兽检定",
            AbilityCheckKind.Investigation => "调查检定",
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
            AbilityCheckKind.Religion => AttributeService.WILLPOWER_MODIFIER,
            AbilityCheckKind.Athletics => AttributeService.STRENGTH_MODIFIER,
            AbilityCheckKind.Stealth => AttributeService.AGILITY_MODIFIER,
            AbilityCheckKind.SleightOfHand => AttributeService.AGILITY_MODIFIER,
            AbilityCheckKind.Survival => AttributeService.PERCEPTION_MODIFIER,
            AbilityCheckKind.Medicine => AttributeService.PERCEPTION_MODIFIER,
            AbilityCheckKind.Insight => AttributeService.PERCEPTION_MODIFIER,
            AbilityCheckKind.Deception => AttributeService.WILLPOWER_MODIFIER,
            AbilityCheckKind.Performance => AttributeService.WILLPOWER_MODIFIER,
            AbilityCheckKind.Acrobatics => AttributeService.AGILITY_MODIFIER,
            AbilityCheckKind.AnimalHandling => AttributeService.WILLPOWER_MODIFIER,
            AbilityCheckKind.Investigation => AttributeService.INTELLIGENCE_MODIFIER,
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
