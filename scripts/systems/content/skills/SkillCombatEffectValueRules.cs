#nullable enable

using System;
using System.Collections.Generic;

internal enum CombatTickEffectImportKind { None, Damage, MovementCost, Status }
internal enum CombatEffectLifetimeImportKind { Timed, Battle }
internal enum CombatPathStepAreaPatternImportKind { Single, Self, Diamond, Square, Radius, Cross }
internal enum DamageMitigationTierImportKind { Normal, Half, Double, Immune }
internal enum DamageCategoryImportKind { Physical, Spell, Magic, Energy }
internal enum ShieldAttributeModifierImportKind
{
    Strength,
    Agility,
    Constitution,
    Perception,
    Intelligence,
    Willpower,
}
internal enum CombatEffectTargetTeamFilterImportKind { Inherit, Self, Ally, Enemy, Any }
internal enum CombatEffectTargetOrderImportKind { LowestHpPercentThenUnitId, FrightenedThenLowestHpPercentThenUnitId }
internal enum CombatCognitionImportKind { Mindless, Instinctive, Sapient }
internal enum CombatTerrainContactImportKind { InterruptMovementOnFailedSave }
internal enum CombatBodySizeImportKind { Tiny, Small, Medium, Large, Huge, Gargantuan, Boss }
internal enum CombatForcedMoveImportKind
{
    Jump,
    Blink,
    WindPush,
    Evasive,
    Retreat,
    Knockback,
    Reposition,
    GrappleAscent,
    AirbornePull,
    PullTowardSource,
    PullTowardCoord,
}
internal enum CombatStackBehaviorImportKind { Refresh, Add, Stack }
internal enum CombatDamageBonusConditionImportKind
{
    TargetLowHp,
    TargetDebuffCount,
    TargetCreatureType,
    TargetHardControlled,
    TargetHasShield,
    TargetRear,
    TargetStatus,
}
internal enum CombatEffectTriggerEventImportKind
{
    AttackHit,
    CriticalHit,
    OrdinaryHit,
    SecondaryHit,
    ForcedMoveApplied,
    DamageSaveFailed,
}
internal enum CombatEffectTriggerConditionImportKind { BattleStart, OnFatalDamage }
internal enum CombatSaveDcModeImportKind { Static, CasterSpell, CharacterLevel }
internal enum CombatSaveTagImportKind
{
    Sleep,
    FacingLock,
    Paralysis,
    Charm,
    Poison,
    DragonBreath,
    Fireball,
    ChainLightning,
    EquipmentDisjunction,
    Magic,
    Illusion,
    Frightened,
    DragonFrightfulPresence,
    Execute,
    Temporal,
    Petrification,
    Antidote,
    Strength,
    Agility,
    Constitution,
    Perception,
    Intelligence,
    Willpower,
    ForcedMove,
}
internal enum CombatResourceImportKind { Ap, Aura, Mp, Stamina }
internal enum CombatStatusSourceSelectorImportKind { Source }
internal enum CombatEquipmentSlotImportKind
{
    MainHand,
    OffHand,
    Head,
    Body,
    Hands,
    Feet,
    Cloak,
    Necklace,
    Ring1,
    Ring2,
    SpecialTrinket,
    Badge,
}
internal enum CombatOnKillGrantScopeImportKind { None, CurrentTurn }

internal static class SkillCombatEffectValueRules
{
    internal static bool TryStatusReapplicationPolicy(string? value, out CombatStatusReapplicationPolicy result) =>
        value switch
        {
            "refresh" => Set(CombatStatusReapplicationPolicy.Refresh, out result),
            "ignore_while_active" => Set(CombatStatusReapplicationPolicy.IgnoreWhileActive, out result),
            _ => Fail(out result),
        };

    internal static string GetWireValue(CombatStatusReapplicationPolicy value) => value switch
    {
        CombatStatusReapplicationPolicy.Refresh => "refresh",
        CombatStatusReapplicationPolicy.IgnoreWhileActive => "ignore_while_active",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unregistered status reapplication policy."),
    };

    internal static bool TryTickEffect(string? value, out CombatTickEffectImportKind result) =>
        value switch
        {
            "" or "none" => Set(CombatTickEffectImportKind.None, out result),
            "damage" => Set(CombatTickEffectImportKind.Damage, out result),
            "movement_cost" => Set(CombatTickEffectImportKind.MovementCost, out result),
            "status" => Set(CombatTickEffectImportKind.Status, out result),
            _ => Fail(out result),
        };

    internal static bool TryLifetime(string? value, out CombatEffectLifetimeImportKind result) =>
        value switch
        {
            "timed" => Set(CombatEffectLifetimeImportKind.Timed, out result),
            "battle" => Set(CombatEffectLifetimeImportKind.Battle, out result),
            _ => Fail(out result),
        };

    internal static bool TryPathStepAreaPattern(
        string? value,
        out CombatPathStepAreaPatternImportKind result
    ) =>
        value switch
        {
            "single" => Set(CombatPathStepAreaPatternImportKind.Single, out result),
            "self" => Set(CombatPathStepAreaPatternImportKind.Self, out result),
            "diamond" => Set(CombatPathStepAreaPatternImportKind.Diamond, out result),
            "square" => Set(CombatPathStepAreaPatternImportKind.Square, out result),
            "radius" => Set(CombatPathStepAreaPatternImportKind.Radius, out result),
            "cross" => Set(CombatPathStepAreaPatternImportKind.Cross, out result),
            _ => Fail(out result),
        };

    internal static bool TryMitigationTier(string? value, out DamageMitigationTierImportKind result) =>
        value switch
        {
            "normal" => Set(DamageMitigationTierImportKind.Normal, out result),
            "half" => Set(DamageMitigationTierImportKind.Half, out result),
            "double" => Set(DamageMitigationTierImportKind.Double, out result),
            "immune" => Set(DamageMitigationTierImportKind.Immune, out result),
            _ => Fail(out result),
        };

    internal static bool TryDamageCategory(string? value, out DamageCategoryImportKind result) =>
        value switch
        {
            "physical" => Set(DamageCategoryImportKind.Physical, out result),
            "spell" => Set(DamageCategoryImportKind.Spell, out result),
            "magic" => Set(DamageCategoryImportKind.Magic, out result),
            "energy" => Set(DamageCategoryImportKind.Energy, out result),
            _ => Fail(out result),
        };

    internal static bool TryShieldAttribute(string? value, out ShieldAttributeModifierImportKind result) =>
        value switch
        {
            "strength_modifier" => Set(ShieldAttributeModifierImportKind.Strength, out result),
            "agility_modifier" => Set(ShieldAttributeModifierImportKind.Agility, out result),
            "constitution_modifier" => Set(ShieldAttributeModifierImportKind.Constitution, out result),
            "perception_modifier" => Set(ShieldAttributeModifierImportKind.Perception, out result),
            "intelligence_modifier" => Set(ShieldAttributeModifierImportKind.Intelligence, out result),
            "willpower_modifier" => Set(ShieldAttributeModifierImportKind.Willpower, out result),
            _ => Fail(out result),
        };

    internal static bool TryTargetOrder(string? value, out CombatEffectTargetOrderImportKind result) =>
        value == "lowest_hp_percent_then_unit_id"
            ? Set(CombatEffectTargetOrderImportKind.LowestHpPercentThenUnitId, out result)
            : value == "frightened_then_lowest_hp_percent_then_unit_id"
                ? Set(CombatEffectTargetOrderImportKind.FrightenedThenLowestHpPercentThenUnitId, out result)
            : Fail(out result);

    internal static bool TryEffectTargetTeamFilter(
        string? value,
        out CombatEffectTargetTeamFilterImportKind result
    ) =>
        value switch
        {
            "inherit" => Set(CombatEffectTargetTeamFilterImportKind.Inherit, out result),
            "self" => Set(CombatEffectTargetTeamFilterImportKind.Self, out result),
            "ally" => Set(CombatEffectTargetTeamFilterImportKind.Ally, out result),
            "enemy" => Set(CombatEffectTargetTeamFilterImportKind.Enemy, out result),
            "any" => Set(CombatEffectTargetTeamFilterImportKind.Any, out result),
            _ => Fail(out result),
        };

    internal static bool TryCognition(string? value, out CombatCognitionImportKind result) =>
        value switch
        {
            "mindless" => Set(CombatCognitionImportKind.Mindless, out result),
            "instinctive" => Set(CombatCognitionImportKind.Instinctive, out result),
            "sapient" => Set(CombatCognitionImportKind.Sapient, out result),
            _ => Fail(out result),
        };

    internal static bool TryTerrainContact(string? value, out CombatTerrainContactImportKind result) =>
        value == "interrupt_movement_on_failed_save"
            ? Set(CombatTerrainContactImportKind.InterruptMovementOnFailedSave, out result)
            : Fail(out result);

    internal static bool TryBodySize(string? value, out CombatBodySizeImportKind result) =>
        value switch
        {
            "tiny" => Set(CombatBodySizeImportKind.Tiny, out result),
            "small" => Set(CombatBodySizeImportKind.Small, out result),
            "medium" => Set(CombatBodySizeImportKind.Medium, out result),
            "large" => Set(CombatBodySizeImportKind.Large, out result),
            "huge" => Set(CombatBodySizeImportKind.Huge, out result),
            "gargantuan" => Set(CombatBodySizeImportKind.Gargantuan, out result),
            "boss" => Set(CombatBodySizeImportKind.Boss, out result),
            _ => Fail(out result),
        };

    internal static bool TryForcedMove(string? value, out CombatForcedMoveImportKind result) =>
        value switch
        {
            "jump" => Set(CombatForcedMoveImportKind.Jump, out result),
            "blink" => Set(CombatForcedMoveImportKind.Blink, out result),
            "wind_push" => Set(CombatForcedMoveImportKind.WindPush, out result),
            "evasive" => Set(CombatForcedMoveImportKind.Evasive, out result),
            "retreat" => Set(CombatForcedMoveImportKind.Retreat, out result),
            "knockback" => Set(CombatForcedMoveImportKind.Knockback, out result),
            "reposition" => Set(CombatForcedMoveImportKind.Reposition, out result),
            "grapple_ascent" => Set(CombatForcedMoveImportKind.GrappleAscent, out result),
            "airborne_pull" => Set(CombatForcedMoveImportKind.AirbornePull, out result),
            "pull_toward_source" => Set(CombatForcedMoveImportKind.PullTowardSource, out result),
            "pull_toward_coord" => Set(CombatForcedMoveImportKind.PullTowardCoord, out result),
            _ => Fail(out result),
        };

    internal static bool TryStackBehavior(string? value, out CombatStackBehaviorImportKind result) =>
        value switch
        {
            "refresh" => Set(CombatStackBehaviorImportKind.Refresh, out result),
            "add" => Set(CombatStackBehaviorImportKind.Add, out result),
            "stack" => Set(CombatStackBehaviorImportKind.Stack, out result),
            _ => Fail(out result),
        };

    internal static bool TryBonusCondition(string? value, out CombatDamageBonusConditionImportKind result) =>
        value switch
        {
            "target_low_hp" => Set(CombatDamageBonusConditionImportKind.TargetLowHp, out result),
            "target_debuff_count" => Set(CombatDamageBonusConditionImportKind.TargetDebuffCount, out result),
            "target_creature_type" => Set(CombatDamageBonusConditionImportKind.TargetCreatureType, out result),
            "target_hard_controlled" => Set(CombatDamageBonusConditionImportKind.TargetHardControlled, out result),
            "target_has_shield" => Set(CombatDamageBonusConditionImportKind.TargetHasShield, out result),
            "target_rear" => Set(CombatDamageBonusConditionImportKind.TargetRear, out result),
            "target_status" => Set(CombatDamageBonusConditionImportKind.TargetStatus, out result),
            _ => Fail(out result),
        };

    internal static bool TryTriggerEvent(string? value, out CombatEffectTriggerEventImportKind result) =>
        value switch
        {
            "attack_hit" => Set(CombatEffectTriggerEventImportKind.AttackHit, out result),
            "critical_hit" => Set(CombatEffectTriggerEventImportKind.CriticalHit, out result),
            "ordinary_hit" => Set(CombatEffectTriggerEventImportKind.OrdinaryHit, out result),
            "secondary_hit" => Set(CombatEffectTriggerEventImportKind.SecondaryHit, out result),
            "forced_move_applied" => Set(CombatEffectTriggerEventImportKind.ForcedMoveApplied, out result),
            "damage_save_failed" => Set(CombatEffectTriggerEventImportKind.DamageSaveFailed, out result),
            _ => Fail(out result),
        };

    internal static bool TryTriggerCondition(string? value, out CombatEffectTriggerConditionImportKind result) =>
        value switch
        {
            "battle_start" => Set(CombatEffectTriggerConditionImportKind.BattleStart, out result),
            "on_fatal_damage" => Set(CombatEffectTriggerConditionImportKind.OnFatalDamage, out result),
            _ => Fail(out result),
        };

    internal static bool TrySaveDcMode(string? value, out CombatSaveDcModeImportKind result) =>
        value switch
        {
            "static" => Set(CombatSaveDcModeImportKind.Static, out result),
            "caster_spell" => Set(CombatSaveDcModeImportKind.CasterSpell, out result),
            "character_level" => Set(CombatSaveDcModeImportKind.CharacterLevel, out result),
            _ => Fail(out result),
        };

    internal static bool TrySaveTag(string? value, out CombatSaveTagImportKind result) =>
        TryWireEnum(value, SaveTags, out result);

    internal static bool TryResource(string? value, out CombatResourceImportKind result) =>
        value switch
        {
            "ap" => Set(CombatResourceImportKind.Ap, out result),
            "aura" => Set(CombatResourceImportKind.Aura, out result),
            "mp" => Set(CombatResourceImportKind.Mp, out result),
            "stamina" => Set(CombatResourceImportKind.Stamina, out result),
            _ => Fail(out result),
        };

    internal static bool TryStatusSourceSelector(string? value, out CombatStatusSourceSelectorImportKind result) =>
        value == "source"
            ? Set(CombatStatusSourceSelectorImportKind.Source, out result)
            : Fail(out result);

    internal static bool TryEquipmentSlot(string? value, out CombatEquipmentSlotImportKind result) =>
        TryWireEnum(value, EquipmentSlots, out result);

    internal static bool TryGrantScope(string? value, out CombatOnKillGrantScopeImportKind result) =>
        value switch
        {
            "" => Set(CombatOnKillGrantScopeImportKind.None, out result),
            "current_turn" => Set(CombatOnKillGrantScopeImportKind.CurrentTurn, out result),
            _ => Fail(out result),
        };

    internal static string GetWireValue(CombatTickEffectImportKind value) => value switch
    {
        CombatTickEffectImportKind.None => "none",
        CombatTickEffectImportKind.Damage => "damage",
        CombatTickEffectImportKind.MovementCost => "movement_cost",
        CombatTickEffectImportKind.Status => "status",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatEffectLifetimeImportKind value) => value switch
    {
        CombatEffectLifetimeImportKind.Timed => "timed",
        CombatEffectLifetimeImportKind.Battle => "battle",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatPathStepAreaPatternImportKind value) => value switch
    {
        CombatPathStepAreaPatternImportKind.Single => "single",
        CombatPathStepAreaPatternImportKind.Self => "self",
        CombatPathStepAreaPatternImportKind.Diamond => "diamond",
        CombatPathStepAreaPatternImportKind.Square => "square",
        CombatPathStepAreaPatternImportKind.Radius => "radius",
        CombatPathStepAreaPatternImportKind.Cross => "cross",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(DamageMitigationTierImportKind value) => value switch
    {
        DamageMitigationTierImportKind.Normal => "normal",
        DamageMitigationTierImportKind.Half => "half",
        DamageMitigationTierImportKind.Double => "double",
        DamageMitigationTierImportKind.Immune => "immune",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(DamageCategoryImportKind value) => value switch
    {
        DamageCategoryImportKind.Physical => "physical",
        DamageCategoryImportKind.Spell => "spell",
        DamageCategoryImportKind.Magic => "magic",
        DamageCategoryImportKind.Energy => "energy",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(ShieldAttributeModifierImportKind value) => value switch
    {
        ShieldAttributeModifierImportKind.Strength => "strength_modifier",
        ShieldAttributeModifierImportKind.Agility => "agility_modifier",
        ShieldAttributeModifierImportKind.Constitution => "constitution_modifier",
        ShieldAttributeModifierImportKind.Perception => "perception_modifier",
        ShieldAttributeModifierImportKind.Intelligence => "intelligence_modifier",
        ShieldAttributeModifierImportKind.Willpower => "willpower_modifier",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatEffectTargetTeamFilterImportKind value) => value switch
    {
        CombatEffectTargetTeamFilterImportKind.Inherit => "inherit",
        CombatEffectTargetTeamFilterImportKind.Self => "self",
        CombatEffectTargetTeamFilterImportKind.Ally => "ally",
        CombatEffectTargetTeamFilterImportKind.Enemy => "enemy",
        CombatEffectTargetTeamFilterImportKind.Any => "any",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatEffectTargetOrderImportKind value) => value switch
    {
        CombatEffectTargetOrderImportKind.LowestHpPercentThenUnitId => "lowest_hp_percent_then_unit_id",
        CombatEffectTargetOrderImportKind.FrightenedThenLowestHpPercentThenUnitId => "frightened_then_lowest_hp_percent_then_unit_id",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatCognitionImportKind value) => value switch
    {
        CombatCognitionImportKind.Mindless => "mindless",
        CombatCognitionImportKind.Instinctive => "instinctive",
        CombatCognitionImportKind.Sapient => "sapient",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatTerrainContactImportKind value) => value switch
    {
        CombatTerrainContactImportKind.InterruptMovementOnFailedSave => "interrupt_movement_on_failed_save",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatBodySizeImportKind value) => value switch
    {
        CombatBodySizeImportKind.Tiny => "tiny",
        CombatBodySizeImportKind.Small => "small",
        CombatBodySizeImportKind.Medium => "medium",
        CombatBodySizeImportKind.Large => "large",
        CombatBodySizeImportKind.Huge => "huge",
        CombatBodySizeImportKind.Gargantuan => "gargantuan",
        CombatBodySizeImportKind.Boss => "boss",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatForcedMoveImportKind value) => value switch
    {
        CombatForcedMoveImportKind.Jump => "jump",
        CombatForcedMoveImportKind.Blink => "blink",
        CombatForcedMoveImportKind.WindPush => "wind_push",
        CombatForcedMoveImportKind.Evasive => "evasive",
        CombatForcedMoveImportKind.Retreat => "retreat",
        CombatForcedMoveImportKind.Knockback => "knockback",
        CombatForcedMoveImportKind.Reposition => "reposition",
        CombatForcedMoveImportKind.GrappleAscent => "grapple_ascent",
        CombatForcedMoveImportKind.AirbornePull => "airborne_pull",
        CombatForcedMoveImportKind.PullTowardSource => "pull_toward_source",
        CombatForcedMoveImportKind.PullTowardCoord => "pull_toward_coord",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatStackBehaviorImportKind value) => value switch
    {
        CombatStackBehaviorImportKind.Refresh => "refresh",
        CombatStackBehaviorImportKind.Add => "add",
        CombatStackBehaviorImportKind.Stack => "stack",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatDamageBonusConditionImportKind value) => value switch
    {
        CombatDamageBonusConditionImportKind.TargetLowHp => "target_low_hp",
        CombatDamageBonusConditionImportKind.TargetDebuffCount => "target_debuff_count",
        CombatDamageBonusConditionImportKind.TargetCreatureType => "target_creature_type",
        CombatDamageBonusConditionImportKind.TargetHardControlled => "target_hard_controlled",
        CombatDamageBonusConditionImportKind.TargetHasShield => "target_has_shield",
        CombatDamageBonusConditionImportKind.TargetRear => "target_rear",
        CombatDamageBonusConditionImportKind.TargetStatus => "target_status",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatEffectTriggerEventImportKind value) => value switch
    {
        CombatEffectTriggerEventImportKind.AttackHit => "attack_hit",
        CombatEffectTriggerEventImportKind.CriticalHit => "critical_hit",
        CombatEffectTriggerEventImportKind.OrdinaryHit => "ordinary_hit",
        CombatEffectTriggerEventImportKind.SecondaryHit => "secondary_hit",
        CombatEffectTriggerEventImportKind.ForcedMoveApplied => "forced_move_applied",
        CombatEffectTriggerEventImportKind.DamageSaveFailed => "damage_save_failed",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatEffectTriggerConditionImportKind value) => value switch
    {
        CombatEffectTriggerConditionImportKind.BattleStart => "battle_start",
        CombatEffectTriggerConditionImportKind.OnFatalDamage => "on_fatal_damage",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatSaveDcModeImportKind value) => value switch
    {
        CombatSaveDcModeImportKind.Static => "static",
        CombatSaveDcModeImportKind.CasterSpell => "caster_spell",
        CombatSaveDcModeImportKind.CharacterLevel => "character_level",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatSaveTagImportKind value) =>
        GetDictionaryWireValue(value, SaveTags);

    internal static string GetWireValue(CombatResourceImportKind value) => value switch
    {
        CombatResourceImportKind.Ap => "ap",
        CombatResourceImportKind.Aura => "aura",
        CombatResourceImportKind.Mp => "mp",
        CombatResourceImportKind.Stamina => "stamina",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatStatusSourceSelectorImportKind value) => value switch
    {
        CombatStatusSourceSelectorImportKind.Source => "source",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatEquipmentSlotImportKind value) =>
        GetDictionaryWireValue(value, EquipmentSlots);

    internal static string GetWireValue(CombatOnKillGrantScopeImportKind value) => value switch
    {
        CombatOnKillGrantScopeImportKind.None => "",
        CombatOnKillGrantScopeImportKind.CurrentTurn => "current_turn",
        _ => throw Unknown(value),
    };

    private static readonly IReadOnlyDictionary<string, CombatSaveTagImportKind> SaveTags =
        new Dictionary<string, CombatSaveTagImportKind>(StringComparer.Ordinal)
        {
            ["forced_move"] = CombatSaveTagImportKind.ForcedMove,
            ["sleep"] = CombatSaveTagImportKind.Sleep,
            ["facing_lock"] = CombatSaveTagImportKind.FacingLock,
            ["paralysis"] = CombatSaveTagImportKind.Paralysis,
            ["charm"] = CombatSaveTagImportKind.Charm,
            ["poison"] = CombatSaveTagImportKind.Poison,
            ["dragon_breath"] = CombatSaveTagImportKind.DragonBreath,
            ["fireball"] = CombatSaveTagImportKind.Fireball,
            ["chain_lightning"] = CombatSaveTagImportKind.ChainLightning,
            ["equipment_disjunction"] = CombatSaveTagImportKind.EquipmentDisjunction,
            ["magic"] = CombatSaveTagImportKind.Magic,
            ["illusion"] = CombatSaveTagImportKind.Illusion,
            ["frightened"] = CombatSaveTagImportKind.Frightened,
            ["dragon_frightful_presence"] = CombatSaveTagImportKind.DragonFrightfulPresence,
            ["execute"] = CombatSaveTagImportKind.Execute,
            ["temporal"] = CombatSaveTagImportKind.Temporal,
            ["petrification"] = CombatSaveTagImportKind.Petrification,
            ["antidote"] = CombatSaveTagImportKind.Antidote,
            ["strength"] = CombatSaveTagImportKind.Strength,
            ["agility"] = CombatSaveTagImportKind.Agility,
            ["constitution"] = CombatSaveTagImportKind.Constitution,
            ["perception"] = CombatSaveTagImportKind.Perception,
            ["intelligence"] = CombatSaveTagImportKind.Intelligence,
            ["willpower"] = CombatSaveTagImportKind.Willpower,
        };

    private static readonly IReadOnlyDictionary<string, CombatEquipmentSlotImportKind> EquipmentSlots =
        new Dictionary<string, CombatEquipmentSlotImportKind>(StringComparer.Ordinal)
        {
            ["main_hand"] = CombatEquipmentSlotImportKind.MainHand,
            ["off_hand"] = CombatEquipmentSlotImportKind.OffHand,
            ["head"] = CombatEquipmentSlotImportKind.Head,
            ["body"] = CombatEquipmentSlotImportKind.Body,
            ["hands"] = CombatEquipmentSlotImportKind.Hands,
            ["feet"] = CombatEquipmentSlotImportKind.Feet,
            ["cloak"] = CombatEquipmentSlotImportKind.Cloak,
            ["necklace"] = CombatEquipmentSlotImportKind.Necklace,
            ["ring_1"] = CombatEquipmentSlotImportKind.Ring1,
            ["ring_2"] = CombatEquipmentSlotImportKind.Ring2,
            ["special_trinket"] = CombatEquipmentSlotImportKind.SpecialTrinket,
            ["badge"] = CombatEquipmentSlotImportKind.Badge,
        };

    private static bool TryWireEnum<T>(
        string? value,
        IReadOnlyDictionary<string, T> values,
        out T result
    ) where T : struct
    {
        if (value != null && values.TryGetValue(value, out result))
            return true;
        result = default;
        return false;
    }

    private static string GetDictionaryWireValue<T>(
        T value,
        IReadOnlyDictionary<string, T> values
    ) where T : struct
    {
        foreach (KeyValuePair<string, T> pair in values)
        {
            if (EqualityComparer<T>.Default.Equals(value, pair.Value))
                return pair.Key;
        }
        throw Unknown(value);
    }

    private static ArgumentOutOfRangeException Unknown<T>(T value) where T : struct =>
        new(nameof(value), value, "Unregistered combat-effect import enum value.");

    private static bool Set<T>(T value, out T result) where T : struct
    {
        result = value;
        return true;
    }

    private static bool Fail<T>(out T result) where T : struct
    {
        result = default;
        return false;
    }
}

internal abstract class CombatEffectSchemaValues : IContentJsonSchemaStableStringValues
{
    protected CombatEffectSchemaValues(params string[] values) => Values = Array.AsReadOnly(values);
    public IReadOnlyList<string> Values { get; }
}

internal sealed class CombatTickEffectSchemaValues : CombatEffectSchemaValues { internal CombatTickEffectSchemaValues() : base("none", "damage", "movement_cost", "status") { } }
internal sealed class CombatEffectLifetimeSchemaValues : CombatEffectSchemaValues { internal CombatEffectLifetimeSchemaValues() : base("timed", "battle") { } }
internal sealed class CombatPathStepAreaPatternSchemaValues : CombatEffectSchemaValues { internal CombatPathStepAreaPatternSchemaValues() : base("single", "self", "diamond", "square", "radius", "cross") { } }
internal sealed class DamageMitigationTierSchemaValues : CombatEffectSchemaValues { internal DamageMitigationTierSchemaValues() : base("normal", "half", "double", "immune") { } }
internal sealed class DamageCategorySchemaValues : CombatEffectSchemaValues { internal DamageCategorySchemaValues() : base("physical", "spell", "magic", "energy") { } }
internal sealed class ShieldAttributeModifierSchemaValues : CombatEffectSchemaValues { internal ShieldAttributeModifierSchemaValues() : base("strength_modifier", "agility_modifier", "constitution_modifier", "perception_modifier", "intelligence_modifier", "willpower_modifier") { } }
internal sealed class CombatEffectTargetTeamFilterSchemaValues : CombatEffectSchemaValues { internal CombatEffectTargetTeamFilterSchemaValues() : base("inherit", "self", "ally", "enemy", "any") { } }
internal sealed class CombatEffectTargetOrderSchemaValues : CombatEffectSchemaValues { internal CombatEffectTargetOrderSchemaValues() : base("lowest_hp_percent_then_unit_id", "frightened_then_lowest_hp_percent_then_unit_id") { } }
internal sealed class CombatCognitionSchemaValues : CombatEffectSchemaValues { internal CombatCognitionSchemaValues() : base("mindless", "instinctive", "sapient") { } }
internal sealed class CombatTerrainContactSchemaValues : CombatEffectSchemaValues { internal CombatTerrainContactSchemaValues() : base("interrupt_movement_on_failed_save") { } }
internal sealed class CombatBodySizeSchemaValues : CombatEffectSchemaValues { internal CombatBodySizeSchemaValues() : base("tiny", "small", "medium", "large", "huge", "gargantuan", "boss") { } }
internal sealed class CombatForcedMoveSchemaValues : CombatEffectSchemaValues { internal CombatForcedMoveSchemaValues() : base("jump", "blink", "wind_push", "evasive", "retreat", "knockback", "reposition", "grapple_ascent", "airborne_pull", "pull_toward_source", "pull_toward_coord") { } }
internal sealed class CombatStackBehaviorSchemaValues : CombatEffectSchemaValues { internal CombatStackBehaviorSchemaValues() : base("refresh", "add", "stack") { } }
internal sealed class CombatDamageBonusConditionSchemaValues : CombatEffectSchemaValues { internal CombatDamageBonusConditionSchemaValues() : base("target_low_hp", "target_debuff_count", "target_creature_type", "target_hard_controlled", "target_has_shield", "target_rear", "target_status") { } }
internal sealed class CombatEffectTriggerEventSchemaValues : CombatEffectSchemaValues { internal CombatEffectTriggerEventSchemaValues() : base("attack_hit", "critical_hit", "ordinary_hit", "secondary_hit", "forced_move_applied", "damage_save_failed") { } }
internal sealed class CombatEffectTriggerConditionSchemaValues : CombatEffectSchemaValues { internal CombatEffectTriggerConditionSchemaValues() : base("battle_start", "on_fatal_damage") { } }
internal sealed class CombatSaveDcModeSchemaValues : CombatEffectSchemaValues { internal CombatSaveDcModeSchemaValues() : base("static", "caster_spell", "character_level") { } }
internal sealed class CombatSaveTagSchemaValues : CombatEffectSchemaValues { internal CombatSaveTagSchemaValues() : base("forced_move", "sleep", "facing_lock", "paralysis", "charm", "poison", "dragon_breath", "fireball", "chain_lightning", "equipment_disjunction", "magic", "illusion", "frightened", "dragon_frightful_presence", "execute", "temporal", "petrification", "antidote", "strength", "agility", "constitution", "perception", "intelligence", "willpower") { } }
internal sealed class CombatResourceSchemaValues : CombatEffectSchemaValues { internal CombatResourceSchemaValues() : base("ap", "aura", "mp", "stamina") { } }
internal sealed class CombatStatusSourceSelectorSchemaValues : CombatEffectSchemaValues { internal CombatStatusSourceSelectorSchemaValues() : base("source") { } }
internal sealed class CombatEquipmentSlotSchemaValues : CombatEffectSchemaValues { internal CombatEquipmentSlotSchemaValues() : base("main_hand", "off_hand", "head", "body", "hands", "feet", "cloak", "necklace", "ring_1", "ring_2", "special_trinket", "badge") { } }
internal sealed class CombatOnKillGrantScopeSchemaValues : CombatEffectSchemaValues { internal CombatOnKillGrantScopeSchemaValues() : base("current_turn") { } }

internal sealed class CombatStatusReapplicationPolicySchemaValues : CombatEffectSchemaValues { internal CombatStatusReapplicationPolicySchemaValues() : base("refresh", "ignore_while_active") { } }
