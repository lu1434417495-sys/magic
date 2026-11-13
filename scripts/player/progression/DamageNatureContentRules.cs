#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

public enum DamageNatureKind
{
    Unknown = 0,
    Nonmagical,
    Magical,
}

internal static class DamageNatureContentRules
{
    internal static bool TryParse(string value, out DamageNatureKind result)
    {
        result = value switch
        {
            "" => DamageNatureKind.Unknown,
            "nonmagical" => DamageNatureKind.Nonmagical,
            "magical" => DamageNatureKind.Magical,
            _ => (DamageNatureKind)(-1),
        };
        return result != (DamageNatureKind)(-1);
    }

    internal static DamageNatureKind ToDamageNatureKind(StringName value) =>
        value.ToString() switch
        {
            "nonmagical" => DamageNatureKind.Nonmagical,
            "magical" => DamageNatureKind.Magical,
            _ => DamageNatureKind.Unknown,
        };

    internal static StringName ToStringName(DamageNatureKind kind) =>
        kind switch
        {
            DamageNatureKind.Nonmagical => new StringName("nonmagical"),
            DamageNatureKind.Magical => new StringName("magical"),
            _ => new StringName(""),
        };

    internal static bool IsValid(DamageNatureKind kind) =>
        kind is DamageNatureKind.Nonmagical or DamageNatureKind.Magical;

    internal static string ValidDamageNatureLabel() => "nonmagical or magical";
}
