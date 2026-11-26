// scripts/player/progression/definitions/PracticeAffixCatalogDefinition.cs
#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

[Flags]
public enum PracticeCurveFlags
{
    None = 0,
    GentleSlope = 1 << 0,
    HorizonBreach = 1 << 1,
}

internal static class PracticeCurveFlagsRules
{
    internal const int AllValidMask =
        (int)(PracticeCurveFlags.GentleSlope | PracticeCurveFlags.HorizonBreach);

    internal static bool IsValid(int rawFlags) => (rawFlags & ~AllValidMask) == 0;
}

public enum PracticeAffixKind
{
    SwiftOpen = 0,
    SilentChant = 1,
    BreakReset = 2,
    PierceTempo = 3,
    TideInterject = 4,
    SpellbladeWeave = 5,
    MindReserve = 6,
    BreathBlood = 7,
    OverflowWard = 8,
    VoidDesperation = 9,
    StaminaSustain = 10,
    DualFountain = 11,
    RootStance = 12,
    StarRefract = 13,
    FlowSidestep = 14,
    GravityCollapse = 15,
    EmberTrail = 16,
    FacingLock = 17,
    LayeredAegis = 18,
    ShatterCounter = 19,
    StaggerPool = 20,
    AdaptiveFilm = 21,
    CurvatureVeil = 22,
    MomentumDeflect = 23,
    GrazeImpact = 24,
    MirrorReroll = 25,
    CandleMark = 26,
    ElementAttune = 27,
    PrismRicochet = 28,
    SunderMomentum = 29,
    TurtlePulse = 30,
    TideCleanse = 31,
    DelusionReflect = 32,
    FurnaceThaw = 33,
    StreamPurify = 34,
    AbyssPoise = 35,
    GentleSlope = 36,
    HorizonBreach = 37,
    BattleTemper = 38,
    FellowResonance = 39,
    SpringMarch = 40,
    GrandOverflow = 41,
    FurnaceOverdrive = 42,
    ImmovablePeak = 43,
    VoidCataclysm = 44,
    GrandCycle = 45,
    DecreeLock = 46,
    DyingSpark = 47,
}

internal enum PracticeAffixTrackKind
{
    Mp = 0,
    Aura = 1,
    Dual = 2,
}

internal enum PracticeAffixTierKind
{
    Basic = 0,
    Intermediate = 1,
    Advanced = 2,
    Keystone = 3,
}

public enum PrimalAspectKind
{
    None = 0,
    JudgementBlade = 1,
    AdamantBastion = 2,
    EternalSpring = 3,
    StarfireCataclysm = 4,
}

internal sealed class PracticeAffixDefinition
{
    internal PracticeAffixDefinition(
        StringName affixId,
        PracticeAffixKind kind,
        string displayName,
        StringName dimensionId,
        PracticeAffixTrackKind track,
        PracticeAffixTierKind tier,
        bool isWorldSecret,
        int cooldownTu,
        int primaryValue,
        int secondaryValue
    )
    {
        AffixId = affixId;
        Kind = kind;
        DisplayName = displayName ?? string.Empty;
        DimensionId = dimensionId;
        Track = track;
        Tier = tier;
        IsWorldSecret = isWorldSecret;
        CooldownTu = cooldownTu;
        PrimaryValue = primaryValue;
        SecondaryValue = secondaryValue;
    }

    internal StringName AffixId { get; }
    internal PracticeAffixKind Kind { get; }
    internal string DisplayName { get; }
    internal StringName DimensionId { get; }
    internal PracticeAffixTrackKind Track { get; }
    internal PracticeAffixTierKind Tier { get; }
    internal bool IsWorldSecret { get; }
    internal int CooldownTu { get; }
    internal int PrimaryValue { get; }
    internal int SecondaryValue { get; }
    internal ulong BitMask => 1UL << (int)Kind;

    internal static bool TryResolveKind(StringName affixId, out PracticeAffixKind kind)
    {
        string raw = affixId.ToString();
        switch (raw)
        {
            case "af_swift_open": kind = PracticeAffixKind.SwiftOpen; return true;
            case "af_silent_chant": kind = PracticeAffixKind.SilentChant; return true;
            case "af_break_reset": kind = PracticeAffixKind.BreakReset; return true;
            case "af_pierce_tempo": kind = PracticeAffixKind.PierceTempo; return true;
            case "af_tide_interject": kind = PracticeAffixKind.TideInterject; return true;
            case "af_spellblade_weave": kind = PracticeAffixKind.SpellbladeWeave; return true;
            case "af_mind_reserve": kind = PracticeAffixKind.MindReserve; return true;
            case "af_breath_blood": kind = PracticeAffixKind.BreathBlood; return true;
            case "af_overflow_ward": kind = PracticeAffixKind.OverflowWard; return true;
            case "af_void_desperation": kind = PracticeAffixKind.VoidDesperation; return true;
            case "af_stamina_sustain": kind = PracticeAffixKind.StaminaSustain; return true;
            case "af_dual_fountain": kind = PracticeAffixKind.DualFountain; return true;
            case "af_root_stance": kind = PracticeAffixKind.RootStance; return true;
            case "af_star_refract": kind = PracticeAffixKind.StarRefract; return true;
            case "af_flow_sidestep": kind = PracticeAffixKind.FlowSidestep; return true;
            case "af_gravity_collapse": kind = PracticeAffixKind.GravityCollapse; return true;
            case "af_ember_trail": kind = PracticeAffixKind.EmberTrail; return true;
            case "af_facing_lock": kind = PracticeAffixKind.FacingLock; return true;
            case "af_layered_aegis": kind = PracticeAffixKind.LayeredAegis; return true;
            case "af_shatter_counter": kind = PracticeAffixKind.ShatterCounter; return true;
            case "af_stagger_pool": kind = PracticeAffixKind.StaggerPool; return true;
            case "af_adaptive_film": kind = PracticeAffixKind.AdaptiveFilm; return true;
            case "af_curvature_veil": kind = PracticeAffixKind.CurvatureVeil; return true;
            case "af_momentum_deflect": kind = PracticeAffixKind.MomentumDeflect; return true;
            case "af_graze_impact": kind = PracticeAffixKind.GrazeImpact; return true;
            case "af_mirror_reroll": kind = PracticeAffixKind.MirrorReroll; return true;
            case "af_candle_mark": kind = PracticeAffixKind.CandleMark; return true;
            case "af_element_attune": kind = PracticeAffixKind.ElementAttune; return true;
            case "af_prism_ricochet": kind = PracticeAffixKind.PrismRicochet; return true;
            case "af_sunder_momentum": kind = PracticeAffixKind.SunderMomentum; return true;
            case "af_turtle_pulse": kind = PracticeAffixKind.TurtlePulse; return true;
            case "af_tide_cleanse": kind = PracticeAffixKind.TideCleanse; return true;
            case "af_delusion_reflect": kind = PracticeAffixKind.DelusionReflect; return true;
            case "af_furnace_thaw": kind = PracticeAffixKind.FurnaceThaw; return true;
            case "af_stream_purify": kind = PracticeAffixKind.StreamPurify; return true;
            case "af_abyss_poise": kind = PracticeAffixKind.AbyssPoise; return true;
            case "af_gentle_slope": kind = PracticeAffixKind.GentleSlope; return true;
            case "af_horizon_breach": kind = PracticeAffixKind.HorizonBreach; return true;
            case "af_battle_temper": kind = PracticeAffixKind.BattleTemper; return true;
            case "af_fellow_resonance": kind = PracticeAffixKind.FellowResonance; return true;
            case "af_spring_march": kind = PracticeAffixKind.SpringMarch; return true;
            case "af_grand_overflow": kind = PracticeAffixKind.GrandOverflow; return true;
            case "af_furnace_overdrive": kind = PracticeAffixKind.FurnaceOverdrive; return true;
            case "af_immovable_peak": kind = PracticeAffixKind.ImmovablePeak; return true;
            case "af_void_cataclysm": kind = PracticeAffixKind.VoidCataclysm; return true;
            case "af_grand_cycle": kind = PracticeAffixKind.GrandCycle; return true;
            case "af_decree_lock": kind = PracticeAffixKind.DecreeLock; return true;
            case "af_dying_spark": kind = PracticeAffixKind.DyingSpark; return true;
            default:
                kind = default;
                return false;
        }
    }
}

internal sealed class HarmonyTierGateDefinition
{
    internal HarmonyTierGateDefinition(
        int tier,
        int minCapacity,
        int minMethodTier,
        int minMethodLevel,
        int minBalancePermil
    )
    {
        Tier = tier;
        MinCapacity = minCapacity;
        MinMethodTier = minMethodTier;
        MinMethodLevel = minMethodLevel;
        MinBalancePermil = minBalancePermil;
    }

    internal int Tier { get; }
    internal int MinCapacity { get; }
    internal int MinMethodTier { get; }
    internal int MinMethodLevel { get; }
    internal int MinBalancePermil { get; }
}

internal sealed class HarmonyResonanceDefinition
{
    private readonly ReadOnlyDictionary<StringName, ReadOnlyDictionary<StringName, PrimalAspectKind>> _aspectMatrix;

    internal HarmonyResonanceDefinition(
        IReadOnlyList<HarmonyTierGateDefinition> tiers,
        Dictionary<StringName, Dictionary<StringName, PrimalAspectKind>> aspectMatrix
    )
    {
        var copiedTiers = new HarmonyTierGateDefinition[tiers.Count];
        for (int i = 0; i < tiers.Count; i++)
            copiedTiers[i] = tiers[i];
        Tiers = Array.AsReadOnly(copiedTiers);

        var outer = new Dictionary<StringName, ReadOnlyDictionary<StringName, PrimalAspectKind>>(aspectMatrix.Count);
        foreach (var pair in aspectMatrix)
        {
            outer[pair.Key] = new ReadOnlyDictionary<StringName, PrimalAspectKind>(
                new Dictionary<StringName, PrimalAspectKind>(pair.Value)
            );
        }
        _aspectMatrix = new ReadOnlyDictionary<StringName, ReadOnlyDictionary<StringName, PrimalAspectKind>>(outer);
    }

    internal IReadOnlyList<HarmonyTierGateDefinition> Tiers { get; }

    internal int ResolveQualifiedGateTier(
        int baseMpCapacity,
        int baseAuraCapacity,
        int mpMethodTier,
        int mpMethodLevel,
        int auraMethodTier,
        int auraMethodLevel
    )
    {
        int qualified = 0;
        foreach (HarmonyTierGateDefinition gate in Tiers)
        {
            if (baseMpCapacity < gate.MinCapacity || baseAuraCapacity < gate.MinCapacity)
                break;
            bool mpMethodOk = (mpMethodTier >= gate.MinMethodTier && mpMethodLevel >= gate.MinMethodLevel)
                || (gate.Tier == 2 && mpMethodTier == 0 && mpMethodLevel >= 5);
            bool auraMethodOk = (auraMethodTier >= gate.MinMethodTier && auraMethodLevel >= gate.MinMethodLevel)
                || (gate.Tier == 2 && auraMethodTier == 0 && auraMethodLevel >= 5);
            if (!mpMethodOk || !auraMethodOk)
                break;
            qualified = gate.Tier;
        }
        return qualified;
    }

    internal int GetMinBalancePermilForTier(int tier)
    {
        foreach (HarmonyTierGateDefinition gate in Tiers)
        {
            if (gate.Tier == tier)
                return gate.MinBalancePermil;
        }
        return 1000;
    }

    internal PrimalAspectKind ResolvePrimalAspect(StringName meditationId, StringName auraId)
    {
        if (_aspectMatrix.TryGetValue(meditationId, out var inner)
            && inner.TryGetValue(auraId, out PrimalAspectKind aspect))
        {
            return aspect;
        }
        return PrimalAspectKind.None;
    }
}
