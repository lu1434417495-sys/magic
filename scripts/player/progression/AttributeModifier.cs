#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal enum AttributeModifierMode
{
    Unknown = 0,
    Flat,
    Percent,
}

#if !CONTENT_JSON_OFFLINE
[GlobalClass]
public partial class AttributeModifier : RefCounted
{
    public static bool IsValidMode(StringName value)
    {
        return ToMode(value) != AttributeModifierMode.Unknown;
    }

    internal AttributeModifierMode ModeKind => ToMode(mode);

    internal static AttributeModifierMode ToMode(StringName value)
    {
        return AttributeModifierContentRules.ToMode(value);
    }

    internal static StringName ToStringName(AttributeModifierMode mode)
    {
        return AttributeModifierContentRules.ToStringName(mode);
    }

    [Export]
    public StringName attribute_id { get; set; } = "";

    [Export]
    public StringName mode { get; set; } =
        AttributeModifierContentRules.ToStringName(AttributeModifierMode.Flat);

    [Export]
    public int value { get; set; }

    [Export]
    public int value_per_rank { get; set; }

    [Export]
    public StringName source_type { get; set; } = "";

    [Export]
    public StringName source_id { get; set; } = "";

    public int GetValueForRank(int rank)
    {
        int normalizedRank = Mathf.Max(rank, 1);
        return value + value_per_rank * (normalizedRank - 1);
    }

    public bool IsPercent()
    {
        return ModeKind == AttributeModifierMode.Percent;
    }

    public bool IsFlat()
    {
        return ModeKind == AttributeModifierMode.Flat;
    }

    internal AttributeModifierDefinition ToDefinition() =>
        AttributeModifierDefinition.FromDiagnosticFixture(this);
}

#endif
