using System;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

public enum WeaponMaterialKind { Unspecified = 0, Ordinary, Silver }

internal static class WeaponMaterialContentRules
{
    internal static bool TryParse(string value, out WeaponMaterialKind kind)
    {
        kind = value switch
        {
            "" => WeaponMaterialKind.Unspecified,
            "ordinary" => WeaponMaterialKind.Ordinary,
            "silver" => WeaponMaterialKind.Silver,
            _ => (WeaponMaterialKind)(-1),
        };
        return kind != (WeaponMaterialKind)(-1);
    }
    internal static WeaponMaterialKind Parse(string value) => TryParse(value, out var kind)
        ? kind : throw new ArgumentException($"Unsupported weapon material '{value}'.");
    internal static StringName ToStringName(WeaponMaterialKind kind) => kind switch
    {
        WeaponMaterialKind.Unspecified => "", WeaponMaterialKind.Ordinary => "ordinary",
        WeaponMaterialKind.Silver => "silver", _ => throw new ArgumentException("Unsupported weapon material."),
    };
}
