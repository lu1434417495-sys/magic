using System;
using System.Collections.Generic;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal enum DamageTagKind
{
    Unknown = 0,
    PhysicalSlash,
    PhysicalPierce,
    PhysicalBlunt,
    Fire,
    Freeze,
    Lightning,
    NegativeEnergy,
    Force,
    Psychic,
    Radiant,
    Thunder,
    Magic,
    Acid,
    Poison,
}

internal enum DamageMitigationTierKind
{
    Unknown = 0,
    Normal,
    Half,
    Double,
    Immune,
}

internal enum DamageCategoryKind
{
    Unknown = 0,
    Physical,
    Spell,
    Magic,
    Energy,
}

public static class DamageTagContentRules
{
    private static readonly StringName DamageTagPhysicalSlash = "physical_slash";
    private static readonly StringName DamageTagPhysicalPierce = "physical_pierce";
    private static readonly StringName DamageTagPhysicalBlunt = "physical_blunt";
    private static readonly StringName DamageTagFire = "fire";
    private static readonly StringName DamageTagFreeze = "freeze";
    private static readonly StringName DamageTagLightning = "lightning";
    private static readonly StringName DamageTagNegativeEnergy = "negative_energy";
    private static readonly StringName DamageTagForce = "force";
    private static readonly StringName DamageTagPsychic = "psychic";
    private static readonly StringName DamageTagRadiant = "radiant";
    private static readonly StringName DamageTagThunder = "thunder";
    private static readonly StringName DamageTagMagic = "magic";
    private static readonly StringName DamageTagAcid = "acid";
    private static readonly StringName DamageTagPoison = "poison";

    private static readonly Dictionary<StringName, DamageTagKind> DamageTagKindByName = new()
    {
        [DamageTagPhysicalSlash] = DamageTagKind.PhysicalSlash,
        [DamageTagPhysicalPierce] = DamageTagKind.PhysicalPierce,
        [DamageTagPhysicalBlunt] = DamageTagKind.PhysicalBlunt,
        [DamageTagFire] = DamageTagKind.Fire,
        [DamageTagFreeze] = DamageTagKind.Freeze,
        [DamageTagLightning] = DamageTagKind.Lightning,
        [DamageTagNegativeEnergy] = DamageTagKind.NegativeEnergy,
        [DamageTagForce] = DamageTagKind.Force,
        [DamageTagPsychic] = DamageTagKind.Psychic,
        [DamageTagRadiant] = DamageTagKind.Radiant,
        [DamageTagThunder] = DamageTagKind.Thunder,
        [DamageTagMagic] = DamageTagKind.Magic,
        [DamageTagAcid] = DamageTagKind.Acid,
        [DamageTagPoison] = DamageTagKind.Poison,
    };

    private static readonly StringName MitigationTierNormal = "normal";
    private static readonly StringName MitigationTierHalf = "half";
    private static readonly StringName MitigationTierDouble = "double";
    private static readonly StringName MitigationTierImmune = "immune";

    private static readonly StringName DamageCategoryPhysical = "physical";
    private static readonly StringName DamageCategorySpell = "spell";
    private static readonly StringName DamageCategoryMagic = "magic";
    private static readonly StringName DamageCategoryEnergy = "energy";

    internal static DamageTagKind ToDamageTagKind(StringName value)
    {
        if (value is null)
            throw new NullReferenceException();
        return DamageTagKindByName.TryGetValue(value, out DamageTagKind kind)
            ? kind
            : DamageTagKind.Unknown;
    }

    internal static DamageMitigationTierKind ToMitigationTierKind(StringName value)
    {
        if (value is null)
            throw new NullReferenceException();
        if (value == MitigationTierNormal)
            return DamageMitigationTierKind.Normal;
        if (value == MitigationTierHalf)
            return DamageMitigationTierKind.Half;
        if (value == MitigationTierDouble)
            return DamageMitigationTierKind.Double;
        if (value == MitigationTierImmune)
            return DamageMitigationTierKind.Immune;
        return DamageMitigationTierKind.Unknown;
    }

    internal static DamageCategoryKind ToDamageCategoryKind(StringName value)
    {
        if (value is null)
            throw new NullReferenceException();
        if (value == DamageCategoryPhysical)
            return DamageCategoryKind.Physical;
        if (value == DamageCategorySpell)
            return DamageCategoryKind.Spell;
        if (value == DamageCategoryMagic)
            return DamageCategoryKind.Magic;
        if (value == DamageCategoryEnergy)
            return DamageCategoryKind.Energy;
        return DamageCategoryKind.Unknown;
    }

    internal static bool IsPhysicalDamageTag(DamageTagKind kind)
    {
        return kind
            is DamageTagKind.PhysicalSlash
                or DamageTagKind.PhysicalPierce
                or DamageTagKind.PhysicalBlunt;
    }

    public static string ValidDamageTagLabel()
    {
        return "acid, fire, force, freeze, lightning, magic, negative_energy, physical_blunt, physical_pierce, physical_slash, poison, psychic, radiant, thunder";
    }

    public static string ValidMitigationTierLabel()
    {
        return "double, half, immune, normal";
    }

    public static string ValidDamageCategoryLabel()
    {
        return "energy, magic, physical, spell";
    }
}
