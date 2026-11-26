#nullable enable

using System;
using System.Collections.Generic;

internal static class SkillRootCombatImportValueRules
{
    internal static bool TryAttackDeliveryKind(
        string? value,
        out BattleSpellAttackDeliveryKind result
    )
    {
        switch (value)
        {
            case "non_weapon": result = BattleSpellAttackDeliveryKind.NonWeapon; return true;
            case "projectile_spell": result = BattleSpellAttackDeliveryKind.ProjectileSpell; return true;
            case "ranged_weapon": result = BattleSpellAttackDeliveryKind.RangedWeapon; return true;
            case "melee_weapon": result = BattleSpellAttackDeliveryKind.MeleeWeapon; return true;
            default: result = default; return false;
        }
    }

    internal static string GetWireValue(BattleSpellAttackDeliveryKind value) => value switch
    {
        BattleSpellAttackDeliveryKind.NonWeapon => "non_weapon",
        BattleSpellAttackDeliveryKind.ProjectileSpell => "projectile_spell",
        BattleSpellAttackDeliveryKind.RangedWeapon => "ranged_weapon",
        BattleSpellAttackDeliveryKind.MeleeWeapon => "melee_weapon",
        _ => throw Unknown(value),
    };

    internal static bool TryGroundPresentationStyle(string? value, out BattleGroundPresentationStyle result)
    {
        switch (value)
        {
            case "sunflare_bomb": result = BattleGroundPresentationStyle.SunflareBomb; return true;
            case "terra_pulse": result = BattleGroundPresentationStyle.TerraPulse; return true;
            case "thunderclap": result = BattleGroundPresentationStyle.Thunderclap; return true;
            case "ball_lightning": result = BattleGroundPresentationStyle.BallLightning; return true;
            case "whiteout": result = BattleGroundPresentationStyle.Whiteout; return true;
            case "glitter_dust": result = BattleGroundPresentationStyle.GlitterDust; return true;
            case "apocalypse_word": result = BattleGroundPresentationStyle.ApocalypseWord; return true;
            case "hallucinatory_field": result = BattleGroundPresentationStyle.HallucinatoryField; return true;
            case "living_meteor": result = BattleGroundPresentationStyle.LivingMeteor; return true;
            case "quicksand": result = BattleGroundPresentationStyle.Quicksand; return true;
            case "silence_orb": result = BattleGroundPresentationStyle.SilenceOrb; return true;
            case "skybreaker": result = BattleGroundPresentationStyle.Skybreaker; return true;
            case "starfall_gate": result = BattleGroundPresentationStyle.StarfallGate; return true;
            case "static_field": result = BattleGroundPresentationStyle.StaticField; return true;
            case "storm_nexus": result = BattleGroundPresentationStyle.StormNexus; return true;
            case "wither_field": result = BattleGroundPresentationStyle.WitherField; return true;
            case "cold_snap": result = BattleGroundPresentationStyle.ColdSnap; return true;
            case "dispel_wave": result = BattleGroundPresentationStyle.DispelWave; return true;
            case "permafrost_field": result = BattleGroundPresentationStyle.PermafrostField; return true;
            case "arcane_aegis": result = BattleGroundPresentationStyle.ArcaneAegis; return true;
            case "mana_font": result = BattleGroundPresentationStyle.ManaFont; return true;
            case "mass_hypnosis": result = BattleGroundPresentationStyle.MassHypnosis; return true;
            case "null_zone": result = BattleGroundPresentationStyle.NullZone; return true;
            case "sleep_dust": result = BattleGroundPresentationStyle.SleepDust; return true;
            case "spell_totem": result = BattleGroundPresentationStyle.SpellTotem; return true;
            case "spellward": result = BattleGroundPresentationStyle.Spellward; return true;
            case "arc_net": result = BattleGroundPresentationStyle.ArcNet; return true;
            case "fault_line": result = BattleGroundPresentationStyle.FaultLine; return true;
            case "flame_spear": result = BattleGroundPresentationStyle.FlameSpear; return true;
            case "glacier_edge": result = BattleGroundPresentationStyle.GlacierEdge; return true;
            case "phase_beam": result = BattleGroundPresentationStyle.PhaseBeam; return true;
            case "soul_chain": result = BattleGroundPresentationStyle.SoulChain; return true;
            case "confusion_wave": result = BattleGroundPresentationStyle.ConfusionWave; return true;
            case "prism_spray": result = BattleGroundPresentationStyle.PrismSpray; return true;
            case "scorch_wave": result = BattleGroundPresentationStyle.ScorchWave; return true;
            case "inferno_pillar": result = BattleGroundPresentationStyle.InfernoPillar; return true;
            case "mud_wave": result = BattleGroundPresentationStyle.MudWave; return true;
            case "phoenix_arc": result = BattleGroundPresentationStyle.PhoenixArc; return true;
            case "plasma_beam": result = BattleGroundPresentationStyle.PlasmaBeam; return true;
            case "stone_spike": result = BattleGroundPresentationStyle.StoneSpike; return true;
            case "thunder_lance": result = BattleGroundPresentationStyle.ThunderLance; return true;
            case "void_spike": result = BattleGroundPresentationStyle.VoidSpike; return true;
            case "ember_mine": result = BattleGroundPresentationStyle.EmberMine; return true;
            case "runic_trap": result = BattleGroundPresentationStyle.RunicTrap; return true;
            case "arcane_turret": result = BattleGroundPresentationStyle.ArcaneTurret; return true;
            case "crystal_sentinel": result = BattleGroundPresentationStyle.CrystalSentinel; return true;
            case "ember_wisp": result = BattleGroundPresentationStyle.EmberWisp; return true;
            case "frost_sprite": result = BattleGroundPresentationStyle.FrostSprite; return true;
            case "mana_leech": result = BattleGroundPresentationStyle.ManaLeech; return true;
            case "snowblind": result = BattleGroundPresentationStyle.Snowblind; return true;
            case "none": result = BattleGroundPresentationStyle.None; return true;
            case "fireball": result = BattleGroundPresentationStyle.Fireball; return true;
            case "frost_collapse": result = BattleGroundPresentationStyle.FrostCollapse; return true;
            case "radial_wave": result = BattleGroundPresentationStyle.RadialWave; return true;
            case "frost_cone": result = BattleGroundPresentationStyle.FrostCone; return true;
            case "flame_cone": result = BattleGroundPresentationStyle.FlameCone; return true;
            case "arrow_rain": result = BattleGroundPresentationStyle.ArrowRain; return true;
            case "meteor_fall": result = BattleGroundPresentationStyle.MeteorFall; return true;
            case "hail_storm": result = BattleGroundPresentationStyle.HailStorm; return true;
            case "crystal_pike": result = BattleGroundPresentationStyle.CrystalPike; return true;
            case "gravity_sink": result = BattleGroundPresentationStyle.GravitySink; return true;
            case "obsidian_shards": result = BattleGroundPresentationStyle.ObsidianShards; return true;
            case "rime_burst": result = BattleGroundPresentationStyle.RimeBurst; return true;
            case "arcane_cataclysm": result = BattleGroundPresentationStyle.ArcaneCataclysm; return true;
            case "grave_mist": result = BattleGroundPresentationStyle.GraveMist; return true;
            case "tempest_ring": result = BattleGroundPresentationStyle.TempestRing; return true;
            case "sandstorm": result = BattleGroundPresentationStyle.Sandstorm; return true;
            case "storm_call": result = BattleGroundPresentationStyle.StormCall; return true;
            case "directional_beam": result = BattleGroundPresentationStyle.DirectionalBeam; return true;
            default: result = default; return false;
        }
    }

    internal static string GetWireValue(BattleGroundPresentationStyle value) => value switch
    {
        BattleGroundPresentationStyle.SunflareBomb => "sunflare_bomb",
        BattleGroundPresentationStyle.TerraPulse => "terra_pulse",
        BattleGroundPresentationStyle.Thunderclap => "thunderclap",
        BattleGroundPresentationStyle.BallLightning => "ball_lightning",
        BattleGroundPresentationStyle.Whiteout => "whiteout",
        BattleGroundPresentationStyle.GlitterDust => "glitter_dust",
        BattleGroundPresentationStyle.ApocalypseWord => "apocalypse_word",
        BattleGroundPresentationStyle.HallucinatoryField => "hallucinatory_field",
        BattleGroundPresentationStyle.LivingMeteor => "living_meteor",
        BattleGroundPresentationStyle.Quicksand => "quicksand",
        BattleGroundPresentationStyle.SilenceOrb => "silence_orb",
        BattleGroundPresentationStyle.Skybreaker => "skybreaker",
        BattleGroundPresentationStyle.StarfallGate => "starfall_gate",
        BattleGroundPresentationStyle.StaticField => "static_field",
        BattleGroundPresentationStyle.StormNexus => "storm_nexus",
        BattleGroundPresentationStyle.WitherField => "wither_field",
        BattleGroundPresentationStyle.ColdSnap => "cold_snap",
        BattleGroundPresentationStyle.DispelWave => "dispel_wave",
        BattleGroundPresentationStyle.PermafrostField => "permafrost_field",
        BattleGroundPresentationStyle.ArcaneAegis => "arcane_aegis",
        BattleGroundPresentationStyle.ManaFont => "mana_font",
        BattleGroundPresentationStyle.MassHypnosis => "mass_hypnosis",
        BattleGroundPresentationStyle.NullZone => "null_zone",
        BattleGroundPresentationStyle.SleepDust => "sleep_dust",
        BattleGroundPresentationStyle.SpellTotem => "spell_totem",
        BattleGroundPresentationStyle.Spellward => "spellward",
        BattleGroundPresentationStyle.ArcNet => "arc_net",
        BattleGroundPresentationStyle.FaultLine => "fault_line",
        BattleGroundPresentationStyle.FlameSpear => "flame_spear",
        BattleGroundPresentationStyle.GlacierEdge => "glacier_edge",
        BattleGroundPresentationStyle.PhaseBeam => "phase_beam",
        BattleGroundPresentationStyle.SoulChain => "soul_chain",
        BattleGroundPresentationStyle.ConfusionWave => "confusion_wave",
        BattleGroundPresentationStyle.PrismSpray => "prism_spray",
        BattleGroundPresentationStyle.ScorchWave => "scorch_wave",
        BattleGroundPresentationStyle.InfernoPillar => "inferno_pillar",
        BattleGroundPresentationStyle.MudWave => "mud_wave",
        BattleGroundPresentationStyle.PhoenixArc => "phoenix_arc",
        BattleGroundPresentationStyle.PlasmaBeam => "plasma_beam",
        BattleGroundPresentationStyle.StoneSpike => "stone_spike",
        BattleGroundPresentationStyle.ThunderLance => "thunder_lance",
        BattleGroundPresentationStyle.VoidSpike => "void_spike",
        BattleGroundPresentationStyle.EmberMine => "ember_mine",
        BattleGroundPresentationStyle.RunicTrap => "runic_trap",
        BattleGroundPresentationStyle.ArcaneTurret => "arcane_turret",
        BattleGroundPresentationStyle.CrystalSentinel => "crystal_sentinel",
        BattleGroundPresentationStyle.EmberWisp => "ember_wisp",
        BattleGroundPresentationStyle.FrostSprite => "frost_sprite",
        BattleGroundPresentationStyle.ManaLeech => "mana_leech",
        BattleGroundPresentationStyle.Snowblind => "snowblind",
        BattleGroundPresentationStyle.None => "none",
        BattleGroundPresentationStyle.Fireball => "fireball",
        BattleGroundPresentationStyle.FrostCollapse => "frost_collapse",
        BattleGroundPresentationStyle.RadialWave => "radial_wave",
        BattleGroundPresentationStyle.FrostCone => "frost_cone",
        BattleGroundPresentationStyle.FlameCone => "flame_cone",
        BattleGroundPresentationStyle.ArrowRain => "arrow_rain",
        BattleGroundPresentationStyle.MeteorFall => "meteor_fall",
        BattleGroundPresentationStyle.HailStorm => "hail_storm",
        BattleGroundPresentationStyle.CrystalPike => "crystal_pike",
        BattleGroundPresentationStyle.GravitySink => "gravity_sink",
        BattleGroundPresentationStyle.ObsidianShards => "obsidian_shards",
        BattleGroundPresentationStyle.RimeBurst => "rime_burst",
        BattleGroundPresentationStyle.ArcaneCataclysm => "arcane_cataclysm",
        BattleGroundPresentationStyle.GraveMist => "grave_mist",
        BattleGroundPresentationStyle.TempestRing => "tempest_ring",
        BattleGroundPresentationStyle.Sandstorm => "sandstorm",
        BattleGroundPresentationStyle.StormCall => "storm_call",
        BattleGroundPresentationStyle.DirectionalBeam => "directional_beam",
        _ => throw Unknown(value),
    };

    internal static bool TryWindupPresentationStyle(string? value, out BattleWindupPresentationStyle result)
    {
        switch (value)
        {
            case "none": result = BattleWindupPresentationStyle.None; return true;
            case "heavy_weapon": result = BattleWindupPresentationStyle.HeavyWeapon; return true;
            default: result = default; return false;
        }
    }

    internal static string GetWireValue(BattleWindupPresentationStyle value) => value switch
    {
        BattleWindupPresentationStyle.None => "none",
        BattleWindupPresentationStyle.HeavyWeapon => "heavy_weapon",
        _ => throw Unknown(value),
    };

    internal static bool TryBlinkStrikePresentationStyle(string? value, out BattleBlinkStrikePresentationStyle result)
    {
        switch (value)
        {
            case "none": result = BattleBlinkStrikePresentationStyle.None; return true;
            case "shadow_blink": result = BattleBlinkStrikePresentationStyle.ShadowBlink; return true;
            default: result = default; return false;
        }
    }

    internal static string GetWireValue(BattleBlinkStrikePresentationStyle value) => value switch
    {
        BattleBlinkStrikePresentationStyle.None => "none",
        BattleBlinkStrikePresentationStyle.ShadowBlink => "shadow_blink",
        _ => throw Unknown(value),
    };

    internal static bool TryUnlockMode(string? value, out SkillImportUnlockMode result) =>
        Try(value, "standard", SkillImportUnlockMode.Standard, "composite_upgrade", SkillImportUnlockMode.CompositeUpgrade, out result);

    internal static bool TryCoreTransition(string? value, out SkillImportCoreSkillTransitionMode result) =>
        Try(value, "inherit", SkillImportCoreSkillTransitionMode.Inherit, "replace_sources_with_result", SkillImportCoreSkillTransitionMode.ReplaceSourcesWithResult, out result);

    internal static bool TryTier(string? value, out SkillImportProgressionTier result)
    {
        switch (value)
        {
            case "": result = SkillImportProgressionTier.None; return true;
            case "basic": result = SkillImportProgressionTier.Basic; return true;
            case "intermediate": result = SkillImportProgressionTier.Intermediate; return true;
            case "advanced": result = SkillImportProgressionTier.Advanced; return true;
            case "ultimate": result = SkillImportProgressionTier.Ultimate; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryRuntimeBehavior(
        string? value,
        out SkillRuntimeBehaviorImportKind result
    )
    {
        switch (value)
        {
            case "": result = SkillRuntimeBehaviorImportKind.None; return true;
            case "black_contract_push": result = SkillRuntimeBehaviorImportKind.BlackContractPush; return true;
            case "doom_shift": result = SkillRuntimeBehaviorImportKind.DoomShift; return true;
            case "black_crown_seal": result = SkillRuntimeBehaviorImportKind.BlackCrownSeal; return true;
            case "black_star_brand": result = SkillRuntimeBehaviorImportKind.BlackStarBrand; return true;
            case "crown_break": result = SkillRuntimeBehaviorImportKind.CrownBreak; return true;
            case "doom_sentence": result = SkillRuntimeBehaviorImportKind.DoomSentence; return true;
            case "practice_aura_activation": result = SkillRuntimeBehaviorImportKind.PracticeAuraActivation; return true;
            case "misstep_to_scheme": result = SkillRuntimeBehaviorImportKind.MisstepToScheme; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryAttributeModifierMode(string? value, out AttributeModifierImportMode result) =>
        Try(value, "flat", AttributeModifierImportMode.Flat, "percent", AttributeModifierImportMode.Percent, out result);

    internal static bool TryWeaponRangePolicy(string? value, out CombatWeaponRangePolicyImportKind result)
    {
        switch (value)
        {
            case "":
            case "current_weapon": result = CombatWeaponRangePolicyImportKind.CurrentWeapon; return true;
            case "configured": result = CombatWeaponRangePolicyImportKind.Configured; return true;
            case "current_weapon_plus_configured": result = CombatWeaponRangePolicyImportKind.CurrentWeaponPlusConfigured; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryAttackResolution(
        string? value,
        out CombatSkillLevelOverrideAttackResolutionMode result
    )
    {
        if (value == "" || value == "auto")
        {
            result = CombatSkillLevelOverrideAttackResolutionMode.Auto;
            return true;
        }
        return SkillJsonImportValueRules.TryParseLevelOverrideAttackResolutionMode(
            value,
            out result
        );
    }

    internal static bool TryMasteryTrigger(string? value, out CombatMasteryTriggerImportKind result)
    {
        switch (value)
        {
            case "skill_damage_dice_max": result = CombatMasteryTriggerImportKind.SkillDamageDiceMax; return true;
            case "weapon_attack_quality": result = CombatMasteryTriggerImportKind.WeaponAttackQuality; return true;
            case "damage_dealt": result = CombatMasteryTriggerImportKind.DamageDealt; return true;
            case "status_applied": result = CombatMasteryTriggerImportKind.StatusApplied; return true;
            case "effect_applied": result = CombatMasteryTriggerImportKind.EffectApplied; return true;
            case "incoming_attack_disadvantage": result = CombatMasteryTriggerImportKind.IncomingAttackDisadvantage; return true;
            case "incoming_physical_hit": result = CombatMasteryTriggerImportKind.IncomingPhysicalHit; return true;
            case "secondary_hit": result = CombatMasteryTriggerImportKind.SecondaryHit; return true;
            case "source_bound_weapon_bonus_damage": result = CombatMasteryTriggerImportKind.SourceBoundWeaponBonusDamage; return true;
            case "terrain_effective_trigger": result = CombatMasteryTriggerImportKind.TerrainEffectiveTrigger; return true;
            case "terrain_extra_move_cost_paid": result = CombatMasteryTriggerImportKind.TerrainExtraMoveCostPaid; return true;
            case "terrain_attack_disadvantage_applied": result = CombatMasteryTriggerImportKind.TerrainAttackDisadvantageApplied; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryMasteryAmount(string? value, out CombatMasteryAmountImportKind result) =>
        Try(value, "per_target_rank", CombatMasteryAmountImportKind.PerTargetRank, "per_cast_hp_ratio", CombatMasteryAmountImportKind.PerCastHpRatio, out result);

    internal static bool TrySpellFate(string? value, out CombatSpellFateImportKind result) =>
        Try(value, "", CombatSpellFateImportKind.None, "control_roll", CombatSpellFateImportKind.ControlRoll, out result);

    internal static bool TrySpellCritical(string? value, out CombatSpellCriticalImportKind result) =>
        Try(value, "", CombatSpellCriticalImportKind.None, "mp_refund", CombatSpellCriticalImportKind.MpRefund, out result);

    internal static bool TryBacklash(string? value, out CombatBacklashImportKind result) =>
        Try(value, "", CombatBacklashImportKind.None, "ground_anchor_drift", CombatBacklashImportKind.GroundAnchorDrift, out result);

    internal static bool TryAreaOrigin(string? value, out CombatAreaOriginImportKind result)
    {
        switch (value)
        {
            case "target": result = CombatAreaOriginImportKind.Target; return true;
            case "caster": result = CombatAreaOriginImportKind.Caster; return true;
            case "anchor_coord": result = CombatAreaOriginImportKind.AnchorCoord; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryAreaDirection(string? value, out CombatAreaDirectionImportKind result)
    {
        switch (value)
        {
            case "target_vector": result = CombatAreaDirectionImportKind.TargetVector; return true;
            case "target_vector_perpendicular": result = CombatAreaDirectionImportKind.TargetVectorPerpendicular; return true;
            case "caster_facing": result = CombatAreaDirectionImportKind.CasterFacing; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryProjectile(string? value, out CombatProjectileImportKind result)
    {
        switch (value)
        {
            case "": result = CombatProjectileImportKind.Inherit; return true;
            case "none": result = CombatProjectileImportKind.None; return true;
            case "nonmagical": result = CombatProjectileImportKind.Nonmagical; return true;
            case "magical": result = CombatProjectileImportKind.Magical; return true;
            case "current_weapon": result = CombatProjectileImportKind.CurrentWeapon; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryBaseProjectile(
        string? value,
        out CombatBaseProjectileImportKind result
    )
    {
        switch (value)
        {
            case "none": result = CombatBaseProjectileImportKind.None; return true;
            case "nonmagical": result = CombatBaseProjectileImportKind.Nonmagical; return true;
            case "magical": result = CombatBaseProjectileImportKind.Magical; return true;
            case "current_weapon": result = CombatBaseProjectileImportKind.CurrentWeapon; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryTargetSelection(string? value, out CombatTargetSelectionImportKind result)
    {
        switch (value)
        {
            case "single_unit": result = CombatTargetSelectionImportKind.SingleUnit; return true;
            case "multi_unit": result = CombatTargetSelectionImportKind.MultiUnit; return true;
            case "nearby_units": result = CombatTargetSelectionImportKind.NearbyUnits; return true;
            case "random_chain": result = CombatTargetSelectionImportKind.RandomChain; return true;
            case "self": result = CombatTargetSelectionImportKind.Self; return true;
            case "single_coord": result = CombatTargetSelectionImportKind.SingleCoord; return true;
            case "coord_pair": result = CombatTargetSelectionImportKind.CoordPair; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryUnitTargetResolution(string? value, out CombatUnitTargetResolutionImportKind result) =>
        Try(value, "aggregate", CombatUnitTargetResolutionImportKind.Aggregate, "ordered_slots", CombatUnitTargetResolutionImportKind.OrderedSlots, out result);

    internal static bool TrySelectionOrder(string? value, out CombatSelectionOrderImportKind result) =>
        Try(value, "stable", CombatSelectionOrderImportKind.Stable, "manual", CombatSelectionOrderImportKind.Manual, out result);

    internal static bool TryFootprint(string? value, out CombatCastFootprintImportKind result)
    {
        switch (value)
        {
            case "single": result = CombatCastFootprintImportKind.Single; return true;
            case "line2": result = CombatCastFootprintImportKind.Line2; return true;
            case "square2": result = CombatCastFootprintImportKind.Square2; return true;
            case "unordered": result = CombatCastFootprintImportKind.Unordered; return true;
            default: result = default; return false;
        }
    }

    internal static bool TrySaveAbility(string? value, out CombatSaveAbilityImportKind result)
    {
        switch (value)
        {
            case "strength": result = CombatSaveAbilityImportKind.Strength; return true;
            case "agility": result = CombatSaveAbilityImportKind.Agility; return true;
            case "constitution": result = CombatSaveAbilityImportKind.Constitution; return true;
            case "perception": result = CombatSaveAbilityImportKind.Perception; return true;
            case "intelligence": result = CombatSaveAbilityImportKind.Intelligence; return true;
            case "willpower": result = CombatSaveAbilityImportKind.Willpower; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryDamageTag(string? value, out DamageTagImportKind result)
    {
        switch (value)
        {
            case "physical_slash": result = DamageTagImportKind.PhysicalSlash; return true;
            case "physical_pierce": result = DamageTagImportKind.PhysicalPierce; return true;
            case "physical_blunt": result = DamageTagImportKind.PhysicalBlunt; return true;
            case "fire": result = DamageTagImportKind.Fire; return true;
            case "freeze": result = DamageTagImportKind.Freeze; return true;
            case "lightning": result = DamageTagImportKind.Lightning; return true;
            case "negative_energy": result = DamageTagImportKind.NegativeEnergy; return true;
            case "force": result = DamageTagImportKind.Force; return true;
            case "psychic": result = DamageTagImportKind.Psychic; return true;
            case "radiant": result = DamageTagImportKind.Radiant; return true;
            case "thunder": result = DamageTagImportKind.Thunder; return true;
            case "magic": result = DamageTagImportKind.Magic; return true;
            case "acid": result = DamageTagImportKind.Acid; return true;
            case "poison": result = DamageTagImportKind.Poison; return true;
            default: result = default; return false;
        }
    }

    internal static bool TryTerrain(string? value, out BattleTerrainImportKind result)
    {
        switch (value)
        {
            case "land": result = BattleTerrainImportKind.Land; return true;
            case "forest": result = BattleTerrainImportKind.Forest; return true;
            case "water": result = BattleTerrainImportKind.Water; return true;
            case "shallow_water": result = BattleTerrainImportKind.ShallowWater; return true;
            case "flowing_water": result = BattleTerrainImportKind.FlowingWater; return true;
            case "deep_water": result = BattleTerrainImportKind.DeepWater; return true;
            case "ice": result = BattleTerrainImportKind.Ice; return true;
            case "mud": result = BattleTerrainImportKind.Mud; return true;
            case "spike": result = BattleTerrainImportKind.Spike; return true;
            default: result = default; return false;
        }
    }

    internal static bool TrySquare2Corner(
        string? value,
        out CombatCastSquare2Corner result
    )
    {
        switch (value)
        {
            case "top_left": result = CombatCastSquare2Corner.TopLeft; return true;
            case "top_right": result = CombatCastSquare2Corner.TopRight; return true;
            case "bottom_left": result = CombatCastSquare2Corner.BottomLeft; return true;
            case "bottom_right": result = CombatCastSquare2Corner.BottomRight; return true;
            default: result = default; return false;
        }
    }

    internal static string GetWireValue(SkillImportUnlockMode value) => value switch
    {
        SkillImportUnlockMode.Standard => "standard",
        SkillImportUnlockMode.CompositeUpgrade => "composite_upgrade",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(SkillImportCoreSkillTransitionMode value) => value switch
    {
        SkillImportCoreSkillTransitionMode.Inherit => "inherit",
        SkillImportCoreSkillTransitionMode.ReplaceSourcesWithResult => "replace_sources_with_result",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(SkillImportProgressionTier value) => value switch
    {
        SkillImportProgressionTier.None => "",
        SkillImportProgressionTier.Basic => "basic",
        SkillImportProgressionTier.Intermediate => "intermediate",
        SkillImportProgressionTier.Advanced => "advanced",
        SkillImportProgressionTier.Ultimate => "ultimate",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(SkillRuntimeBehaviorImportKind value) => value switch
    {
        SkillRuntimeBehaviorImportKind.None => "",
        SkillRuntimeBehaviorImportKind.BlackContractPush => "black_contract_push",
        SkillRuntimeBehaviorImportKind.DoomShift => "doom_shift",
        SkillRuntimeBehaviorImportKind.BlackCrownSeal => "black_crown_seal",
        SkillRuntimeBehaviorImportKind.BlackStarBrand => "black_star_brand",
        SkillRuntimeBehaviorImportKind.CrownBreak => "crown_break",
        SkillRuntimeBehaviorImportKind.DoomSentence => "doom_sentence",
        SkillRuntimeBehaviorImportKind.PracticeAuraActivation => "practice_aura_activation",
        SkillRuntimeBehaviorImportKind.MisstepToScheme => "misstep_to_scheme",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(AttributeModifierImportMode value) => value switch
    {
        AttributeModifierImportMode.Flat => "flat",
        AttributeModifierImportMode.Percent => "percent",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatWeaponRangePolicyImportKind value) => value switch
    {
        CombatWeaponRangePolicyImportKind.CurrentWeapon => "current_weapon",
        CombatWeaponRangePolicyImportKind.Configured => "configured",
        CombatWeaponRangePolicyImportKind.CurrentWeaponPlusConfigured => "current_weapon_plus_configured",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatMasteryTriggerImportKind value) => value switch
    {
        CombatMasteryTriggerImportKind.SkillDamageDiceMax => "skill_damage_dice_max",
        CombatMasteryTriggerImportKind.WeaponAttackQuality => "weapon_attack_quality",
        CombatMasteryTriggerImportKind.DamageDealt => "damage_dealt",
        CombatMasteryTriggerImportKind.StatusApplied => "status_applied",
        CombatMasteryTriggerImportKind.EffectApplied => "effect_applied",
        CombatMasteryTriggerImportKind.IncomingAttackDisadvantage => "incoming_attack_disadvantage",
        CombatMasteryTriggerImportKind.IncomingPhysicalHit => "incoming_physical_hit",
        CombatMasteryTriggerImportKind.SecondaryHit => "secondary_hit",
        CombatMasteryTriggerImportKind.SourceBoundWeaponBonusDamage => "source_bound_weapon_bonus_damage",
        CombatMasteryTriggerImportKind.TerrainEffectiveTrigger => "terrain_effective_trigger",
        CombatMasteryTriggerImportKind.TerrainExtraMoveCostPaid => "terrain_extra_move_cost_paid",
        CombatMasteryTriggerImportKind.TerrainAttackDisadvantageApplied => "terrain_attack_disadvantage_applied",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatMasteryAmountImportKind value) => value switch
    {
        CombatMasteryAmountImportKind.PerTargetRank => "per_target_rank",
        CombatMasteryAmountImportKind.PerCastHpRatio => "per_cast_hp_ratio",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatSpellFateImportKind value) => value switch
    {
        CombatSpellFateImportKind.None => "",
        CombatSpellFateImportKind.ControlRoll => "control_roll",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatSpellCriticalImportKind value) => value switch
    {
        CombatSpellCriticalImportKind.None => "",
        CombatSpellCriticalImportKind.MpRefund => "mp_refund",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatBacklashImportKind value) => value switch
    {
        CombatBacklashImportKind.None => "",
        CombatBacklashImportKind.GroundAnchorDrift => "ground_anchor_drift",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatAreaOriginImportKind value) => value switch
    {
        CombatAreaOriginImportKind.Target => "target",
        CombatAreaOriginImportKind.Caster => "caster",
        CombatAreaOriginImportKind.AnchorCoord => "anchor_coord",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatAreaDirectionImportKind value) => value switch
    {
        CombatAreaDirectionImportKind.TargetVector => "target_vector",
        CombatAreaDirectionImportKind.TargetVectorPerpendicular => "target_vector_perpendicular",
        CombatAreaDirectionImportKind.CasterFacing => "caster_facing",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatProjectileImportKind value) => value switch
    {
        CombatProjectileImportKind.Inherit => "",
        CombatProjectileImportKind.None => "none",
        CombatProjectileImportKind.Nonmagical => "nonmagical",
        CombatProjectileImportKind.Magical => "magical",
        CombatProjectileImportKind.CurrentWeapon => "current_weapon",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatBaseProjectileImportKind value) => value switch
    {
        CombatBaseProjectileImportKind.None => "none",
        CombatBaseProjectileImportKind.Nonmagical => "nonmagical",
        CombatBaseProjectileImportKind.Magical => "magical",
        CombatBaseProjectileImportKind.CurrentWeapon => "current_weapon",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatTargetSelectionImportKind value) => value switch
    {
        CombatTargetSelectionImportKind.SingleUnit => "single_unit",
        CombatTargetSelectionImportKind.MultiUnit => "multi_unit",
        CombatTargetSelectionImportKind.NearbyUnits => "nearby_units",
        CombatTargetSelectionImportKind.RandomChain => "random_chain",
        CombatTargetSelectionImportKind.Self => "self",
        CombatTargetSelectionImportKind.SingleCoord => "single_coord",
        CombatTargetSelectionImportKind.CoordPair => "coord_pair",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatUnitTargetResolutionImportKind value) => value switch
    {
        CombatUnitTargetResolutionImportKind.Aggregate => "aggregate",
        CombatUnitTargetResolutionImportKind.OrderedSlots => "ordered_slots",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatSelectionOrderImportKind value) => value switch
    {
        CombatSelectionOrderImportKind.Stable => "stable",
        CombatSelectionOrderImportKind.Manual => "manual",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatCastFootprintImportKind value) => value switch
    {
        CombatCastFootprintImportKind.Single => "single",
        CombatCastFootprintImportKind.Line2 => "line2",
        CombatCastFootprintImportKind.Square2 => "square2",
        CombatCastFootprintImportKind.Unordered => "unordered",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatSaveAbilityImportKind value) => value switch
    {
        CombatSaveAbilityImportKind.Strength => "strength",
        CombatSaveAbilityImportKind.Agility => "agility",
        CombatSaveAbilityImportKind.Constitution => "constitution",
        CombatSaveAbilityImportKind.Perception => "perception",
        CombatSaveAbilityImportKind.Intelligence => "intelligence",
        CombatSaveAbilityImportKind.Willpower => "willpower",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(DamageTagImportKind value) => value switch
    {
        DamageTagImportKind.PhysicalSlash => "physical_slash",
        DamageTagImportKind.PhysicalPierce => "physical_pierce",
        DamageTagImportKind.PhysicalBlunt => "physical_blunt",
        DamageTagImportKind.Fire => "fire",
        DamageTagImportKind.Freeze => "freeze",
        DamageTagImportKind.Lightning => "lightning",
        DamageTagImportKind.NegativeEnergy => "negative_energy",
        DamageTagImportKind.Force => "force",
        DamageTagImportKind.Psychic => "psychic",
        DamageTagImportKind.Radiant => "radiant",
        DamageTagImportKind.Thunder => "thunder",
        DamageTagImportKind.Magic => "magic",
        DamageTagImportKind.Acid => "acid",
        DamageTagImportKind.Poison => "poison",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(BattleTerrainImportKind value) => value switch
    {
        BattleTerrainImportKind.Land => "land",
        BattleTerrainImportKind.Forest => "forest",
        BattleTerrainImportKind.Water => "water",
        BattleTerrainImportKind.ShallowWater => "shallow_water",
        BattleTerrainImportKind.FlowingWater => "flowing_water",
        BattleTerrainImportKind.DeepWater => "deep_water",
        BattleTerrainImportKind.Ice => "ice",
        BattleTerrainImportKind.Mud => "mud",
        BattleTerrainImportKind.Spike => "spike",
        _ => throw Unknown(value),
    };

    internal static string GetWireValue(CombatCastSquare2Corner value) => value switch
    {
        CombatCastSquare2Corner.TopLeft => "top_left",
        CombatCastSquare2Corner.TopRight => "top_right",
        CombatCastSquare2Corner.BottomLeft => "bottom_left",
        CombatCastSquare2Corner.BottomRight => "bottom_right",
        _ => throw Unknown(value),
    };

    private static ArgumentOutOfRangeException Unknown<T>(T value) where T : struct =>
        new(nameof(value), value, "Unregistered root/combat import enum value.");

    private static bool Try<T>(
        string? value,
        string firstText,
        T first,
        string secondText,
        T second,
        out T result
    ) where T : struct
    {
        if (value == firstText) { result = first; return true; }
        if (value == secondText) { result = second; return true; }
        result = default;
        return false;
    }
}

internal static class SkillRootCombatSchemaValues
{
    internal static IReadOnlyList<string> Of(params string[] values) => Array.AsReadOnly(values);
}

internal sealed class SkillBlinkStrikePresentationStyleSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = Array.AsReadOnly(new[] { "none", "shadow_blink" });
}

internal sealed class SkillWindupPresentationStyleSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("none", "heavy_weapon");
}

internal sealed class SkillGroundPresentationStyleSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("none", "fireball", "directional_beam", "frost_collapse", "radial_wave", "frost_cone", "flame_cone", "arrow_rain", "meteor_fall", "hail_storm", "crystal_pike", "gravity_sink", "storm_call", "obsidian_shards", "rime_burst", "sandstorm", "arcane_cataclysm", "grave_mist", "tempest_ring", "sunflare_bomb", "terra_pulse", "thunderclap", "ball_lightning", "whiteout", "glitter_dust", "apocalypse_word", "hallucinatory_field", "living_meteor", "quicksand", "silence_orb", "skybreaker", "starfall_gate", "static_field", "storm_nexus", "wither_field", "cold_snap", "dispel_wave", "permafrost_field", "arcane_aegis", "mana_font", "mass_hypnosis", "null_zone", "sleep_dust", "spell_totem", "spellward", "arc_net", "fault_line", "flame_spear", "glacier_edge", "phase_beam", "soul_chain", "confusion_wave", "prism_spray", "scorch_wave", "snowblind", "inferno_pillar", "mud_wave", "phoenix_arc", "plasma_beam", "stone_spike", "thunder_lance", "void_spike", "ember_mine", "runic_trap", "mana_leech", "arcane_turret", "crystal_sentinel", "ember_wisp", "frost_sprite");
}

internal sealed class SkillAttackDeliveryKindSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of(
        "non_weapon", "projectile_spell", "ranged_weapon", "melee_weapon"
    );
}

internal sealed class SkillUnlockModeSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("standard", "composite_upgrade");
}

internal sealed class SkillRuntimeBehaviorSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of(
        "black_contract_push", "doom_shift", "black_crown_seal", "black_star_brand",
        "crown_break", "doom_sentence", "misstep_to_scheme", "practice_aura_activation"
    );
}

internal sealed class SkillCoreTransitionSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("inherit", "replace_sources_with_result");
}

internal sealed class SkillProgressionTierSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("basic", "intermediate", "advanced", "ultimate");
}

internal sealed class SkillAttributeModifierModeSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("flat", "percent");
}

internal sealed class SkillWeaponRangePolicySchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("current_weapon", "configured", "current_weapon_plus_configured");
}

internal sealed class SkillMasteryTriggerSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of(
        "skill_damage_dice_max", "weapon_attack_quality", "damage_dealt", "status_applied",
        "effect_applied", "incoming_attack_disadvantage", "incoming_physical_hit", "secondary_hit",
        "source_bound_weapon_bonus_damage", "terrain_effective_trigger",
        "terrain_extra_move_cost_paid", "terrain_attack_disadvantage_applied"
    );
}

internal sealed class SkillMasteryAmountSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("per_target_rank", "per_cast_hp_ratio");
}

internal sealed class SkillSpellFateSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("control_roll");
}

internal sealed class SkillSpellCriticalSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("mp_refund");
}

internal sealed class SkillBacklashSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("ground_anchor_drift");
}

internal sealed class SkillAreaOriginSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("target", "caster", "anchor_coord");
}

internal sealed class SkillAreaDirectionSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("target_vector", "target_vector_perpendicular", "caster_facing");
}

internal sealed class SkillBaseProjectileSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("none", "nonmagical", "magical", "current_weapon");
}

internal sealed class SkillTargetSelectionSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("single_unit", "multi_unit", "nearby_units", "random_chain", "self", "single_coord", "coord_pair");
}

internal sealed class SkillUnitTargetResolutionSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("aggregate", "ordered_slots");
}

internal sealed class SkillSelectionOrderSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("stable", "manual");
}

internal sealed class SkillCastFootprintSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("single", "line2", "square2", "unordered");
}

internal sealed class SkillSaveAbilitySchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("strength", "agility", "constitution", "perception", "intelligence", "willpower");
}

internal sealed class SkillDamageTagSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of(
        "physical_slash", "physical_pierce", "physical_blunt", "fire", "freeze",
        "lightning", "negative_energy", "force", "psychic", "radiant", "thunder",
        "magic", "acid", "poison"
    );
}

internal sealed class SkillTerrainSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of(
        "land", "forest", "water", "shallow_water", "flowing_water", "deep_water",
        "ice", "mud", "spike"
    );
}

internal sealed class SkillSquare2CornerSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = SkillRootCombatSchemaValues.Of("top_left", "top_right", "bottom_left", "bottom_right");
}
