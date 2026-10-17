using System.Collections.Generic;
using System;
using Godot;
using GStringArray = Godot.Collections.Array<string>;

internal static class TestSkillDefinitionProjection
{
    private static readonly Lazy<IReadOnlyDictionary<StringName, SkillDefinition>> Definitions =
        new(LoadDefinitions);

    internal static SkillDefinition LoadSkillDefinition(
        string skillId,
        string ownershipReason = ""
    )
    {
        StringName id = skillId ?? "";
        if (!Definitions.Value.TryGetValue(id, out SkillDefinition definition))
            throw new KeyNotFoundException($"Skill JSON catalog does not contain '{skillId}'.");
        return definition;
    }

    internal static GStringArray ValidateSyntheticSkillFixture(
        SkillDef skill,
        string sourceLabel = "<synthetic-skill>"
    ) => ValidateSyntheticSkillFixture(skill, sourceLabel, out _);

    private static GStringArray ValidateSyntheticSkillFixture(
        SkillDef skill,
        string sourceLabel,
        out bool projected
    )
    {
        var errors = new GStringArray();
        var context = new JsonContentEntryContext("skill", "", sourceLabel, "");
        ContentImportStageResult<SkillImportModel> result =
            SkillDiagnosticFixtureProjection.TryProject(context, skill);
        foreach (ContentJsonDiagnostic diagnostic in result.Diagnostics)
            errors.Add($"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}");
        projected = result.HasValue;
        if (!result.HasValue)
            return errors;
        var validator = new SkillImportModelValidator();
        foreach (string message in validator.ValidateMessages(result.Value))
            errors.Add(message);
        return errors;
    }

    /// <summary>
    /// 经生产 fixture 投影与 Definition validator 校验单个 effect。
    /// 只返回该 effect 引入的报错：同一外壳技能在不含该 effect 时已有的报错会被扣除。
    /// effect 在生产报错里的位置标签是 <c>combat_profile.effect_defs[0]</c>。
    /// </summary>
    internal static GStringArray ValidateSyntheticEffectFixture(
        CombatEffectDef effect,
        StringName skillId,
        SkillDef skillContext = null
    )
    {
        using var profile = new CombatSkillDef { skill_id = skillId };
        profile.effect_defs.Add(effect);
        try
        {
            return ValidateSyntheticCombatProfileFixture(profile, skillId, skillContext);
        }
        finally
        {
            profile.effect_defs.Clear();
        }
    }

    /// <summary>
    /// 经生产 fixture 投影与 Definition validator 校验 combat profile。
    /// 只返回该 profile 引入的报错：同一技能外壳在没有 combat profile 时已有的报错会被扣除。
    /// 传入 <paramref name="skillContext"/> 时沿用它的技能级字段，校验结束后恢复其 combat_profile。
    /// </summary>
    internal static GStringArray ValidateSyntheticCombatProfileFixture(
        CombatSkillDef profile,
        StringName skillId,
        SkillDef skillContext = null
    )
    {
        using SkillDef ownedShell = skillContext == null
            ? new SkillDef { skill_id = skillId, display_name = skillId.ToString() }
            : null;
        SkillDef shell = skillContext ?? ownedShell;
        CombatSkillDef originalProfile = shell.combat_profile;
        try
        {
            shell.combat_profile = null;
            GStringArray baseline = ValidateSyntheticSkillFixture(
                shell,
                skillId.ToString(),
                out bool baselineProjected
            );
            if (!baselineProjected)
            {
                throw new InvalidOperationException(
                    "Synthetic skill shell failed fixture projection: " + string.Join(" | ", baseline)
                );
            }
            shell.combat_profile = profile;
            GStringArray result = ValidateSyntheticSkillFixture(shell, skillId.ToString());
            foreach (string message in baseline)
                result.Remove(message);
            return result;
        }
        finally
        {
            shell.combat_profile = originalProfile;
        }
    }

    private static IReadOnlyDictionary<StringName, SkillDefinition> LoadDefinitions()
    {
        ContentImportBatch<SkillImportModel> batch =
            SkillContentJsonAuthoringDomain.CreateImportDescriptor(
                "res://data/configs/json/skills",
                new GodotContentJsonSourceReader()
            ).Import();
        if (batch.HasErrors)
        {
            throw new InvalidOperationException(
                "Skill JSON test catalog failed to import: "
                    + string.Join(" | ", batch.Diagnostics)
            );
        }
        var result = new Dictionary<StringName, SkillDefinition>();
        foreach (ContentImportEntry<SkillImportModel> entry in batch.Entries)
            result.Add(entry.Import.SkillId.Value, SkillDefinitionProjector.Project(entry.Import));
        return result;
    }

    internal static SkillDefinition BuildSkill(
        StringName skillId,
        string displayName = "",
        CombatSkillDefinition combatProfile = null,
        StringName skillType = default,
        int maxLevel = 1,
        int nonCoreMaxLevel = 0,
        StringName learnSource = default,
        IReadOnlyList<StringName> tags = null,
        IReadOnlyList<int> masteryCurve = null,
        IReadOnlyList<StringName> masterySources = null,
        IReadOnlyList<StringName> knowledgeRequirements = null,
        IReadOnlyDictionary<StringName, int> skillLevelRequirements = null,
        IReadOnlyDictionary<StringName, int> attributeRequirements = null,
        IReadOnlyDictionary<StringName, int> attributeGrowthProgress = null,
        StringName practiceTier = default,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers = null,
        string levelDescriptionTemplate = "",
        IReadOnlyDictionary<int, SkillDescriptionVariables> levelDescriptionConfigs = null,
        ContingencyAutomationDefinition contingencyAutomationProfile = null,
        SkillRuntimeBehaviorKind runtimeBehaviorKind = SkillRuntimeBehaviorKind.None
    )
    {
        return new SkillDefinition(
            skillId: skillId,
            displayName: displayName ?? skillId.ToString(),
            iconId: "",
            description: "",
            skillType: DefaultName(skillType, "active"),
            maxLevel: maxLevel,
            nonCoreMaxLevel: nonCoreMaxLevel,
            dynamicMaxLevelStatId: "",
            dynamicMaxLevelBase: 0,
            dynamicMaxLevelPerStat: 0,
            masteryCurve: masteryCurve ?? System.Array.Empty<int>(),
            tags: tags ?? System.Array.Empty<StringName>(),
            learnSource: DefaultName(learnSource, "book"),
            learnRequirements: System.Array.Empty<StringName>(),
            unlockMode: "standard",
            knowledgeRequirements: knowledgeRequirements ?? System.Array.Empty<StringName>(),
            skillLevelRequirements: skillLevelRequirements ?? new Dictionary<StringName, int>(),
            attributeRequirements: attributeRequirements ?? new Dictionary<StringName, int>(),
            achievementRequirements: System.Array.Empty<StringName>(),
            upgradeSourceSkillIds: System.Array.Empty<StringName>(),
            retainSourceSkillsOnUnlock: false,
            coreSkillTransitionMode: "inherit",
            masterySources: masterySources ?? System.Array.Empty<StringName>(),
            growthTier: "",
            attributeGrowthProgress: attributeGrowthProgress ?? new Dictionary<StringName, int>(),
            practiceTier: DefaultName(practiceTier, ""),
            attributeModifiers: attributeModifiers
                ?? System.Array.Empty<AttributeModifierDefinition>(),
            levelDescriptionTemplate: levelDescriptionTemplate ?? "",
            levelDescriptionConfigs: levelDescriptionConfigs
                ?? new Dictionary<int, SkillDescriptionVariables>(),
            combatProfile: combatProfile,
            contingencyAutomationProfile: contingencyAutomationProfile,
            runtimeBehaviorKind: runtimeBehaviorKind
        );
    }

    internal static ContingencyAutomationDefinition BuildContingencyAutomation(
        bool canBeStoredInContingency = true,
        int minContingencySkillLevel = 1,
        StringName effectCategory = default,
        IReadOnlyList<StringName> tags = null,
        int contingencyLoadOverride = 0,
        IReadOnlyList<StringName> allowedTargetResolvers = null,
        bool requiresManualTargeting = false,
        IReadOnlyDictionary<string, object> allowedParameterBindings = null
    ) =>
        new(
            canBeStoredInContingency,
            minContingencySkillLevel,
            DefaultName(effectCategory, ""),
            tags ?? System.Array.Empty<StringName>(),
            contingencyLoadOverride,
            allowedTargetResolvers ?? System.Array.Empty<StringName>(),
            requiresManualTargeting,
            allowedParameterBindings ?? new Dictionary<string, object>()
        );

    internal static CombatSkillDefinition BuildCombatProfile(
        StringName skillId,
        IReadOnlyList<CombatEffectDefinition> effects = null,
        StringName targetMode = default,
        StringName targetTeamFilter = default,
        int rangeValue = 1,
        int apCost = 0,
        int mpCost = 0,
        int staminaCost = 0,
        int auraCost = 0,
        int cooldownTu = 0,
        int castingTimeTu = 0,
        int castingMaintenanceDc = 0,
        int castingSpellControlDc = 0,
        StringName pendingCastBindingMode = default,
        int attackRollBonus = 0,
        StringName attackResolutionMode = default,
        StringName rangePattern = default,
        StringName areaPattern = default,
        int areaValue = 0,
        IReadOnlyList<StringName> aiTags = null,
        StringName targetSelectionMode = default,
        int minTargetCount = 0,
        int maxTargetCount = 0,
        bool allowRepeatTarget = false,
        int maxHitsPerTarget = 0,
        StringName specialResolutionProfileId = default,
        IReadOnlyList<CombatCastVariantDefinition> castVariants = null,
        IReadOnlyList<StringName> requiredWeaponFamilies = null,
        IReadOnlyList<StringName> deliveryCategories = null,
        IReadOnlyDictionary<int, CombatSkillLevelOverrideImportModel> levelOverrides = null,
        StringName masteryTriggerMode = default,
        StringName masteryAmountMode = default,
        StringName projectileKind = default,
        StringName attackDefenseMode = default,
        bool randomChainContinueOnMiss = false,
        IReadOnlyList<StringName> requiredWeaponTypeIds = null,
        IReadOnlyList<StringName> excludedWeaponFamilies = null,
        IReadOnlyList<StringName> excludedWeaponTypeIds = null,
        bool requiresEquippedShield = false,
        BattleSpellAttackDeliveryKind attackDeliveryKind = BattleSpellAttackDeliveryKind.NonWeapon
    )
    {
        return new CombatSkillDefinition(
            skillId: skillId,
            targetMode: DefaultName(targetMode, "unit"),
            targetTeamFilter: DefaultName(targetTeamFilter, "enemy"),
            rangePattern: DefaultName(rangePattern, "single"),
            rangeValue: rangeValue,
            areaPattern: DefaultName(areaPattern, "single"),
            areaValue: areaValue,
            requiresLos: false,
            apCost: apCost,
            mpCost: mpCost,
            staminaCost: staminaCost,
            cooldownTu: cooldownTu,
            castingTimeTu: castingTimeTu,
            castingMaintenanceDc: castingMaintenanceDc,
            castingSpellControlDc: castingSpellControlDc,
            pendingCastBindingMode: DefaultName(pendingCastBindingMode, "soft_anchor"),
            attackRollBonus: attackRollBonus,
            attackResolutionMode: DefaultName(attackResolutionMode, ""),
            auraCost: auraCost,
            levelOverrides: levelOverrides
                ?? new Dictionary<int, CombatSkillLevelOverrideImportModel>(),
            masteryTriggerMode: masteryTriggerMode,
            masteryAmountMode: masteryAmountMode,
            spellFateMode: default,
            spellCriticalMode: default,
            spellCriticalMpRefundPercent: 0,
            fumbleProtectionCurve: System.Array.Empty<int>(),
            fumbleProtectionExtraMpPercent: 0,
            backlashMode: default,
            backlashTargetFilter: default,
            backlashOffsetRadius: 0,
            areaOriginMode: default,
            areaDirectionMode: default,
            aiTags: aiTags ?? System.Array.Empty<StringName>(),
            deliveryCategories: deliveryCategories ?? System.Array.Empty<StringName>(),
            specialResolutionProfileId: DefaultName(specialResolutionProfileId, ""),
            targetSelectionMode: DefaultName(
                targetSelectionMode,
                BattleTypedNames.ToStringName(BattleTargetSelectionMode.SingleUnit)
            ),
            minTargetCount: minTargetCount,
            maxTargetCount: maxTargetCount,
            allowRepeatTarget: allowRepeatTarget,
            maxHitsPerTarget: maxHitsPerTarget,
            randomChainContinueOnMiss: randomChainContinueOnMiss,
            selectionOrderMode: default,
            effectDefinitions: effects ?? System.Array.Empty<CombatEffectDefinition>(),
            passiveEffectDefinitions: System.Array.Empty<CombatEffectDefinition>(),
            castVariants: castVariants ?? System.Array.Empty<CombatCastVariantDefinition>(),
            requiredWeaponFamilies: requiredWeaponFamilies ?? System.Array.Empty<StringName>(),
            excludedWeaponFamilies: excludedWeaponFamilies ?? System.Array.Empty<StringName>(),
            excludedWeaponTypeIds: excludedWeaponTypeIds ?? System.Array.Empty<StringName>(),
            requiresEquippedShield: requiresEquippedShield,
            masteryLowHpBonusMultiplier: 0,
            masteryLowHpThresholdPercent: 0,
            projectileKind: DefaultName(projectileKind, "none"),
            attackDeliveryKind: attackDeliveryKind,
            attackDefenseMode: DefaultName(attackDefenseMode, "normal"),
            requiredWeaponTypeIds: requiredWeaponTypeIds ?? System.Array.Empty<StringName>()
        );
    }

    internal static CombatEffectDefinition BuildEffect(
        StringName effectType,
        StringName effectTargetTeamFilter = default,
        StringName statusId = default,
        StringName saveFailureStatusId = default,
        int power = 0,
        StringName terrainEffectId = default,
        bool preventRepeatTarget = true,
        StringName forcedMoveMode = default,
        int forcedMoveDistance = 0,
        ICombatEffectPayloadDefinition payload = null,
        StringName bonusCondition = default,
        StringName triggerEvent = default,
        StringName triggerCondition = default,
        int hpRatioThresholdPercent = 0,
        int bonusDamageDiceCount = 0,
        int bonusDamageDiceSides = 0,
        int appliedStatusDurationTu = 0,
        int saveDc = 0,
        StringName saveDcMode = default,
        StringName saveDcSourceAbility = default,
        StringName saveAbility = default,
        bool savePartialOnSuccess = false,
        StringName saveTag = default,
        StringName damageTag = default,
        StringName drBypassTag = default,
        bool requiresWeapon = false,
        bool addWeaponDice = false,
        bool useWeaponPhysicalDamageTag = false,
        bool resolveAsWeaponAttack = false,
        int diceCount = 0,
        int diceSides = 0,
        int diceBonus = 0,
        int diceSidesBase = 0,
        int diceSidesPerConstitutionMod = 0,
        int diceSidesPerWillpowerMod = 0,
        int jumpBaseBudget = 0,
        double jumpStrScale = 0.0,
        double jumpArcRatio = 0.0,
        int jumpRangeMultiplier = 1,
        int thresholdBaseValue = 0,
        int thresholdMaxHpRatioPercent = 0,
        int thresholdLevelAnchor = 0,
        int thresholdLevelBonusPerDelta = 0,
        int thresholdCapMaxHpRatioPercent = 0,
        int soulFractureDurationTu = 0,
        int healMultiplierPercent = 0,
        int shieldGainMultiplierPercent = 0,
        int durationTu = 0,
        int tickIntervalTu = 0,
        StringName tickEffectType = default,
        StringName lifetimePolicy = default,
        int moveCostDelta = 0,
        StringName renderOverlayId = default,
        int overlayPriority = 0,
        string displayName = "",
        BattleAttackRollModifierSpec accuracyModifierSpec = null,
        StringName stackBehavior = default,
        int stackLimit = 0,
        bool requireDamageApplied = false,
        bool removeHarmful = false,
        int maxStatusRemoved = 0,
        int baseHeal = 8,
        int healPerLevel = 4,
        int conModBase = 2,
        int conModPer2Levels = 1,
        IReadOnlyList<StringName> effectTags = null,
        IReadOnlyList<StringName> effectCategories = null,
        int minSkillLevel = 0,
        int maxSkillLevel = -1,
        bool allowRepeatHitsAcrossSteps = false,
        StringName pathStepAreaPattern = default,
        int pathStepRadius = 1,
        string pathStepLogLabel = "",
        StringName repeatHitStatusId = default,
        int repeatHitStatusThreshold = 0,
        int repeatHitStatusMinSkillLevel = 0,
        int repeatHitStatusPower = 1,
        int repeatHitStatusDurationTu = 0,
        string repeatHitStatusLogTemplate = "",
        BattleCognitionKind requiredTargetMinCognition =
            BattleCognitionKind.Unknown,
        StringName shieldFamily = default,
        StringName shieldAttributeModifierId = default,
        bool shieldRollPerTarget = false,
        int followUpDamageMultiplierPercent = 100,
        IReadOnlyList<int> followUpAttackRollBonusCurve = null,
        int fixedAttackCount = 0,
        bool stopOnMiss = true,
        int forcedMoveMaxTargetBodySize = 0,
        CombatChainDamageDefinition chainDamage = null,
        int saveDcBonus = 0,
        CombatSourceStatusGrantDefinition sourceStatusGrantOnHit = null,
        bool skipTurn = false,
        StringName mitigationTier = default,
        bool lockCounterattack = false
    )
    {
        return new CombatEffectDefinition(
            effectType: effectType,
            effectTargetTeamFilter: effectTargetTeamFilter,
            statusId: statusId,
            saveFailureStatusId: saveFailureStatusId,
            terrainEffectId: terrainEffectId,
            terrainReplaceTo: default,
            heightDelta: 0,
            requiresWeapon: requiresWeapon,
            addWeaponDice: addWeaponDice,
            preventRepeatTarget: preventRepeatTarget,
            forcedMoveMode: forcedMoveMode,
            minSkillLevel: minSkillLevel,
            maxSkillLevel: maxSkillLevel,
            damageTag: damageTag,
            damageRatioPercent: 100,
            preResistanceDamageMultiplier: 1.0,
            bonusCondition: bonusCondition,
            hpRatioThresholdPercent: hpRatioThresholdPercent,
            damageCategory: default,
            drBypassTag: drBypassTag,
            diceCount: diceCount,
            diceSides: diceSides,
            diceBonus: diceBonus,
            bonusDamageDiceCount: bonusDamageDiceCount,
            bonusDamageDiceSides: bonusDamageDiceSides,
            bonusDamageDiceBonus: 0,
            sourceBoundWeaponBonusDamageDiceCount: 0,
            sourceBoundWeaponBonusDamageDiceSides: 0,
            sourceBoundWeaponBonusDamageDiceBonus: 0,
            saveDc: saveDc,
            saveDcMode: saveDcMode,
            saveDcSourceAbility: saveDcSourceAbility,
            saveAbility: saveAbility,
            savePartialOnSuccess: savePartialOnSuccess,
            saveTag: saveTag,
            thresholdBaseValue: thresholdBaseValue,
            thresholdLevelAnchor: thresholdLevelAnchor,
            thresholdLevelBonusPerDelta: thresholdLevelBonusPerDelta,
            thresholdMaxHpRatioPercent: thresholdMaxHpRatioPercent,
            thresholdCapMaxHpRatioPercent: thresholdCapMaxHpRatioPercent,
            soulFractureDurationTu: soulFractureDurationTu,
            healMultiplierPercent: healMultiplierPercent,
            shieldGainMultiplierPercent: shieldGainMultiplierPercent,
            appliedStatusDurationTu: appliedStatusDurationTu,
            durationTu: durationTu,
            tickIntervalTu: tickIntervalTu,
            effectTags: effectTags ?? System.Array.Empty<StringName>(),
            triggerEvent: DefaultName(triggerEvent, ""),
            triggerCondition: DefaultName(triggerCondition, ""),
            power: power,
            payload: payload,
            forcedMoveDistance: forcedMoveDistance,
            jumpBaseBudget: jumpBaseBudget,
            jumpStrScale: jumpStrScale,
            jumpArcRatio: jumpArcRatio,
            jumpRangeMultiplier: jumpRangeMultiplier,
            diceSidesBase: diceSidesBase,
            diceSidesPerConstitutionMod: diceSidesPerConstitutionMod,
            diceSidesPerWillpowerMod: diceSidesPerWillpowerMod,
            useWeaponPhysicalDamageTag: useWeaponPhysicalDamageTag,
            resolveAsWeaponAttack: resolveAsWeaponAttack,
            tickEffectType: tickEffectType,
            lifetimePolicy: lifetimePolicy,
            moveCostDelta: moveCostDelta,
            renderOverlayId: renderOverlayId,
            overlayPriority: overlayPriority,
            displayName: displayName,
            accuracyModifierSpec: accuracyModifierSpec,
            stackBehavior: stackBehavior,
            stackLimit: stackLimit,
            requireDamageApplied: requireDamageApplied,
            removeHarmful: removeHarmful,
            maxStatusRemoved: maxStatusRemoved,
            baseHeal: baseHeal,
            healPerLevel: healPerLevel,
            conModBase: conModBase,
            conModPer2Levels: conModPer2Levels,
            effectCategories: effectCategories ?? System.Array.Empty<StringName>(),
            allowRepeatHitsAcrossSteps: allowRepeatHitsAcrossSteps,
            pathStepAreaPattern: pathStepAreaPattern,
            pathStepRadius: pathStepRadius,
            pathStepLogLabel: pathStepLogLabel,
            repeatHitStatusId: repeatHitStatusId,
            repeatHitStatusThreshold: repeatHitStatusThreshold,
            repeatHitStatusMinSkillLevel: repeatHitStatusMinSkillLevel,
            repeatHitStatusPower: repeatHitStatusPower,
            repeatHitStatusDurationTu: repeatHitStatusDurationTu,
            repeatHitStatusLogTemplate: repeatHitStatusLogTemplate,
            requiredTargetMinCognition: requiredTargetMinCognition,
            shieldFamily: shieldFamily,
            shieldAttributeModifierId: shieldAttributeModifierId,
            shieldRollPerTarget: shieldRollPerTarget,
            followUpDamageMultiplierPercent: followUpDamageMultiplierPercent,
            followUpAttackRollBonusCurve: followUpAttackRollBonusCurve,
            fixedAttackCount: fixedAttackCount,
            stopOnMiss: stopOnMiss,
            forcedMoveMaxTargetBodySize: forcedMoveMaxTargetBodySize,
            chainDamage: chainDamage,
            saveDcBonus: saveDcBonus,
            sourceStatusGrantOnHit: sourceStatusGrantOnHit,
            skipTurn: skipTurn,
            mitigationTier: mitigationTier,
            lockCounterattack: lockCounterattack
        );
    }

    internal static CombatCastVariantDefinition BuildCastVariant(
        StringName variantId,
        int minSkillLevel,
        IReadOnlyList<CombatEffectDefinition> effects,
        StringName targetMode = default,
        StringName footprintPattern = default,
        int requiredCoordCount = 0,
        CombatCastSquare2CornerKind? square2Corner = null,
        StringName projectileKindOverride = default
    )
    {
        return new CombatCastVariantDefinition(
            variantId: variantId,
            displayName: "",
            description: "",
            minSkillLevel: minSkillLevel,
            targetMode: targetMode,
            footprintPattern: footprintPattern,
            requiredCoordCount: requiredCoordCount,
            allowedBaseTerrains: System.Array.Empty<StringName>(),
            effectDefinitions: effects ?? System.Array.Empty<CombatEffectDefinition>(),
            square2Corner: square2Corner,
            projectileKindOverride: projectileKindOverride
        );
    }

    private static StringName DefaultName(StringName value, StringName fallback)
    {
        if (value == default || value == "" || string.IsNullOrEmpty(value.ToString()))
        {
            return fallback;
        }
        return value;
    }
}
