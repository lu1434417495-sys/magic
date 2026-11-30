using System.Collections.Generic;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal enum AttributeSnapshotIdKind
{
    Unknown = 0,
    StrengthModifier,
    AgilityModifier,
    ConstitutionModifier,
    PerceptionModifier,
    IntelligenceModifier,
    WillpowerModifier,
    BaseAttackBonus,
    SpellProficiencyBonus,
}

public class AttributeSnapshot
{
#if !CONTENT_JSON_OFFLINE
    internal readonly record struct BaseAttackProgressionPair(
        int Rank,
        ProfessionBaseAttackProgression Progression
    );

#endif

    private static readonly StringName StrengthModifier = "strength_modifier";
    private static readonly StringName AgilityModifier = "agility_modifier";
    private static readonly StringName ConstitutionModifier = "constitution_modifier";
    private static readonly StringName PerceptionModifier = "perception_modifier";
    private static readonly StringName IntelligenceModifier = "intelligence_modifier";
    private static readonly StringName WillpowerModifier = "willpower_modifier";
    private static readonly StringName BaseAttackBonus = "base_attack_bonus";
    private static readonly StringName SpellProficiencyBonus = "spell_proficiency_bonus";
    private const int BabRateFull = 4;
    private const int BabRateThreeQuarter = 3;
    private const int BabRateHalf = 2;
    private const int BabDenominator = 8;

#if !CONTENT_JSON_OFFLINE
    private System.Collections.Generic.Dictionary<StringName, int> _values = new();
#endif

    internal static StringName ToStringName(AttributeSnapshotIdKind kind)
    {
        return kind switch
        {
            AttributeSnapshotIdKind.StrengthModifier => StrengthModifier,
            AttributeSnapshotIdKind.AgilityModifier => AgilityModifier,
            AttributeSnapshotIdKind.ConstitutionModifier => ConstitutionModifier,
            AttributeSnapshotIdKind.PerceptionModifier => PerceptionModifier,
            AttributeSnapshotIdKind.IntelligenceModifier => IntelligenceModifier,
            AttributeSnapshotIdKind.WillpowerModifier => WillpowerModifier,
            AttributeSnapshotIdKind.BaseAttackBonus => BaseAttackBonus,
            AttributeSnapshotIdKind.SpellProficiencyBonus => SpellProficiencyBonus,
            _ => new StringName(""),
        };
    }

    internal static AttributeSnapshotIdKind ToIdKind(StringName id)
    {
        if (id == StrengthModifier)
            return AttributeSnapshotIdKind.StrengthModifier;
        if (id == AgilityModifier)
            return AttributeSnapshotIdKind.AgilityModifier;
        if (id == ConstitutionModifier)
            return AttributeSnapshotIdKind.ConstitutionModifier;
        if (id == PerceptionModifier)
            return AttributeSnapshotIdKind.PerceptionModifier;
        if (id == IntelligenceModifier)
            return AttributeSnapshotIdKind.IntelligenceModifier;
        if (id == WillpowerModifier)
            return AttributeSnapshotIdKind.WillpowerModifier;
        if (id == BaseAttackBonus)
            return AttributeSnapshotIdKind.BaseAttackBonus;
        if (id == SpellProficiencyBonus)
            return AttributeSnapshotIdKind.SpellProficiencyBonus;
        return AttributeSnapshotIdKind.Unknown;
    }

    internal static bool IsAbilityModifierKind(AttributeSnapshotIdKind kind)
    {
        return kind >= AttributeSnapshotIdKind.StrengthModifier
            && kind <= AttributeSnapshotIdKind.WillpowerModifier;
    }

#if !CONTENT_JSON_OFFLINE
    public void SetValue(StringName attribute_id, int value)
    {
        _values[attribute_id] = value;
        StringName modifierId = GetBaseAttributeModifierId(attribute_id);
        if (modifierId != new StringName(""))
        {
            _values[modifierId] = CalculateScoreModifier(value);
        }
    }

    public int GetValue(StringName attribute_id) =>
        _values.TryGetValue(attribute_id, out int v) ? v : 0;

    public bool HasValue(StringName attribute_id) => _values.ContainsKey(attribute_id);

    internal Dictionary<StringName, int> GetAllValuesTyped()
    {
        return new Dictionary<StringName, int>(_values);
    }

    internal Dictionary<StringName, int>.Enumerator EnumerateValuesTyped() => _values.GetEnumerator();

    internal AttributeSnapshot DuplicateForPreviewExact()
    {
        // Performance contract: preview copies preserve the already-derived snapshot
        // exactly in one dictionary allocation. Rebuilding through SetValue creates an
        // intermediate dictionary and recomputes base-attribute modifiers on every AI hit.
        return new AttributeSnapshot
        {
            _values = new Dictionary<StringName, int>(_values),
        };
    }

    internal void ReplaceValuesForMutationSnapshotExact(
        IReadOnlyDictionary<StringName, int> values
    )
    {
        _values = values == null
            ? new Dictionary<StringName, int>()
            : new Dictionary<StringName, int>(values);
    }

    public Godot.Collections.Dictionary ToDictionary() =>
        ProgressionDataUtils.string_name_int_map_to_string_dict(_values);

    public static StringName GetBaseAttributeModifierId(StringName attribute_id)
    {
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength))
            return StrengthModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility))
            return AgilityModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution))
            return ConstitutionModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception))
            return PerceptionModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence))
            return IntelligenceModifier;
        if (attribute_id == UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower))
            return WillpowerModifier;
        return "";
    }

    public static int CalculateScoreModifier(int score) => Mathf.FloorToInt((score - 10) / 2.0f);

    internal static int CalculateBaseAttackBonus(
        IEnumerable<BaseAttackProgressionPair> activeProfessionPairs
    )
    {
        int numerator = 0;
        foreach (BaseAttackProgressionPair pair in activeProfessionPairs)
        {
            int rank = pair.Rank;
            if (rank <= 0)
                continue;
            numerator += rank * GetBabRateForProgression(pair.Progression);
        }
        return numerator / BabDenominator;
    }

    public static int CalculateSpellProficiencyBonus(int character_level)
    {
        int effectiveLevel = Mathf.Max(character_level, 1);
        return Mathf.Clamp(2 + (effectiveLevel - 1) / 4, 2, 6);
    }

    internal static int GetBabRateForProgression(ProfessionBaseAttackProgression progression)
    {
        return progression switch
        {
            ProfessionBaseAttackProgression.Full => BabRateFull,
            ProfessionBaseAttackProgression.ThreeQuarter => BabRateThreeQuarter,
            ProfessionBaseAttackProgression.Half => BabRateHalf,
            _ => 0,
        };
    }
#endif
}
