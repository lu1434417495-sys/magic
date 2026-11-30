using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class BattleDamageResolver
{
    private readonly record struct DamageOutcomeResult(
        DamageEventResult Event,
        bool InvalidDamageTag,
        string ErrorCode,
        string Reason,
        string DamageTagSource,
        StringName DamageTag,
        int ResolvedDamage,
        bool BypassShield,
        bool BypassDeathPrevention,
        double ShieldAbsorptionPercent,
        int MinHpAfterDamage,
        bool LowLuckBlackStarWedgeTriggered,
        DamageDiceEventSnapshot DamageDiceEvent,
        IReadOnlyList<IncomingConversionPlan> IncomingConversions = null,
        int PostSaveFloorLimitedReduction = 0
    )
    {
        public DamageOutcomeResult WithResolvedDamage(int resolvedDamage)
        {
            int normalizedDamage = Math.Max(resolvedDamage, 0);
            DamageEventResult @event = Event;
            @event.ResolvedDamage = normalizedDamage;
            return this with { Event = @event, ResolvedDamage = normalizedDamage };
        }

        public DamageApplicationInput ToDamageApplicationInput(
            bool suppressDamageApplicationHook = false
        )
        {
            return new DamageApplicationInput(
                Event,
                Math.Max(ResolvedDamage, 0),
                BypassShield,
                BypassDeathPrevention,
                ShieldAbsorptionPercent,
                MinHpAfterDamage,
                LowLuckBlackStarWedgeTriggered,
                DamageDiceEvent,
                suppressDamageApplicationHook
            );
        }
    }

    private readonly record struct EquipmentAbilityTaggedBonusDamageRoll(
        StringName DamageTag,
        DicePoolRollResult Roll,
        bool Subtract,
        IReadOnlyList<StringName> MitigationBypassDamageTags,
        IReadOnlyList<StringName> MitigationBypassTiers,
        string SourceKey = "",
        StringName DamageSourceGroup = default,
        bool FixedSupplement = false
    );

    private static DicePoolRollResult FindEquipmentAbilityBonusDamageRoll(
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> rolls,
        StringName damageTag,
        bool subtract = false
    )
    {
        foreach (EquipmentAbilityTaggedBonusDamageRoll roll in rolls ?? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>())
        {
            if (roll.DamageTag == damageTag && roll.Subtract == subtract && roll.DamageSourceGroup == "")
                return roll.Roll;
        }
        return DicePoolRollResult.Empty;
    }

    private static IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> FindExtraEquipmentAbilityBonusDamageRolls(
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> rolls,
        StringName primaryDamageTag
    )
    {
        if (rolls == null || rolls.Count == 0)
            return Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>();
        var result = new List<EquipmentAbilityTaggedBonusDamageRoll>();
        foreach (EquipmentAbilityTaggedBonusDamageRoll roll in rolls)
        {
            if (
                roll.DamageTag != ""
                && (roll.DamageTag != primaryDamageTag || roll.DamageSourceGroup != "")
                && !roll.Subtract
                && !DicePoolRollIsEmpty(roll.Roll)
            )
            {
                result.Add(roll);
            }
        }
        return result.Count == 0 ? Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>() : result;
    }

    private DamageOutcomeResult ResolveDamageOutcome(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext
    )
    {
        return ResolveDamageOutcome(
            sourceUnit,
            targetUnit,
            effectDefinition,
            damageContext,
            out _
        );
    }

    private DamageOutcomeResult ResolveDamageOutcome(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext,
        out IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> extraEquipmentBonusRolls,
        int sourceEffectOrdinal = 0,
        bool? previewHasSequentialEquipmentSource = null
    )
    {
        extraEquipmentBonusRolls = Array.Empty<EquipmentAbilityTaggedBonusDamageRoll>();
        StringName damageTag = ResolveDamageTag(sourceUnit, effectDefinition);
        if (damageTag == "")
        {
            return BuildInvalidDamageTagOutcome(sourceUnit, effectDefinition);
        }
        if (
            effectDefinition?.Power == 0
            && _equipmentSpellAbsorptionPort is { } spellAbsorption
            && spellAbsorption.TryConsumeStoredSpellRelease(
                sourceUnit,
                damageContext?.SkillId ?? new StringName(""),
                damageContext?.BattleState,
                out BattleStoredSpellRelease storedRelease
            )
        )
        {
            if (storedRelease.DamageTag != damageTag)
                throw new InvalidOperationException(
                    "stored spell release damage tag does not match its authored damage effect"
                );
            if (damageContext?.IsPreview != true)
                damageContext?.DamageApplicationHookBatch?.AddChangedUnitId(
                    sourceUnit.unit_id
                );
            return ResolveStoredSpellReleaseDamageOutcome(
                sourceUnit,
                targetUnit,
                effectDefinition,
                damageContext.WithDamageSourceFacts(
                    damageContext.SourceFacts
                        .WithDamageNature(DamageNatureKind.Magical)
                        .ExcludingSpellAbsorption()
                ),
                storedRelease
            );
        }
        StringName rollMode = damageContext.DamageRollMode;
        IBattleEquipmentDamageQuery equipmentAbilityDamageQuery =
            _equipment_ability_damage_query;
        if (equipmentAbilityDamageQuery != null)
        {
            rollMode = equipmentAbilityDamageQuery.ResolveDamageRollModeOverride(
                new BattleEquipmentAbilityDamageRollModeContext
                {
                    SourceUnit = sourceUnit,
                    TargetUnit = targetUnit,
                    BattleState = damageContext?.BattleState,
                    CurrentRollMode = rollMode,
                    AttackSucceeded = damageContext.AttackSuccess,
                    CriticalHit = damageContext.CriticalHit,
                }
            );
        }
        DicePoolRollResult damageRoll = RollDamageDice(
            effectDefinition,
            true,
            "damage_dice",
            rollMode
        );
        DicePoolRollResult weaponRoll = RollWeaponDice(
            sourceUnit,
            targetUnit,
            effectDefinition,
            true,
            "weapon_damage_dice",
            rollMode
        );
        bool criticalHit = damageContext.CriticalHit;
        BattleEquipmentWeaponBurstPlan burst = _equipmentRangedRuntime?.PrepareWeaponBurst(
            sourceUnit, targetUnit, effectDefinition, damageContext);
        DicePoolRollResult burstWeaponRoll = DicePoolRollResult.Empty;
        if (burst != null)
        {
            BattleWeaponDiceValues baseWeaponDice = GetCurrentWeaponDamageDice(sourceUnit);
            int count = (int)Math.Min((long)Math.Max(baseWeaponDice.DiceCount, 0)
                * Math.Max(effectDefinition.WeaponDiceMultiplier, 1) * burst.WeaponDiceCopies, int.MaxValue);
            burstWeaponRoll = RollDicePool(count, baseWeaponDice.DiceSides, 0,
                "equipment_burst_weapon_dice", rollMode);
        }
        bool bonusConditionMet = HasBonusCondition(effectDefinition, sourceUnit, targetUnit);
        DicePoolRollResult nativeBonusDamageRoll =
            bonusConditionMet && !effectDefinition.BonusDamageSeparateEvent
            ? RollBonusDamageDice(effectDefinition, true, "bonus_damage_dice", rollMode)
            : DicePoolRollResult.Empty;
        DicePoolRollResult bonusDamageRoll = nativeBonusDamageRoll;
        SourceBoundWeaponBonusDamageRoll sourceBoundWeaponBonusRoll =
            RollSourceBoundWeaponBonusDamageDice(
                sourceUnit,
                targetUnit,
                !DicePoolRollIsEmpty(weaponRoll),
                rollMode
            );
        bonusDamageRoll = CombineDicePoolRolls(
            bonusDamageRoll,
            sourceBoundWeaponBonusRoll.Roll
        );
        IReadOnlyList<EquipmentAbilityTaggedBonusDamageRoll> equipmentBonusRolls =
            RollEquipmentAbilityBonusDamageDiceByTag(
                sourceUnit,
                targetUnit,
                damageContext,
                damageTag,
                !DicePoolRollIsEmpty(weaponRoll),
                rollMode,
                previewHasSequentialEquipmentSource
            );
        // §8.4：每次主直接伤害结算查询一次 per-effect 加骰，与 weapon-hit 旧 query
        // 的 tagged roll 按同一 damage tag 合并，进入本段相同倍率/save/mitigation 管线。
        equipmentBonusRolls = MergeEquipmentAbilityTaggedBonusRolls(
            equipmentBonusRolls,
            RollEquipmentAbilityDirectEffectBonusDamageDiceByTag(
                sourceUnit,
                targetUnit,
                effectDefinition,
                damageContext,
                damageTag,
                !DicePoolRollIsEmpty(weaponRoll),
                sourceEffectOrdinal,
                rollMode,
                previewHasSequentialEquipmentSource
            )
        );
        bool sequentialEquipment = damageContext.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect
            && (previewHasSequentialEquipmentSource ?? HasSequentialEquipmentSource(sourceUnit));
        if (!sequentialEquipment)
            bonusDamageRoll = CombineDicePoolRolls(bonusDamageRoll,
                FindEquipmentAbilityBonusDamageRoll(equipmentBonusRolls, damageTag));
        DicePoolRollResult equipmentDamagePenaltyRoll =
            FindEquipmentAbilityBonusDamageRoll(
                equipmentBonusRolls,
                damageTag,
                subtract: true
            );
        extraEquipmentBonusRolls = FindExtraEquipmentAbilityBonusDamageRolls(
            equipmentBonusRolls, sequentialEquipment ? new StringName("") : damageTag);
        if (burst?.BonusDice?.Terms.Count > 0)
        {
            var burstRolls = new List<EquipmentAbilityTaggedBonusDamageRoll>(extraEquipmentBonusRolls);
            var term = burst.BonusDice.Terms[0];
            burstRolls.Add(new EquipmentAbilityTaggedBonusDamageRoll(burst.DamageTag,
                RollDicePool(term.DiceCount, term.DiceSides, 0, "equipment_burst_fixed_dice", rollMode),
                false, Array.Empty<StringName>(), Array.Empty<StringName>(), burst.SourceKey,
                new StringName("equipment_weapon_burst"), FixedSupplement: true));
            extraEquipmentBonusRolls = burstRolls.AsReadOnly();
        }
        DicePoolRollResult criticalDamageRoll =
            criticalHit && damageRoll.HasDice
                ? RollDamageDice(
                    effectDefinition,
                    false,
                    "critical_extra_damage_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        DicePoolRollResult criticalWeaponRoll =
            criticalHit && weaponRoll.HasDice
                ? RollWeaponDice(
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    false,
                    "critical_extra_weapon_damage_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        DicePoolRollResult criticalBonusDamageRoll =
            criticalHit && bonusDamageRoll.HasDice
                ? RollBonusDamageDice(
                    effectDefinition,
                    false,
                    "critical_extra_bonus_damage_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        TraitTriggerResultSnapshot traitCritResult = ResolveCritTraitResult(
            sourceUnit,
            targetUnit,
            effectDefinition,
            criticalHit
        );
        DicePoolRollResult traitExtraWeaponRoll = traitCritResult.Triggered
            ? RollDicePool(
                traitCritResult.ExtraWeaponDiceCount,
                traitCritResult.ExtraWeaponDiceSides,
                0,
                "trait_extra_weapon_damage_dice",
                rollMode
            )
            : DicePoolRollResult.Empty;
        DicePoolRollResult consumedStackRoll = RollConsumedStackDice(
            sourceUnit,
            effectDefinition,
            rollMode
        );

        BattleEquipmentSpellCast spellCast = ResolveEquipmentSpell(sourceUnit, damageContext);
        DicePoolRollResult spellBonus = RollEquipmentSpellMainBonus(spellCast, targetUnit, damageTag, damageContext, rollMode, out int spellFlat);
        int baseDamage =
            Math.Max(effectDefinition?.Power ?? 0, 0)
            + weaponRoll.TotalWithBonus
            + burstWeaponRoll.Total
            + damageRoll.TotalWithBonus
            + bonusDamageRoll.TotalWithBonus
            + criticalWeaponRoll.Total
            + criticalDamageRoll.Total
            + criticalBonusDamageRoll.Total
            + traitExtraWeaponRoll.Total
            + consumedStackRoll.Total
            - equipmentDamagePenaltyRoll.TotalWithBonus
            + spellBonus.TotalWithBonus + spellFlat;
        int nativeBaseDamage =
            Math.Max(effectDefinition?.Power ?? 0, 0)
            + weaponRoll.TotalWithBonus
            + burstWeaponRoll.Total
            + damageRoll.TotalWithBonus
            + nativeBonusDamageRoll.TotalWithBonus
            + criticalWeaponRoll.Total
            + criticalDamageRoll.Total
            + criticalBonusDamageRoll.Total
            + traitExtraWeaponRoll.Total
            + consumedStackRoll.Total;
        int equipmentBaseDamage = baseDamage - nativeBaseDamage;
        double offenseMultiplier = BuildOffenseMultiplier(
            sourceUnit,
            targetUnit,
            effectDefinition,
            damageContext
        );
        offenseMultiplier *= 1.0 + (spellCast?.DamageBonus(damageTag) ?? 0) / 100.0;
        int rangedMultiplierPercent =
            _equipmentRangedRuntime?.ResolveMainDirectDamageMultiplierPercent(
                sourceUnit,
                targetUnit,
                damageContext
            ) ?? 100;
        double rangedMultiplier = Math.Max(rangedMultiplierPercent, 100) / 100.0;
        int rolledDamage = Math.Max(
            RoundToInt(
                (nativeBaseDamage * rangedMultiplier + equipmentBaseDamage)
                * offenseMultiplier
            ),
            0
        );
        var conversionRolls = CreateIncomingConversionRollSnapshot(
            sourceUnit, targetUnit, damageContext, damageTag, rolledDamage);
        MitigationTierResolution mitigationTierResult = ResolveMitigationTierResult(
            targetUnit,
            damageTag,
            effectDefinition?.MitigationBypassDamageTags,
            effectDefinition?.MitigationBypassTiers,
            damageContext?.BattleState,
            sourceUnit,
            damageContext,
            effectDefinition,
            conversionRolls
        );
        StringName mitigationTier = mitigationTierResult.Tier;
        if (mitigationTier == MitigationTierHalf && spellCast?.IgnoresHalf(damageTag) == true)
        {
            mitigationTier = MitigationTierNormal;
            mitigationTierResult = mitigationTierResult with { Tier = MitigationTierNormal };
        }
        int tierAdjustedDamage = rolledDamage;
        if (mitigationTier == MitigationTierImmune)
        {
            tierAdjustedDamage = 0;
        }
        else if (mitigationTier == MitigationTierHalf)
        {
            tierAdjustedDamage /= 2;
        }

        FixedMitigationResult mitigation = BuildFixedMitigation(
            sourceUnit,
            targetUnit,
            effectDefinition,
            damageTag,
            damageContext,
            conversionRolls
        );
        FixedMitigationResult conversionMitigation = CopyConversionMitigation(mitigation);
        int conversionGuardIgnoreBudget = HasStatusEffect(targetUnit, StatusBlackStarBrandEliteGuardWindow)
            ? BlackStarBrandGuardIgnoreFlat : 0;
        ApplyBlackStarBrandGuardIgnore(mitigation, targetUnit);
        bool lowLuckBlackStarWedgeTriggered = ApplyLowLuckBlackStarWedgeGuardIgnore(
            mitigation,
            sourceUnit
        );
        conversionMitigation.GuardIgnoreApplied = conversionGuardIgnoreBudget
            + (lowLuckBlackStarWedgeTriggered ? LowLuckRelicRules.BlackStarWedgeGuardIgnoreFlat : 0);
        TrimFixedMitigationSources(mitigation);
        int buffReduction = mitigation.BuffReduction;
        int stanceReduction = mitigation.StanceReduction;
        int passiveReduction = mitigation.PassiveReduction;
        int contentDr = mitigation.ContentDr;
        int guardBlock = mitigation.GuardBlock;
        int guardIgnoreApplied = mitigation.GuardIgnoreApplied;
        int fixedMitigationTotal = mitigation.Total;
        int resolvedDamage = Math.Max(
            tierAdjustedDamage - fixedMitigationTotal,
            ResolveFixedMitigationDamageFloor(tierAdjustedDamage, mitigation)
        );
        DamageDiceEventFlags damageDiceEventFlags = BuildDamageDiceEventFlags(
            criticalHit,
            damageRoll,
            weaponRoll,
            bonusDamageRoll
        );

        DamageDiceEventSnapshot diceSnapshot = damageDiceEventFlags.Snapshot;
        DamageEventResult result = new()
        {
            DamageTag = damageTag,
            MitigationTier = AttackEffectResolutionResultReader.ParseMitigationTier(
                mitigationTier
            ),
            MitigationSources = mitigationTierResult.Sources,
            ImmunityRecoveryTiers = mitigationTierResult.ImmunityRecoveryTiers,
            BaseDamage = baseDamage,
            CriticalHit = criticalHit,
            AddWeaponDice = ShouldAddWeaponDice(effectDefinition),
            DamageDice = damageRoll.ToDamageDiceRollDetail(),
            BonusConditionMet = bonusConditionMet,
            BonusDamageDice = CombineDicePoolRolls(bonusDamageRoll, spellBonus).ToDamageDiceRollDetail(),
            WeaponDamageDice = weaponRoll.ToDamageDiceRollDetail(),
            CriticalExtraDamageDice = criticalDamageRoll.ToDamageDiceRollDetail(),
            CriticalExtraBonusDamageDice = criticalBonusDamageRoll.ToDamageDiceRollDetail(),
            CriticalExtraWeaponDamageDice = criticalWeaponRoll.ToDamageDiceRollDetail(),
            WeaponBurstDamageDice = burstWeaponRoll.ToDamageDiceRollDetail(),
            TraitExtraWeaponDamageDice = traitExtraWeaponRoll.ToDamageDiceRollDetail(),
            SourceBoundWeaponBonusSkillIds =
                sourceBoundWeaponBonusRoll.SkillIds != null
                    ? new List<StringName>(sourceBoundWeaponBonusRoll.SkillIds).ToArray()
                    : Array.Empty<StringName>(),
            OffenseMultiplier = offenseMultiplier,
            RolledDamage = rolledDamage,
            TierAdjustedDamage = tierAdjustedDamage,
            ResolvedDamage = resolvedDamage,
            BuffReduction = buffReduction,
            StanceReduction = stanceReduction,
            PassiveReduction = passiveReduction,
            ContentDr = contentDr,
            GuardBlock = guardBlock,
            GuardIgnoreApplied = guardIgnoreApplied,
            FixedMitigationSourceLabels =
                mitigation.SourceLabels(),
            LowLuckBlackStarWedgeTriggered = lowLuckBlackStarWedgeTriggered,
            FixedMitigationTotal = fixedMitigationTotal,
            FullyAbsorbedByMitigation =
                resolvedDamage <= 0
                && mitigationTier != MitigationTierImmune
                && tierAdjustedDamage > 0,
            TraitTriggerResults = traitCritResult.Triggered
                ? new[] { traitCritResult.ToEventResult() }
                : Array.Empty<TraitTriggerEventResult>(),
            DamageDiceHighTotalRoll = diceSnapshot.DamageDiceHighTotalRoll,
            DamageDiceHighTotalRollReason = diceSnapshot.DamageDiceHighTotalRollReason,
            SkillDamageDiceIsMax = diceSnapshot.SkillDamageDiceIsMax,
            SkillDamageDiceIsMaxReason = diceSnapshot.SkillDamageDiceIsMaxReason,
            WeaponDamageDiceIsMax = diceSnapshot.WeaponDamageDiceIsMax,
            WeaponDamageDiceIsMaxReason = diceSnapshot.WeaponDamageDiceIsMaxReason,
        };
        return new DamageOutcomeResult(
            result,
            false,
            "",
            "",
            "",
            damageTag,
            resolvedDamage,
            false,
            false,
            100.0,
            0,
            lowLuckBlackStarWedgeTriggered,
            damageDiceEventFlags.Snapshot,
            BuildIncomingConversionPlans(sourceUnit, targetUnit, effectDefinition, damageContext,
                damageTag, rolledDamage, mitigationTierResult, conversionMitigation, conversionRolls),
            mitigation.EquipmentFloorLimitedReduction
        );
    }

    private DamageOutcomeResult ResolveStoredSpellReleaseDamageOutcome(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext,
        BattleStoredSpellRelease release
    )
    {
        int rolledDamage = Math.Max(release.Damage, 0);
        StringName damageTag = release.DamageTag;
        BattleIncomingDamageConversionRollSnapshot conversionRolls =
            CreateIncomingConversionRollSnapshot(
                sourceUnit,
                targetUnit,
                damageContext,
                damageTag,
                rolledDamage
            );
        MitigationTierResolution tierResult = ResolveMitigationTierResult(
            targetUnit,
            damageTag,
            effectDefinition?.MitigationBypassDamageTags,
            effectDefinition?.MitigationBypassTiers,
            damageContext?.BattleState,
            sourceUnit,
            damageContext,
            effectDefinition,
            conversionRolls
        );
        StringName tier = tierResult.Tier;
        int tierAdjustedDamage = tier == MitigationTierImmune
            ? 0
            : tier == MitigationTierHalf
                ? rolledDamage / 2
                : rolledDamage;
        FixedMitigationResult mitigation = BuildFixedMitigation(
            sourceUnit,
            targetUnit,
            effectDefinition,
            damageTag,
            damageContext,
            conversionRolls
        );
        FixedMitigationResult conversionMitigation = CopyConversionMitigation(mitigation);
        int conversionGuardIgnoreBudget = HasStatusEffect(
            targetUnit,
            StatusBlackStarBrandEliteGuardWindow
        )
            ? BlackStarBrandGuardIgnoreFlat
            : 0;
        ApplyBlackStarBrandGuardIgnore(mitigation, targetUnit);
        bool lowLuckTriggered = ApplyLowLuckBlackStarWedgeGuardIgnore(
            mitigation,
            sourceUnit
        );
        conversionMitigation.GuardIgnoreApplied = conversionGuardIgnoreBudget
            + (lowLuckTriggered ? LowLuckRelicRules.BlackStarWedgeGuardIgnoreFlat : 0);
        TrimFixedMitigationSources(mitigation);
        int resolvedDamage = Math.Max(
            tierAdjustedDamage - mitigation.Total,
            ResolveFixedMitigationDamageFloor(tierAdjustedDamage, mitigation)
        );
        DamageEventResult result = new()
        {
            DamageTag = damageTag,
            MitigationTier = AttackEffectResolutionResultReader.ParseMitigationTier(tier),
            MitigationSources = tierResult.Sources,
            ImmunityRecoveryTiers = tierResult.ImmunityRecoveryTiers,
            BaseDamage = rolledDamage,
            CriticalHit = false,
            OffenseMultiplier = 1.0,
            RolledDamage = rolledDamage,
            TierAdjustedDamage = tierAdjustedDamage,
            ResolvedDamage = resolvedDamage,
            BuffReduction = mitigation.BuffReduction,
            StanceReduction = mitigation.StanceReduction,
            PassiveReduction = mitigation.PassiveReduction,
            ContentDr = mitigation.ContentDr,
            GuardBlock = mitigation.GuardBlock,
            GuardIgnoreApplied = mitigation.GuardIgnoreApplied,
            FixedMitigationSourceLabels = mitigation.SourceLabels(),
            FixedMitigationTotal = mitigation.Total,
            FullyAbsorbedByMitigation = resolvedDamage <= 0
                && tier != MitigationTierImmune
                && tierAdjustedDamage > 0,
            LowLuckBlackStarWedgeTriggered = lowLuckTriggered,
            TraitTriggerResults = Array.Empty<TraitTriggerEventResult>(),
            SourceBoundWeaponBonusSkillIds = Array.Empty<StringName>(),
        };
        return new DamageOutcomeResult(
            result,
            false,
            "",
            "",
            "stored_spell_release",
            damageTag,
            resolvedDamage,
            false,
            false,
            100.0,
            0,
            lowLuckTriggered,
            DamageDiceEventSnapshot.Empty,
            BuildIncomingConversionPlans(
                sourceUnit,
                targetUnit,
                effectDefinition,
                damageContext,
                damageTag,
                rolledDamage,
                tierResult,
                conversionMitigation,
                conversionRolls
            ),
            mitigation.EquipmentFloorLimitedReduction
        );
    }

    private DamageOutcomeResult ResolveExtraDamageSegmentOutcome(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        CombatDamageSegmentDefinition segment,
        DamageResolutionContext damageContext
    )
    {
        if (segment == null)
        {
            return BuildInvalidDamageTagOutcomeFromTag("");
        }
        StringName damageTag = ProgressionDataUtils.to_string_name(segment.DamageTag);
        if (DamageTagContentRules.ToDamageTagKind(damageTag) == DamageTagKind.Unknown)
        {
            return BuildInvalidDamageTagOutcomeFromTag(damageTag);
        }

        DamageResolutionContext resolvedContext =
            damageContext ?? DamageResolutionContext.Empty();
        bool criticalHit =
            resolvedContext.CriticalHit && segment.DoubleDiceOnCritical;
        StringName rollMode = resolvedContext.DamageRollMode;
        IBattleEquipmentDamageQuery equipmentAbilityDamageQuery =
            _equipment_ability_damage_query;
        if (equipmentAbilityDamageQuery != null)
        {
            rollMode = equipmentAbilityDamageQuery.ResolveDamageRollModeOverride(
                new BattleEquipmentAbilityDamageRollModeContext
                {
                    SourceUnit = sourceUnit,
                    TargetUnit = targetUnit,
                    BattleState = damageContext?.BattleState,
                    CurrentRollMode = rollMode,
                    AttackSucceeded = resolvedContext.AttackSuccess,
                    CriticalHit = criticalHit,
                }
            );
        }

        DicePoolRollResult damageRoll = RollDicePool(
            Math.Max(segment.DiceCount, 0),
            Math.Max(segment.DiceSides, 0),
            segment.DiceBonus,
            "extra_damage_segment_dice",
            rollMode
        );
        DicePoolRollResult criticalDamageRoll =
            criticalHit && damageRoll.HasDice
                ? RollDicePool(
                    Math.Max(segment.DiceCount, 0),
                    Math.Max(segment.DiceSides, 0),
                    0,
                    "critical_extra_damage_segment_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        int baseDamage =
            Math.Max(segment.Power, 0)
            + damageRoll.TotalWithBonus
            + criticalDamageRoll.Total;
        double offenseMultiplier =
            BuildOffenseMultiplier(sourceUnit, targetUnit, effectDefinition, damageContext)
            * Math.Max(segment.PreResistanceDamageMultiplier, 0.0)
            * Math.Max(
                _equipmentRangedRuntime?.ResolveMainDirectDamageMultiplierPercent(
                    sourceUnit,
                    targetUnit,
                    damageContext
                ) ?? 100,
                100
            ) / 100.0;
        BattleEquipmentSpellCast spellCast = ResolveEquipmentSpell(sourceUnit, damageContext);
        offenseMultiplier *= 1.0 + (spellCast?.DamageBonus(damageTag) ?? 0) / 100.0;
        int rolledDamage = Math.Max(RoundToInt(baseDamage * offenseMultiplier), 0);
        IReadOnlyList<StringName> mitigationBypassDamageTags =
            segment.MitigationBypassDamageTags != null
            && segment.MitigationBypassDamageTags.Count > 0
                ? segment.MitigationBypassDamageTags
                : effectDefinition?.MitigationBypassDamageTags;
        IReadOnlyList<StringName> mitigationBypassTiers =
            segment.MitigationBypassTiers != null
            && segment.MitigationBypassTiers.Count > 0
                ? segment.MitigationBypassTiers
                : effectDefinition?.MitigationBypassTiers;
        var conversionRolls = CreateIncomingConversionRollSnapshot(
            sourceUnit, targetUnit, damageContext, damageTag, rolledDamage);
        MitigationTierResolution mitigationTierResult = ResolveMitigationTierResult(
            targetUnit,
            damageTag,
            mitigationBypassDamageTags,
            mitigationBypassTiers,
            damageContext?.BattleState,
            sourceUnit,
            damageContext,
            effectDefinition,
            conversionRolls
        );
        StringName mitigationTier = mitigationTierResult.Tier;
        if (mitigationTier == MitigationTierHalf && spellCast?.IgnoresHalf(damageTag) == true)
        {
            mitigationTier = MitigationTierNormal;
            mitigationTierResult = mitigationTierResult with { Tier = MitigationTierNormal };
        }
        int tierAdjustedDamage = rolledDamage;
        if (mitigationTier == MitigationTierImmune)
        {
            tierAdjustedDamage = 0;
        }
        else if (mitigationTier == MitigationTierHalf)
        {
            tierAdjustedDamage /= 2;
        }

        FixedMitigationResult mitigation = BuildFixedMitigation(
            sourceUnit,
            targetUnit,
            effectDefinition,
            damageTag,
            damageContext,
            conversionRolls
        );
        FixedMitigationResult conversionMitigation = CopyConversionMitigation(mitigation);
        int conversionGuardIgnoreBudget = HasStatusEffect(targetUnit, StatusBlackStarBrandEliteGuardWindow)
            ? BlackStarBrandGuardIgnoreFlat : 0;
        ApplyBlackStarBrandGuardIgnore(mitigation, targetUnit);
        bool lowLuckBlackStarWedgeTriggered = ApplyLowLuckBlackStarWedgeGuardIgnore(
            mitigation,
            sourceUnit
        );
        conversionMitigation.GuardIgnoreApplied = conversionGuardIgnoreBudget
            + (lowLuckBlackStarWedgeTriggered ? LowLuckRelicRules.BlackStarWedgeGuardIgnoreFlat : 0);
        TrimFixedMitigationSources(mitigation);
        int resolvedDamage = Math.Max(
            tierAdjustedDamage - mitigation.Total,
            ResolveFixedMitigationDamageFloor(tierAdjustedDamage, mitigation)
        );
        DamageDiceEventFlags damageDiceEventFlags = BuildDamageDiceEventFlags(
            criticalHit,
            damageRoll,
            DicePoolRollResult.Empty
        );
        DamageDiceEventSnapshot diceSnapshot = damageDiceEventFlags.Snapshot;
        DamageEventResult result = new()
        {
            DamageTag = damageTag,
            MitigationTier = AttackEffectResolutionResultReader.ParseMitigationTier(
                mitigationTier
            ),
            MitigationSources = mitigationTierResult.Sources,
            ImmunityRecoveryTiers = mitigationTierResult.ImmunityRecoveryTiers,
            BaseDamage = baseDamage,
            CriticalHit = criticalHit,
            AddWeaponDice = false,
            DamageDice = damageRoll.ToDamageDiceRollDetail(),
            BonusConditionMet = false,
            BonusDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            WeaponDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            CriticalExtraDamageDice = criticalDamageRoll.ToDamageDiceRollDetail(),
            CriticalExtraBonusDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            CriticalExtraWeaponDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            TraitExtraWeaponDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            OffenseMultiplier = offenseMultiplier,
            RolledDamage = rolledDamage,
            TierAdjustedDamage = tierAdjustedDamage,
            ResolvedDamage = resolvedDamage,
            BuffReduction = mitigation.BuffReduction,
            StanceReduction = mitigation.StanceReduction,
            PassiveReduction = mitigation.PassiveReduction,
            ContentDr = mitigation.ContentDr,
            GuardBlock = mitigation.GuardBlock,
            GuardIgnoreApplied = mitigation.GuardIgnoreApplied,
            FixedMitigationSourceLabels = mitigation.SourceLabels(),
            LowLuckBlackStarWedgeTriggered = lowLuckBlackStarWedgeTriggered,
            FixedMitigationTotal = mitigation.Total,
            FullyAbsorbedByMitigation =
                resolvedDamage <= 0
                && mitigationTier != MitigationTierImmune
                && tierAdjustedDamage > 0,
            TraitTriggerResults = Array.Empty<TraitTriggerEventResult>(),
            DamageDiceHighTotalRoll = diceSnapshot.DamageDiceHighTotalRoll,
            DamageDiceHighTotalRollReason = diceSnapshot.DamageDiceHighTotalRollReason,
            SkillDamageDiceIsMax = diceSnapshot.SkillDamageDiceIsMax,
            SkillDamageDiceIsMaxReason = diceSnapshot.SkillDamageDiceIsMaxReason,
            WeaponDamageDiceIsMax = diceSnapshot.WeaponDamageDiceIsMax,
            WeaponDamageDiceIsMaxReason = diceSnapshot.WeaponDamageDiceIsMaxReason,
        };
        return new DamageOutcomeResult(
            result,
            false,
            "",
            "",
            "",
            damageTag,
            resolvedDamage,
            false,
            false,
            100.0,
            0,
            lowLuckBlackStarWedgeTriggered,
            damageDiceEventFlags.Snapshot,
            BuildIncomingConversionPlans(sourceUnit, targetUnit, effectDefinition, damageContext,
                damageTag, rolledDamage, mitigationTierResult, conversionMitigation, conversionRolls,
                mitigationBypassDamageTags, mitigationBypassTiers),
            mitigation.EquipmentFloorLimitedReduction
        );
    }

    private bool TryResolveConditionalBonusWeaponDamageOutcome(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext,
        out DamageOutcomeResult outcome
    )
    {
        outcome = default;
        bool hasSeparateBonusDice =
            effectDefinition?.BonusDamageSeparateEvent == true
            && effectDefinition.BonusDamageDiceCount > 0
            && effectDefinition.BonusDamageDiceSides > 0;
        if (
            sourceUnit == null
            || targetUnit == null
            || effectDefinition == null
            || (
                effectDefinition.BonusWeaponDiceMultiplier <= 0
                && !hasSeparateBonusDice
            )
            || !HasBonusCondition(effectDefinition, sourceUnit, targetUnit)
        )
        {
            return false;
        }

        StringName damageTag = ResolveDamageTag(sourceUnit, effectDefinition);
        if (damageTag == "")
        {
            outcome = BuildInvalidDamageTagOutcome(sourceUnit, effectDefinition);
            return true;
        }
        BattleWeaponDiceValues weaponDice = GetCurrentWeaponDamageDice(sourceUnit);
        if (
            effectDefinition.BonusWeaponDiceMultiplier > 0
            && !weaponDice.HasUsableDice
        )
            return false;

        StringName rollMode =
            (damageContext ?? DamageResolutionContext.Empty()).DamageRollMode;
        int diceCount =
            effectDefinition.BonusWeaponDiceMultiplier > 0
                ? (int)Math.Min(
                    (long)Math.Max(weaponDice.DiceCount, 0)
                        * effectDefinition.BonusWeaponDiceMultiplier,
                    int.MaxValue
                )
                : 0;
        DicePoolRollResult weaponRoll =
            diceCount > 0
                ? RollDicePool(
                    diceCount,
                    Math.Max(weaponDice.DiceSides, 0),
                    0,
                    "conditional_bonus_weapon_damage_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        DicePoolRollResult bonusDamageRoll =
            hasSeparateBonusDice
                ? RollBonusDamageDice(
                    effectDefinition,
                    true,
                    "separate_conditional_bonus_damage_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        bool criticalHit = damageContext?.CriticalHit == true;
        DicePoolRollResult criticalWeaponRoll =
            criticalHit && weaponRoll.HasDice
                ? RollDicePool(
                    diceCount,
                    Math.Max(weaponDice.DiceSides, 0),
                    0,
                    "critical_extra_conditional_bonus_weapon_damage_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        DicePoolRollResult criticalBonusDamageRoll =
            criticalHit && bonusDamageRoll.HasDice
                ? RollBonusDamageDice(
                    effectDefinition,
                    false,
                    "critical_extra_separate_conditional_bonus_damage_dice",
                    rollMode
                )
                : DicePoolRollResult.Empty;
        int baseDamage =
            weaponRoll.TotalWithBonus
            + criticalWeaponRoll.TotalWithBonus
            + bonusDamageRoll.TotalWithBonus
            + criticalBonusDamageRoll.TotalWithBonus;
        double offenseMultiplier = BuildOffenseMultiplier(
            sourceUnit,
            targetUnit,
            effectDefinition
        );
        int rolledDamage = Math.Max(RoundToInt(baseDamage * offenseMultiplier), 0);
        var conversionRolls = CreateIncomingConversionRollSnapshot(
            sourceUnit, targetUnit, damageContext, damageTag, rolledDamage);
        MitigationTierResolution mitigationTierResult = ResolveMitigationTierResult(
            targetUnit,
            damageTag,
            effectDefinition.MitigationBypassDamageTags,
            effectDefinition.MitigationBypassTiers,
            damageContext?.BattleState,
            sourceUnit,
            damageContext,
            effectDefinition,
            conversionRolls
        );
        StringName mitigationTier = mitigationTierResult.Tier;
        int tierAdjustedDamage = rolledDamage;
        if (mitigationTier == MitigationTierImmune)
            tierAdjustedDamage = 0;
        else if (mitigationTier == MitigationTierHalf)
            tierAdjustedDamage /= 2;

        FixedMitigationResult mitigation = BuildFixedMitigation(
            sourceUnit,
            targetUnit,
            effectDefinition,
            damageTag,
            damageContext,
            conversionRolls
        );
        FixedMitigationResult conversionMitigation = CopyConversionMitigation(mitigation);
        int conversionGuardIgnoreBudget = HasStatusEffect(targetUnit, StatusBlackStarBrandEliteGuardWindow)
            ? BlackStarBrandGuardIgnoreFlat : 0;
        ApplyBlackStarBrandGuardIgnore(mitigation, targetUnit);
        bool lowLuckBlackStarWedgeTriggered = ApplyLowLuckBlackStarWedgeGuardIgnore(
            mitigation,
            sourceUnit
        );
        conversionMitigation.GuardIgnoreApplied = conversionGuardIgnoreBudget
            + (lowLuckBlackStarWedgeTriggered ? LowLuckRelicRules.BlackStarWedgeGuardIgnoreFlat : 0);
        TrimFixedMitigationSources(mitigation);
        int resolvedDamage = Math.Max(
            tierAdjustedDamage - mitigation.Total,
            ResolveFixedMitigationDamageFloor(tierAdjustedDamage, mitigation)
        );
        DamageDiceEventFlags damageDiceEventFlags = BuildDamageDiceEventFlags(
            criticalHit,
            DicePoolRollResult.Empty,
            weaponRoll,
            bonusDamageRoll
        );
        DamageDiceEventSnapshot diceSnapshot = damageDiceEventFlags.Snapshot;
        DamageEventResult result = new()
        {
            DamageTag = damageTag,
            MitigationTier = AttackEffectResolutionResultReader.ParseMitigationTier(
                mitigationTier
            ),
            MitigationSources = mitigationTierResult.Sources,
            ImmunityRecoveryTiers = mitigationTierResult.ImmunityRecoveryTiers,
            BaseDamage = baseDamage,
            CriticalHit = criticalHit,
            AddWeaponDice = weaponRoll.HasDice,
            DamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            BonusConditionMet = true,
            BonusConditionKind = effectDefinition.BonusConditionKind,
            BonusDamageDice = bonusDamageRoll.ToDamageDiceRollDetail(),
            WeaponDamageDice = weaponRoll.ToDamageDiceRollDetail(),
            CriticalExtraDamageDice =
                DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            CriticalExtraBonusDamageDice =
                criticalBonusDamageRoll.ToDamageDiceRollDetail(),
            CriticalExtraWeaponDamageDice =
                criticalWeaponRoll.ToDamageDiceRollDetail(),
            TraitExtraWeaponDamageDice =
                DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            OffenseMultiplier = offenseMultiplier,
            RolledDamage = rolledDamage,
            TierAdjustedDamage = tierAdjustedDamage,
            ResolvedDamage = resolvedDamage,
            BuffReduction = mitigation.BuffReduction,
            StanceReduction = mitigation.StanceReduction,
            PassiveReduction = mitigation.PassiveReduction,
            ContentDr = mitigation.ContentDr,
            GuardBlock = mitigation.GuardBlock,
            GuardIgnoreApplied = mitigation.GuardIgnoreApplied,
            FixedMitigationSourceLabels = mitigation.SourceLabels(),
            LowLuckBlackStarWedgeTriggered = lowLuckBlackStarWedgeTriggered,
            FixedMitigationTotal = mitigation.Total,
            FullyAbsorbedByMitigation =
                resolvedDamage <= 0
                && mitigationTier != MitigationTierImmune
                && tierAdjustedDamage > 0,
            TraitTriggerResults = Array.Empty<TraitTriggerEventResult>(),
            DamageDiceHighTotalRoll = diceSnapshot.DamageDiceHighTotalRoll,
            DamageDiceHighTotalRollReason =
                diceSnapshot.DamageDiceHighTotalRollReason,
            SkillDamageDiceIsMax = diceSnapshot.SkillDamageDiceIsMax,
            SkillDamageDiceIsMaxReason =
                diceSnapshot.SkillDamageDiceIsMaxReason,
            WeaponDamageDiceIsMax = diceSnapshot.WeaponDamageDiceIsMax,
            WeaponDamageDiceIsMaxReason =
                diceSnapshot.WeaponDamageDiceIsMaxReason,
        };
        outcome = new DamageOutcomeResult(
            result,
            false,
            "",
            "",
            "",
            damageTag,
            resolvedDamage,
            false,
            false,
            100.0,
            0,
            lowLuckBlackStarWedgeTriggered,
            diceSnapshot,
            BuildIncomingConversionPlans(sourceUnit, targetUnit, effectDefinition, damageContext,
                damageTag, rolledDamage, mitigationTierResult, conversionMitigation, conversionRolls),
            mitigation.EquipmentFloorLimitedReduction
        );
        return true;
    }

    private DamageOutcomeResult ResolveEquipmentAbilityBonusDamageOutcome(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext,
        EquipmentAbilityTaggedBonusDamageRoll taggedRoll
    )
    {
        StringName damageTag = ProgressionDataUtils.to_string_name(taggedRoll.DamageTag);
        if (DamageTagContentRules.ToDamageTagKind(damageTag) == DamageTagKind.Unknown)
        {
            return BuildInvalidDamageTagOutcomeFromTag(damageTag);
        }

        DicePoolRollResult bonusDamageRoll = taggedRoll.Roll;
        bool criticalHit = damageContext?.CriticalHit == true;
        // §8.4 origin 防递归：equipment bonus 追加段对 mitigation query 显式标注
        // equipment_bonus，不冒充 main_direct_effect，也不再触发 per-effect 加骰。
        DamageResolutionContext bonusDamageContext =
            (damageContext ?? DamageResolutionContext.Empty())
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus);
        if (taggedRoll.FixedSupplement)
            bonusDamageContext = bonusDamageContext.WithDamageMultiplierPolicy(
                BattleDamageMultiplierPolicy.FixedEquipmentSupplement);
        int baseDamage = bonusDamageRoll.TotalWithBonus;
        double offenseMultiplier = taggedRoll.FixedSupplement
            ? BuildOffenseMultiplier(sourceUnit, targetUnit, effectDefinition, bonusDamageContext)
            : BuildOffenseMultiplier(sourceUnit, targetUnit, effectDefinition);
        int rolledDamage = Math.Max(RoundToInt(baseDamage * offenseMultiplier), 0);
        var conversionRolls = CreateIncomingConversionRollSnapshot(
            sourceUnit, targetUnit, bonusDamageContext, damageTag, rolledDamage);
        MitigationTierResolution mitigationTierResult = ResolveMitigationTierResult(
            targetUnit,
            damageTag,
            taggedRoll.MitigationBypassDamageTags,
            taggedRoll.MitigationBypassTiers,
            bonusDamageContext.BattleState,
            sourceUnit,
            bonusDamageContext,
            effectDefinition,
            conversionRolls
        );
        StringName mitigationTier = mitigationTierResult.Tier;
        int tierAdjustedDamage = rolledDamage;
        if (mitigationTier == MitigationTierImmune)
        {
            tierAdjustedDamage = 0;
        }
        else if (mitigationTier == MitigationTierHalf)
        {
            tierAdjustedDamage /= 2;
        }

        FixedMitigationResult mitigation = BuildFixedMitigation(
            sourceUnit,
            targetUnit,
            effectDefinition,
            damageTag,
            damageContext,
            conversionRolls
        );
        FixedMitigationResult conversionMitigation = CopyConversionMitigation(mitigation);
        int conversionGuardIgnoreBudget = HasStatusEffect(targetUnit, StatusBlackStarBrandEliteGuardWindow)
            ? BlackStarBrandGuardIgnoreFlat : 0;
        ApplyBlackStarBrandGuardIgnore(mitigation, targetUnit);
        bool lowLuckBlackStarWedgeTriggered = ApplyLowLuckBlackStarWedgeGuardIgnore(
            mitigation,
            sourceUnit
        );
        conversionMitigation.GuardIgnoreApplied = conversionGuardIgnoreBudget
            + (lowLuckBlackStarWedgeTriggered ? LowLuckRelicRules.BlackStarWedgeGuardIgnoreFlat : 0);
        TrimFixedMitigationSources(mitigation);
        int fixedMitigationTotal = mitigation.Total;
        int resolvedDamage = Math.Max(
            tierAdjustedDamage - fixedMitigationTotal,
            ResolveFixedMitigationDamageFloor(tierAdjustedDamage, mitigation)
        );
        DamageDiceEventFlags damageDiceEventFlags = BuildDamageDiceEventFlags(
            criticalHit,
            DicePoolRollResult.Empty,
            DicePoolRollResult.Empty,
            bonusDamageRoll
        );
        DamageDiceEventSnapshot diceSnapshot = damageDiceEventFlags.Snapshot;
        DamageEventResult result = new()
        {
            DamageTag = damageTag,
            DamageSourceGroup = taggedRoll.DamageSourceGroup,
            MitigationTier = AttackEffectResolutionResultReader.ParseMitigationTier(
                mitigationTier
            ),
            MitigationSources = mitigationTierResult.Sources,
            ImmunityRecoveryTiers = mitigationTierResult.ImmunityRecoveryTiers,
            BaseDamage = baseDamage,
            CriticalHit = criticalHit,
            AddWeaponDice = false,
            DamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            BonusConditionMet = false,
            BonusDamageDice = bonusDamageRoll.ToDamageDiceRollDetail(),
            WeaponDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            CriticalExtraDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            CriticalExtraBonusDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            CriticalExtraWeaponDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            TraitExtraWeaponDamageDice = DicePoolRollResult.Empty.ToDamageDiceRollDetail(),
            OffenseMultiplier = offenseMultiplier,
            RolledDamage = rolledDamage,
            TierAdjustedDamage = tierAdjustedDamage,
            ResolvedDamage = resolvedDamage,
            BuffReduction = mitigation.BuffReduction,
            StanceReduction = mitigation.StanceReduction,
            PassiveReduction = mitigation.PassiveReduction,
            ContentDr = mitigation.ContentDr,
            GuardBlock = mitigation.GuardBlock,
            GuardIgnoreApplied = mitigation.GuardIgnoreApplied,
            FixedMitigationSourceLabels =
                mitigation.SourceLabels(),
            LowLuckBlackStarWedgeTriggered = lowLuckBlackStarWedgeTriggered,
            FixedMitigationTotal = fixedMitigationTotal,
            FullyAbsorbedByMitigation =
                resolvedDamage <= 0
                && mitigationTier != MitigationTierImmune
                && tierAdjustedDamage > 0,
            TraitTriggerResults = Array.Empty<TraitTriggerEventResult>(),
            DamageDiceHighTotalRoll = diceSnapshot.DamageDiceHighTotalRoll,
            DamageDiceHighTotalRollReason = diceSnapshot.DamageDiceHighTotalRollReason,
            SkillDamageDiceIsMax = diceSnapshot.SkillDamageDiceIsMax,
            SkillDamageDiceIsMaxReason = diceSnapshot.SkillDamageDiceIsMaxReason,
            WeaponDamageDiceIsMax = diceSnapshot.WeaponDamageDiceIsMax,
            WeaponDamageDiceIsMaxReason = diceSnapshot.WeaponDamageDiceIsMaxReason,
        };
        return new DamageOutcomeResult(
            result,
            false,
            "",
            "",
            "equipment_ability_bonus_damage",
            damageTag,
            resolvedDamage,
            false,
            false,
            100.0,
            0,
            lowLuckBlackStarWedgeTriggered,
            damageDiceEventFlags.Snapshot,
            BuildIncomingConversionPlans(sourceUnit, targetUnit, effectDefinition, bonusDamageContext,
                damageTag, rolledDamage, mitigationTierResult, conversionMitigation, conversionRolls,
                taggedRoll.MitigationBypassDamageTags, taggedRoll.MitigationBypassTiers),
            mitigation.EquipmentFloorLimitedReduction
        );
    }
}
