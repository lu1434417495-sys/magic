using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

public enum SkillRuntimeBehaviorKind
{
    None = 0,
    Unknown,
    BlackContractPush,
    DoomShift,
    BlackCrownSeal,
    BlackStarBrand,
    CrownBreak,
    DoomSentence,
    MisstepToScheme,
    PracticeAuraActivation,
}

internal static class SkillDefinitionCollectionFreeze
{
    internal static IReadOnlyList<T> List<T>(IReadOnlyList<T> values)
    {
        if (values == null || values.Count == 0)
        {
            return System.Array.Empty<T>();
        }
        return new ReadOnlyCollection<T>(new List<T>(values));
    }

    internal static IReadOnlyDictionary<TKey, TValue> Dictionary<TKey, TValue>(
        IReadOnlyDictionary<TKey, TValue> values
    )
    {
        if (values == null || values.Count == 0)
        {
            return new ReadOnlyDictionary<TKey, TValue>(
                new Dictionary<TKey, TValue>()
            );
        }
        return new ReadOnlyDictionary<TKey, TValue>(
            new Dictionary<TKey, TValue>(values)
        );
    }
}

public sealed class SkillDefinition
{
    private static readonly IReadOnlyList<AttributeModifierDefinition> EmptyAttributeModifiers =
        System.Array.Empty<AttributeModifierDefinition>();
    private static readonly IReadOnlyDictionary<StringName, int> EmptyStringNameIntMap =
        new ReadOnlyDictionary<StringName, int>(new Dictionary<StringName, int>());
    private static readonly IReadOnlyDictionary<int, SkillDescriptionVariables> EmptyLevelDescriptionConfigs =
        SkillTypedLevelValueMaps.Freeze<SkillDescriptionVariables>(null);

    public SkillDefinition(
        StringName skillId,
        string displayName,
        StringName iconId,
        string description,
        StringName skillType,
        int maxLevel,
        int nonCoreMaxLevel,
        StringName dynamicMaxLevelStatId,
        int dynamicMaxLevelBase,
        int dynamicMaxLevelPerStat,
        IReadOnlyList<int> masteryCurve,
        IReadOnlyList<StringName> tags,
        StringName learnSource,
        IReadOnlyList<StringName> learnRequirements,
        StringName unlockMode,
        IReadOnlyList<StringName> knowledgeRequirements,
        IReadOnlyDictionary<StringName, int> skillLevelRequirements,
        IReadOnlyDictionary<StringName, int> attributeRequirements,
        IReadOnlyList<StringName> achievementRequirements,
        IReadOnlyList<StringName> upgradeSourceSkillIds,
        bool retainSourceSkillsOnUnlock,
        StringName coreSkillTransitionMode,
        IReadOnlyList<StringName> masterySources,
        StringName growthTier,
        IReadOnlyDictionary<StringName, int> attributeGrowthProgress,
        StringName practiceTier,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers,
        string levelDescriptionTemplate,
        IReadOnlyDictionary<int, SkillDescriptionVariables> levelDescriptionConfigs,
        CombatSkillDefinition combatProfile,
        ContingencyAutomationDefinition contingencyAutomationProfile = null,
        SkillRuntimeBehaviorKind runtimeBehaviorKind = SkillRuntimeBehaviorKind.None,
        int masteryUnitScale = 1
    )
    {
        SkillId = skillId;
        DisplayName = displayName ?? "";
        IconId = iconId;
        Description = description ?? "";
        SkillType = skillType;
        MaxLevel = maxLevel;
        NonCoreMaxLevel = nonCoreMaxLevel;
        DynamicMaxLevelStatId = dynamicMaxLevelStatId;
        DynamicMaxLevelBase = dynamicMaxLevelBase;
        DynamicMaxLevelPerStat = dynamicMaxLevelPerStat;
        MasteryCurve = SkillDefinitionCollectionFreeze.List(masteryCurve);
        MasteryUnitScale = masteryUnitScale;
        Tags = SkillDefinitionCollectionFreeze.List(tags);
        LearnSource = learnSource;
        LearnRequirements = SkillDefinitionCollectionFreeze.List(learnRequirements);
        UnlockMode = unlockMode;
        KnowledgeRequirements = SkillDefinitionCollectionFreeze.List(
            knowledgeRequirements
        );
        SkillLevelRequirements = SkillDefinitionCollectionFreeze.Dictionary(
            skillLevelRequirements
        );
        AttributeRequirements = SkillDefinitionCollectionFreeze.Dictionary(
            attributeRequirements
        );
        AchievementRequirements = SkillDefinitionCollectionFreeze.List(
            achievementRequirements
        );
        UpgradeSourceSkillIds = SkillDefinitionCollectionFreeze.List(
            upgradeSourceSkillIds
        );
        RetainSourceSkillsOnUnlock = retainSourceSkillsOnUnlock;
        CoreSkillTransitionMode = coreSkillTransitionMode;
        MasterySources = SkillDefinitionCollectionFreeze.List(masterySources);
        GrowthTier = growthTier;
        AttributeGrowthProgress = SkillDefinitionCollectionFreeze.Dictionary(
            attributeGrowthProgress
        );
        PracticeTier = practiceTier;
        AttributeModifiers = SkillDefinitionCollectionFreeze.List(attributeModifiers);
        LevelDescriptionTemplate = levelDescriptionTemplate ?? "";
        LevelDescriptionConfigs = SkillTypedLevelValueMaps.Freeze(levelDescriptionConfigs);
        CombatProfile = combatProfile;
        ContingencyAutomationProfile = contingencyAutomationProfile;
        RuntimeBehaviorKind = runtimeBehaviorKind;
    }

    public StringName SkillId { get; }
    public string DisplayName { get; }
    public StringName IconId { get; }
    public string Description { get; }
    public StringName SkillType { get; }
    public int MaxLevel { get; }
    public int NonCoreMaxLevel { get; }
    public StringName DynamicMaxLevelStatId { get; }
    public int DynamicMaxLevelBase { get; }
    public int DynamicMaxLevelPerStat { get; }
    public IReadOnlyList<int> MasteryCurve { get; }
    public int MasteryUnitScale { get; }
    public decimal MasteryPoints(int units) => (decimal)units / MasteryUnitScale;
    public IReadOnlyList<StringName> Tags { get; }
    public StringName LearnSource { get; }
    public IReadOnlyList<StringName> LearnRequirements { get; }
    public StringName UnlockMode { get; }
    public IReadOnlyList<StringName> KnowledgeRequirements { get; }
    public IReadOnlyDictionary<StringName, int> SkillLevelRequirements { get; }
    public IReadOnlyDictionary<StringName, int> AttributeRequirements { get; }
    public IReadOnlyList<StringName> AchievementRequirements { get; }
    public IReadOnlyList<StringName> UpgradeSourceSkillIds { get; }
    public bool RetainSourceSkillsOnUnlock { get; }
    public StringName CoreSkillTransitionMode { get; }
    public IReadOnlyList<StringName> MasterySources { get; }
    public StringName GrowthTier { get; }
    public IReadOnlyDictionary<StringName, int> AttributeGrowthProgress { get; }
    public StringName PracticeTier { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
    public string LevelDescriptionTemplate { get; }
    public IReadOnlyDictionary<int, SkillDescriptionVariables> LevelDescriptionConfigs { get; }
    public CombatSkillDefinition CombatProfile { get; }
    public ContingencyAutomationDefinition ContingencyAutomationProfile { get; }
    public SkillRuntimeBehaviorKind RuntimeBehaviorKind { get; }
    internal SkillTypeKind SkillTypeKind => SkillContentRules.ToSkillType(SkillType);
    internal SkillLearnSourceKind LearnSourceKind => SkillContentRules.ToLearnSource(LearnSource);
    internal SkillUnlockMode UnlockModeKind => SkillContentRules.ToUnlockMode(UnlockMode);
    internal CoreSkillTransitionMode CoreSkillTransitionModeKind =>
        SkillContentRules.ToCoreSkillTransitionMode(CoreSkillTransitionMode);
    internal SkillPracticeTierKind PracticeTierKind =>
        SkillContentRules.ToPracticeTier(PracticeTier);

    public bool CanUseInCombat() => CombatProfile != null && !HasTag("combat_profile_pending");

    internal SkillDefinition WithCombatProfile(CombatSkillDefinition combatProfile) =>
        new(
            SkillId,
            DisplayName,
            IconId,
            Description,
            SkillType,
            MaxLevel,
            NonCoreMaxLevel,
            DynamicMaxLevelStatId,
            DynamicMaxLevelBase,
            DynamicMaxLevelPerStat,
            MasteryCurve,
            Tags,
            LearnSource,
            LearnRequirements,
            UnlockMode,
            KnowledgeRequirements,
            SkillLevelRequirements,
            AttributeRequirements,
            AchievementRequirements,
            UpgradeSourceSkillIds,
            RetainSourceSkillsOnUnlock,
            CoreSkillTransitionMode,
            MasterySources,
            GrowthTier,
            AttributeGrowthProgress,
            PracticeTier,
            AttributeModifiers,
            LevelDescriptionTemplate,
            LevelDescriptionConfigs,
            combatProfile,
            ContingencyAutomationProfile,
            RuntimeBehaviorKind,
            MasteryUnitScale
        );

    internal static SkillPracticeTierKind ToPracticeTier(StringName value) =>
        SkillContentRules.ToPracticeTier(value);

    internal static StringName ToPracticeTierName(SkillPracticeTierKind value) =>
        SkillContentRules.ToStringName(value);

    internal static SkillLearnSourceKind ToLearnSource(StringName value) =>
        SkillContentRules.ToLearnSource(value);

    public int GetMasteryRequiredForLevel(int level)
    {
        if (level < 0)
            return 0;
        if (level < MasteryCurve.Count)
            return MasteryCurve[level];
        if (MasteryCurve.Count <= 0)
            return 0;
        if (MasteryCurve.Count == 1)
            return MasteryCurve[0];
        int lastIndex = MasteryCurve.Count - 1;
        int delta = Math.Max(MasteryCurve[lastIndex] - MasteryCurve[lastIndex - 1], 1);
        return MasteryCurve[lastIndex] + delta * (level - lastIndex);
    }

    public bool HasTag(StringName tag)
    {
        foreach (StringName value in Tags)
        {
            if (value == tag)
                return true;
        }
        return false;
    }

#if !CONTENT_JSON_OFFLINE
    internal static SkillDefinition FromDiagnosticFixture(SkillDef source)
    {
        if (source == null)
            return null;
        string sourceLabel = $"<SkillDiagnosticFixture:{source.skill_id}>";
        var context = new JsonContentEntryContext(
            SkillContentJsonAuthoringDomain.DomainId,
            source.skill_id.ToString(),
            sourceLabel,
            "/entries/0"
        );
        ContentImportStageResult<SkillImportModel> adapted =
            SkillDiagnosticFixtureProjection.TryProject(context, source);
        if (adapted.HasValue)
            return SkillDefinitionProjector.Project(adapted.Value);

        var details = new List<string>(adapted.Diagnostics.Count);
        foreach (ContentJsonDiagnostic diagnostic in adapted.Diagnostics)
        {
            details.Add(
                $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"
            );
        }
        throw new InvalidDataException(
            $"Skill diagnostic fixture '{sourceLabel}' cannot enter the canonical import model: "
                + string.Join(" | ", details)
        );
    }
#endif

#if !CONTENT_JSON_OFFLINE
    internal static IReadOnlyDictionary<StringName, SkillDefinition> ProjectIndex(
        IReadOnlyDictionary<StringName, SkillDef> source
    )
    {
        if (source == null || source.Count == 0)
            return new ReadOnlyDictionary<StringName, SkillDefinition>(
                new Dictionary<StringName, SkillDefinition>()
            );
        var result = new Dictionary<StringName, SkillDefinition>(source.Count);
        foreach ((StringName skillId, SkillDef skillDef) in source)
        {
            SkillDefinition definition = FromDiagnosticFixture(skillDef);
            if (definition != null && skillId != "")
                result[skillId] = definition;
        }
        return new ReadOnlyDictionary<StringName, SkillDefinition>(result);
    }
#endif

}

public sealed class ContingencyAutomationDefinition
{
    private static readonly IReadOnlyDictionary<string, object> EmptyBindings =
        new ReadOnlyDictionary<string, object>(new Dictionary<string, object>());

    public ContingencyAutomationDefinition(
        bool canBeStoredInContingency,
        int minContingencySkillLevel,
        StringName effectCategory,
        IReadOnlyList<StringName> tags,
        int contingencyLoadOverride,
        IReadOnlyList<StringName> allowedTargetResolvers,
        bool requiresManualTargeting,
        IReadOnlyDictionary<string, object> allowedParameterBindings
    )
    {
        CanBeStoredInContingency = canBeStoredInContingency;
        MinContingencySkillLevel = minContingencySkillLevel;
        EffectCategory = effectCategory;
        Tags = SkillDefinitionCollectionFreeze.List(tags);
        ContingencyLoadOverride = contingencyLoadOverride;
        AllowedTargetResolvers = SkillDefinitionCollectionFreeze.List(
            allowedTargetResolvers
        );
        RequiresManualTargeting = requiresManualTargeting;
        AllowedParameterBindings = ContentValueNormalizer.NormalizeDictionary(
            allowedParameterBindings,
            "ContingencyAutomationDefinition.AllowedParameterBindings"
        );
    }

    public bool CanBeStoredInContingency { get; }
    public int MinContingencySkillLevel { get; }
    public StringName EffectCategory { get; }
    public IReadOnlyList<StringName> Tags { get; }
    public int ContingencyLoadOverride { get; }
    public IReadOnlyList<StringName> AllowedTargetResolvers { get; }
    public bool RequiresManualTargeting { get; }
    public IReadOnlyDictionary<string, object> AllowedParameterBindings { get; }

    public bool AllowsTargetResolver(StringName resolver)
    {
        if (resolver == "")
            return false;
        foreach (StringName allowedResolver in AllowedTargetResolvers)
            if (allowedResolver == resolver)
                return true;
        return false;
    }

    public bool AllowsParameterBinding(StringName bindingKey)
    {
        if (bindingKey == "" || AllowedParameterBindings == null)
            return false;
        return AllowedParameterBindings.ContainsKey(bindingKey.ToString());
    }

}

public sealed class CombatWindupDefinition
{
    public CombatWindupDefinition(
        int staminaCostPerTier,
        int weaponDicePerTier,
        IReadOnlyList<int> skillLevelTierCaps,
        IReadOnlyList<int> baseWeaponDiceMultipliers,
        BattleWindupPresentationStyle presentationStyle = BattleWindupPresentationStyle.None
    )
    {
        StaminaCostPerTier = staminaCostPerTier;
        PresentationStyle = presentationStyle;
        WeaponDicePerTier = weaponDicePerTier;
        SkillLevelTierCaps = SkillDefinitionCollectionFreeze.List(skillLevelTierCaps);
        BaseWeaponDiceMultipliers = SkillDefinitionCollectionFreeze.List(
            baseWeaponDiceMultipliers
        );
    }

    public int StaminaCostPerTier { get; }
    public BattleWindupPresentationStyle PresentationStyle { get; }
    public int WeaponDicePerTier { get; }
    public IReadOnlyList<int> SkillLevelTierCaps { get; }
    public IReadOnlyList<int> BaseWeaponDiceMultipliers { get; }

    public int GetSkillTierCap(int skillLevel) =>
        ReadCurveValue(SkillLevelTierCaps, skillLevel, 1);

    public int GetBaseWeaponDiceMultiplier(int skillLevel) =>
        Math.Max(ReadCurveValue(BaseWeaponDiceMultipliers, skillLevel, 1), 1);

    private static int ReadCurveValue(
        IReadOnlyList<int> curve,
        int skillLevel,
        int fallback
    )
    {
        if (curve == null || curve.Count == 0)
            return fallback;
        return curve[Math.Clamp(skillLevel, 0, curve.Count - 1)];
    }

}

public sealed class CombatSpellReactionDefinition
{
    public CombatSpellReactionDefinition(
        StringName triggerDeliveryCategory,
        StringName reactionSkillId,
        StringName readinessStatusId,
        StringName requiredWeaponFamily,
        StringName saveAbility,
        StringName saveTag,
        int baseSaveDc,
        int hpDamageDivisor,
        IReadOnlyList<int> attackRollBonusBySkillLevel,
        IReadOnlyList<int> saveDcBonusBySkillLevel,
        bool requireHpDamage,
        bool consumeOnTrigger,
        bool expireOnOwnerTurnStart
    )
    {
        TriggerDeliveryCategory = SkillContentNameRules.Normalize(triggerDeliveryCategory);
        ReactionSkillId = SkillContentNameRules.Normalize(reactionSkillId);
        ReadinessStatusId = SkillContentNameRules.Normalize(readinessStatusId);
        RequiredWeaponFamily = SkillContentNameRules.Normalize(requiredWeaponFamily);
        SaveAbility = SkillContentNameRules.Normalize(saveAbility);
        SaveTag = SkillContentNameRules.Normalize(saveTag);
        BaseSaveDc = baseSaveDc;
        HpDamageDivisor = hpDamageDivisor;
        AttackRollBonusBySkillLevel = SkillDefinitionCollectionFreeze.List(
            attackRollBonusBySkillLevel
        );
        SaveDcBonusBySkillLevel = SkillDefinitionCollectionFreeze.List(
            saveDcBonusBySkillLevel
        );
        RequireHpDamage = requireHpDamage;
        ConsumeOnTrigger = consumeOnTrigger;
        ExpireOnOwnerTurnStart = expireOnOwnerTurnStart;
    }

    public StringName TriggerDeliveryCategory { get; }
    public StringName ReactionSkillId { get; }
    public StringName ReadinessStatusId { get; }
    public StringName RequiredWeaponFamily { get; }
    public StringName SaveAbility { get; }
    public StringName SaveTag { get; }
    public int BaseSaveDc { get; }
    public int HpDamageDivisor { get; }
    public IReadOnlyList<int> AttackRollBonusBySkillLevel { get; }
    public IReadOnlyList<int> SaveDcBonusBySkillLevel { get; }
    public bool RequireHpDamage { get; }
    public bool ConsumeOnTrigger { get; }
    public bool ExpireOnOwnerTurnStart { get; }

    public int GetAttackRollBonus(int skillLevel) =>
        ReadCurveValue(AttackRollBonusBySkillLevel, skillLevel);

    public int GetSaveDcBonus(int skillLevel) =>
        ReadCurveValue(SaveDcBonusBySkillLevel, skillLevel);

    private static int ReadCurveValue(IReadOnlyList<int> values, int skillLevel)
    {
        if (values == null || values.Count == 0)
            return 0;
        return values[Math.Clamp(skillLevel, 0, values.Count - 1)];
    }

}

public sealed class CombatRangedWeaponReactionDefinition
{
    public CombatRangedWeaponReactionDefinition(
        StringName readinessStatusId,
        IReadOnlyList<StringName> triggerWeaponFamilies,
        StringName damageTag,
        StringName attackDefenseMode,
        IReadOnlyList<int> attackRollBonusBySkillLevel,
        int consumeStatusStacks,
        bool triggerOnHit,
        bool triggerOnMiss,
        bool allowCritical
    )
    {
        ReadinessStatusId = SkillContentNameRules.Normalize(readinessStatusId);
        TriggerWeaponFamilies = SkillDefinitionCollectionFreeze.List(triggerWeaponFamilies);
        DamageTag = SkillContentNameRules.Normalize(damageTag);
        AttackDefenseMode = SkillContentNameRules.Normalize(attackDefenseMode);
        AttackRollBonusBySkillLevel = SkillDefinitionCollectionFreeze.List(
            attackRollBonusBySkillLevel
        );
        ConsumeStatusStacks = consumeStatusStacks;
        TriggerOnHit = triggerOnHit;
        TriggerOnMiss = triggerOnMiss;
        AllowCritical = allowCritical;
    }

    public StringName ReadinessStatusId { get; }
    public IReadOnlyList<StringName> TriggerWeaponFamilies { get; }
    public StringName DamageTag { get; }
    public StringName AttackDefenseMode { get; }
    public IReadOnlyList<int> AttackRollBonusBySkillLevel { get; }
    public int ConsumeStatusStacks { get; }
    public bool TriggerOnHit { get; }
    public bool TriggerOnMiss { get; }
    public bool AllowCritical { get; }

    internal CombatSkillAttackDefenseMode AttackDefenseModeKind =>
        CombatSkillContentRules.ToAttackDefenseMode(AttackDefenseMode);

    public int GetAttackRollBonus(int skillLevel)
    {
        if (AttackRollBonusBySkillLevel == null || AttackRollBonusBySkillLevel.Count == 0)
            return 0;
        return AttackRollBonusBySkillLevel[
            Math.Clamp(skillLevel, 0, AttackRollBonusBySkillLevel.Count - 1)
        ];
    }

    public bool SupportsWeaponFamily(StringName weaponFamily)
    {
        foreach (StringName configuredFamily in TriggerWeaponFamilies)
        {
            if (configuredFamily == weaponFamily)
                return true;
        }
        return false;
    }

}

public sealed class CombatSkillDefinition
{
    private static readonly IReadOnlyList<CombatCastVariantDefinition> EmptyCastVariants =
        System.Array.Empty<CombatCastVariantDefinition>();
    private static readonly IReadOnlyDictionary<int, CombatSkillLevelOverrideImportModel> EmptyLevelOverrides =
        SkillTypedLevelValueMaps.Freeze<CombatSkillLevelOverrideImportModel>(null);

    public CombatSkillDefinition(
        StringName skillId,
        StringName targetMode,
        StringName targetTeamFilter,
        StringName rangePattern,
        int rangeValue,
        StringName areaPattern,
        int areaValue,
        bool requiresLos,
        int apCost,
        int mpCost,
        int staminaCost,
        int cooldownTu,
        int castingTimeTu,
        int castingMaintenanceDc,
        int castingSpellControlDc,
        StringName pendingCastBindingMode,
        int attackRollBonus,
        StringName attackResolutionMode,
        int auraCost,
        IReadOnlyDictionary<int, CombatSkillLevelOverrideImportModel> levelOverrides,
        StringName masteryTriggerMode,
        StringName masteryAmountMode,
        StringName spellFateMode,
        StringName spellCriticalMode,
        int spellCriticalMpRefundPercent,
        IReadOnlyList<int> fumbleProtectionCurve,
        int fumbleProtectionExtraMpPercent,
        StringName backlashMode,
        StringName backlashTargetFilter,
        int backlashOffsetRadius,
        StringName areaOriginMode,
        StringName areaDirectionMode,
        IReadOnlyList<StringName> aiTags,
        IReadOnlyList<StringName> deliveryCategories,
        StringName specialResolutionProfileId,
        StringName targetSelectionMode,
        int minTargetCount,
        int maxTargetCount,
        bool allowRepeatTarget,
        int maxHitsPerTarget,
        StringName selectionOrderMode,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<CombatEffectDefinition> passiveEffectDefinitions,
        IReadOnlyList<CombatCastVariantDefinition> castVariants,
        IReadOnlyList<StringName> requiredWeaponFamilies,
        IReadOnlyList<StringName> excludedWeaponFamilies,
        IReadOnlyList<StringName> excludedWeaponTypeIds,
        bool requiresEquippedShield,
        int masteryLowHpBonusMultiplier,
        int masteryLowHpThresholdPercent,
        StringName weaponRangePolicy = default,
        StringName projectileKind = default,
        StringName attackRollBonusStatusId = default,
        int attackRollBonusStatusStackDivisor = 0,
        int randomChainAttackCount = 0,
        bool randomChainContinueOnMiss = false,
        IReadOnlyList<StringName> requiredWeaponTypeIds = null,
        bool allowsNaturalWeapon = false,
        CombatWindupDefinition windup = null,
        bool requiresHeavyWeapon = false,
        StringName attackDefenseMode = default,
        CombatSpellReactionDefinition spellReaction = null,
        int rangeMovePointCapacityMultiplier = 0,
        CombatDirectionalPiercingDefinition directionalPiercing = null,
        bool groundEffectRequireFullArea = false,
        bool groundEffectRequireEmpty = false,
        bool groundEffectRequireTraversable = false,
        CombatApproachAttackDefinition approachAttack = null,
        CombatLineThroughAttackDefinition lineThroughAttack = null,
        int masteryBaseAmount = 1,
        CombatRangedWeaponReactionDefinition rangedWeaponReaction = null,
        CombatSequentialLineHitDefinition sequentialLineHit = null,
        StringName unitTargetResolutionMode = default,
        int mpCostPerTargetSlot = 0,
        int staminaCostPerTargetSlot = 0,
        IReadOnlyList<StringName> excludedTargetCreatureTypeTags = null,
        CombatRearAttackDefinition rearAttack = null,
        BattleGroundPresentationStyle groundPresentationStyle = BattleGroundPresentationStyle.None,
        StringName animationProfileId = null,
        BattleSpellAttackDeliveryKind attackDeliveryKind = BattleSpellAttackDeliveryKind.NonWeapon,
        IReadOnlyList<StringName> requiredTargetCreatureTypeTags = null,
        bool requireApplicableRecoveryTarget = false
    )
    {
        SkillId = skillId;
        TargetMode = targetMode;
        TargetTeamFilter = targetTeamFilter;
        RangePattern = rangePattern;
        RangeValue = rangeValue;
        AreaPattern = areaPattern;
        AreaValue = areaValue;
        RequiresLos = requiresLos;
        ApCost = apCost;
        MpCost = mpCost;
        StaminaCost = staminaCost;
        CooldownTu = cooldownTu;
        CastingTimeTu = castingTimeTu;
        CastingMaintenanceDc = castingMaintenanceDc;
        CastingSpellControlDc = castingSpellControlDc;
        PendingCastBindingMode = pendingCastBindingMode;
        AttackRollBonus = attackRollBonus;
        AttackResolutionMode = attackResolutionMode;
        AuraCost = auraCost;
        LevelOverrides = FreezeLevelOverrides(levelOverrides);
        MasteryTriggerMode = masteryTriggerMode;
        MasteryAmountMode = masteryAmountMode;
        MasteryBaseAmount = masteryBaseAmount;
        SpellFateMode = spellFateMode;
        SpellCriticalMode = spellCriticalMode;
        SpellCriticalMpRefundPercent = spellCriticalMpRefundPercent;
        FumbleProtectionCurve = SkillDefinitionCollectionFreeze.List(
            fumbleProtectionCurve
        );
        FumbleProtectionExtraMpPercent = fumbleProtectionExtraMpPercent;
        BacklashMode = backlashMode;
        BacklashTargetFilter = backlashTargetFilter;
        BacklashOffsetRadius = backlashOffsetRadius;
        AreaOriginMode = areaOriginMode;
        AreaDirectionMode = areaDirectionMode;
        AiTags = SkillDefinitionCollectionFreeze.List(aiTags);
        DeliveryCategories = SkillDefinitionCollectionFreeze.List(
            deliveryCategories
        );
        SpecialResolutionProfileId = specialResolutionProfileId;
        TargetSelectionMode = targetSelectionMode;
        MinTargetCount = minTargetCount;
        MaxTargetCount = maxTargetCount;
        AllowRepeatTarget = allowRepeatTarget;
        MaxHitsPerTarget = maxHitsPerTarget;
        SelectionOrderMode = selectionOrderMode;
        EffectDefinitions = SkillDefinitionCollectionFreeze.List(effectDefinitions);
        PassiveEffectDefinitions = SkillDefinitionCollectionFreeze.List(
            passiveEffectDefinitions
        );
        CastVariants = SkillDefinitionCollectionFreeze.List(castVariants);
        RequiredWeaponFamilies = SkillDefinitionCollectionFreeze.List(
            requiredWeaponFamilies
        );
        AllowsNaturalWeapon = allowsNaturalWeapon;
        RequiredWeaponTypeIds = SkillDefinitionCollectionFreeze.List(
            requiredWeaponTypeIds
        );
        ExcludedWeaponFamilies = SkillDefinitionCollectionFreeze.List(
            excludedWeaponFamilies
        );
        ExcludedWeaponTypeIds = SkillDefinitionCollectionFreeze.List(
            excludedWeaponTypeIds
        );
        RequiresEquippedShield = requiresEquippedShield;
        MasteryLowHpBonusMultiplier = masteryLowHpBonusMultiplier;
        MasteryLowHpThresholdPercent = masteryLowHpThresholdPercent;
        WeaponRangePolicy = weaponRangePolicy;
        ProjectileKind = projectileKind;
        AttackRollBonusStatusId = attackRollBonusStatusId;
        AttackRollBonusStatusStackDivisor = attackRollBonusStatusStackDivisor;
        RandomChainAttackCount = randomChainAttackCount;
        RandomChainContinueOnMiss = randomChainContinueOnMiss;
        Windup = windup;
        RequiresHeavyWeapon = requiresHeavyWeapon;
        AttackDefenseMode = attackDefenseMode;
        SpellReaction = spellReaction;
        RangedWeaponReaction = rangedWeaponReaction;
        RangeMovePointCapacityMultiplier = rangeMovePointCapacityMultiplier;
        DirectionalPiercing = directionalPiercing;
        GroundEffectRequireFullArea = groundEffectRequireFullArea;
        GroundEffectRequireEmpty = groundEffectRequireEmpty;
        GroundEffectRequireTraversable = groundEffectRequireTraversable;
        GroundPresentationStyle = groundPresentationStyle;
        AnimationProfileId = animationProfileId ?? (StringName)"";
        AttackDeliveryKind = attackDeliveryKind;
        ApproachAttack = approachAttack;
        RearAttack = rearAttack;
        LineThroughAttack = lineThroughAttack;
        SequentialLineHit = sequentialLineHit;
        UnitTargetResolutionMode = unitTargetResolutionMode;
        MpCostPerTargetSlot = mpCostPerTargetSlot;
        StaminaCostPerTargetSlot = staminaCostPerTargetSlot;
        ExcludedTargetCreatureTypeTags = SkillDefinitionCollectionFreeze.List(
            excludedTargetCreatureTypeTags
        );
        RequiredTargetCreatureTypeTags = SkillDefinitionCollectionFreeze.List(requiredTargetCreatureTypeTags);
        RequireApplicableRecoveryTarget = requireApplicableRecoveryTarget;
    }

    public StringName SkillId { get; }
    public StringName TargetMode { get; }
    public StringName TargetTeamFilter { get; }
    public StringName RangePattern { get; }
    public int RangeValue { get; }
    public int RangeMovePointCapacityMultiplier { get; }
    public StringName WeaponRangePolicy { get; }
    internal CombatWeaponRangePolicy WeaponRangePolicyKind =>
        CombatWeaponRangePolicyRules.ToPolicy(WeaponRangePolicy);
    public StringName AreaPattern { get; }
    public int AreaValue { get; }
    public bool RequiresLos { get; }
    public bool RequireApplicableRecoveryTarget { get; }
    public bool GroundEffectRequireFullArea { get; }
    public bool GroundEffectRequireEmpty { get; }
    public bool GroundEffectRequireTraversable { get; }
    public BattleGroundPresentationStyle GroundPresentationStyle { get; }
    public StringName AnimationProfileId { get; }
    public BattleSpellAttackDeliveryKind AttackDeliveryKind { get; }
    public int ApCost { get; }
    public int MpCost { get; }
    public int StaminaCost { get; }
    public int MpCostPerTargetSlot { get; }
    public int StaminaCostPerTargetSlot { get; }
    public int CooldownTu { get; }
    public int CastingTimeTu { get; }
    public int CastingMaintenanceDc { get; }
    public int CastingSpellControlDc { get; }
    public StringName PendingCastBindingMode { get; }
    public int AttackRollBonus { get; }
    public StringName AttackResolutionMode { get; }
    public StringName AttackDefenseMode { get; }
    public CombatSpellReactionDefinition SpellReaction { get; }
    public CombatRangedWeaponReactionDefinition RangedWeaponReaction { get; }
    public CombatDirectionalPiercingDefinition DirectionalPiercing { get; }
    public CombatApproachAttackDefinition ApproachAttack { get; }
    public CombatRearAttackDefinition RearAttack { get; }
    public CombatLineThroughAttackDefinition LineThroughAttack { get; }
    public CombatSequentialLineHitDefinition SequentialLineHit { get; }
    public int AuraCost { get; }
    public IReadOnlyDictionary<int, CombatSkillLevelOverrideImportModel> LevelOverrides { get; }
    public StringName MasteryTriggerMode { get; }
    public StringName MasteryAmountMode { get; }
    public int MasteryBaseAmount { get; }
    public StringName SpellFateMode { get; }
    public StringName SpellCriticalMode { get; }
    public int SpellCriticalMpRefundPercent { get; }
    public IReadOnlyList<int> FumbleProtectionCurve { get; }
    public int FumbleProtectionExtraMpPercent { get; }
    public StringName BacklashMode { get; }
    public StringName BacklashTargetFilter { get; }
    public int BacklashOffsetRadius { get; }
    public StringName AreaOriginMode { get; }
    public StringName AreaDirectionMode { get; }
    public IReadOnlyList<StringName> AiTags { get; }
    public IReadOnlyList<StringName> DeliveryCategories { get; }
    public StringName ProjectileKind { get; }
    public StringName AttackRollBonusStatusId { get; }
    public int AttackRollBonusStatusStackDivisor { get; }
    public StringName SpecialResolutionProfileId { get; }
    public StringName TargetSelectionMode { get; }
    public int MinTargetCount { get; }
    public int MaxTargetCount { get; }
    public bool AllowRepeatTarget { get; }
    public StringName UnitTargetResolutionMode { get; }
    public int MaxHitsPerTarget { get; }
    public int RandomChainAttackCount { get; }
    public bool RandomChainContinueOnMiss { get; }
    public StringName SelectionOrderMode { get; }
    public IReadOnlyList<CombatEffectDefinition> EffectDefinitions { get; }
    public IReadOnlyList<CombatEffectDefinition> PassiveEffectDefinitions { get; }
    public IReadOnlyList<CombatCastVariantDefinition> CastVariants { get; }
    public IReadOnlyList<StringName> RequiredWeaponFamilies { get; }
    public bool AllowsNaturalWeapon { get; }
    public CombatWindupDefinition Windup { get; }
    public bool RequiresHeavyWeapon { get; }
    public IReadOnlyList<StringName> RequiredWeaponTypeIds { get; }
    public IReadOnlyList<StringName> ExcludedWeaponFamilies { get; }
    public IReadOnlyList<StringName> ExcludedWeaponTypeIds { get; }
    public IReadOnlyList<StringName> ExcludedTargetCreatureTypeTags { get; }
    public IReadOnlyList<StringName> RequiredTargetCreatureTypeTags { get; }
    public bool RequiresEquippedShield { get; }
    public int MasteryLowHpBonusMultiplier { get; }
    public int MasteryLowHpThresholdPercent { get; }
    internal BattleTargetMode TargetModeKind => BattleTypedNames.ToTargetMode(TargetMode);
    internal BattleTargetFilter TargetFilterKind => BattleTypedNames.ToTargetFilter(TargetTeamFilter);
    internal BattleTargetSelectionMode TargetSelectionModeKind =>
        BattleTypedNames.ToTargetSelectionMode(TargetSelectionMode);
    internal BattleTargetSelectionOrderMode SelectionOrderModeKind =>
        BattleTypedNames.ToTargetSelectionOrderMode(SelectionOrderMode);
    internal CombatUnitTargetResolutionMode UnitTargetResolutionModeKind =>
        CombatUnitTargetResolutionContentRules.ToMode(UnitTargetResolutionMode);
    internal PendingCastBindingModeKind PendingCastBindingModeKind =>
        BattleTypedNames.ToPendingCastBindingMode(PendingCastBindingMode);
    internal CombatSkillMasteryTriggerMode MasteryTriggerModeKind =>
        BattleTypedNames.ToCombatSkillMasteryTriggerMode(MasteryTriggerMode);
    internal CombatSkillMasteryAmountMode MasteryAmountModeKind =>
        BattleTypedNames.ToCombatSkillMasteryAmountMode(MasteryAmountMode);
    internal CombatSpellFateMode SpellFateModeKind =>
        CombatSkillContentRules.ToSpellFateMode(SpellFateMode);
    internal CombatSkillAttackResolutionMode AttackResolutionModeKind =>
        CombatSkillContentRules.ToAttackResolutionMode(AttackResolutionMode);
    internal CombatSkillAttackResolutionMode GetEffectiveAttackResolutionMode(int skillLevel)
    {
        return BuildLevelOverride(skillLevel)?.AttackResolutionMode switch
        {
            CombatSkillLevelOverrideAttackResolutionMode.Auto =>
                CombatSkillAttackResolutionMode.Auto,
            CombatSkillLevelOverrideAttackResolutionMode.DirectEffect =>
                CombatSkillAttackResolutionMode.DirectEffect,
            CombatSkillLevelOverrideAttackResolutionMode.FateAttack =>
                CombatSkillAttackResolutionMode.FateAttack,
            CombatSkillLevelOverrideAttackResolutionMode.ForceHitNoCrit =>
                CombatSkillAttackResolutionMode.ForceHitNoCrit,
            _ => AttackResolutionModeKind,
        };
    }
    internal CombatSkillAttackDefenseMode AttackDefenseModeKind =>
        CombatSkillContentRules.ToAttackDefenseMode(AttackDefenseMode);
    internal CombatSkillAttackDefenseMode GetEffectiveAttackDefenseMode(int skillLevel)
    {
        return BuildLevelOverride(skillLevel)?.AttackDefenseMode switch
        {
            CombatSkillLevelOverrideAttackDefenseMode.Normal =>
                CombatSkillAttackDefenseMode.Normal,
            CombatSkillLevelOverrideAttackDefenseMode.Touch =>
                CombatSkillAttackDefenseMode.Touch,
            CombatSkillLevelOverrideAttackDefenseMode.FlatFooted =>
                CombatSkillAttackDefenseMode.FlatFooted,
            _ => AttackDefenseModeKind,
        };
    }
    internal CombatProjectileKind ProjectileKindTyped =>
        CombatProjectileContentRules.ToProjectileKind(ProjectileKind);
    internal CombatSpellCriticalMode SpellCriticalModeKind =>
        CombatSkillContentRules.ToSpellCriticalMode(SpellCriticalMode);
    internal CombatSkillBacklashMode BacklashModeKind =>
        CombatSkillContentRules.ToBacklashMode(BacklashMode);
    internal CombatAreaOriginMode AreaOriginModeKind =>
        CombatSkillContentRules.ToAreaOriginMode(AreaOriginMode);
    internal CombatAreaDirectionMode AreaDirectionModeKind =>
        CombatSkillContentRules.ToAreaDirectionMode(AreaDirectionMode);

    public CombatSkillResourceCosts GetEffectiveResourceCostValues(int skillLevel)
    {
        CombatSkillLevelOverrideImportModel overrides = BuildLevelOverride(skillLevel);
        return new CombatSkillResourceCosts(
            overrides?.ApCost ?? ApCost,
            overrides?.MpCost ?? MpCost,
            overrides?.StaminaCost ?? StaminaCost,
            overrides?.AuraCost ?? AuraCost,
            overrides?.CooldownTu ?? CooldownTu
        );
    }

    public int GetEffectiveMpCostPerTargetSlot(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.MpCostPerTargetSlot ?? MpCostPerTargetSlot;

    public int GetEffectiveStaminaCostPerTargetSlot(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.StaminaCostPerTargetSlot ?? StaminaCostPerTargetSlot;

    public int GetEffectiveAttackRollBonus(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.AttackRollBonus ?? AttackRollBonus;

    public int GetEffectiveCastingTimeTu(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.CastingTimeTu ?? CastingTimeTu;

    public int GetEffectiveCastingMaintenanceDc(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.CastingMaintenanceDc ?? CastingMaintenanceDc;

    public int GetEffectiveCastingSpellControlDc(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.CastingSpellControlDc ?? CastingSpellControlDc;

    public PendingCastBindingModeKind GetEffectivePendingCastBindingMode(int skillLevel)
    {
        return BuildLevelOverride(skillLevel)?.PendingCastBindingMode
            ?? PendingCastBindingModeKind;
    }

    public StringName GetEffectiveAreaPattern(int skillLevel)
    {
        CombatSkillLevelOverrideAreaPattern? areaPattern =
            BuildLevelOverride(skillLevel)?.AreaPattern;
        return areaPattern.HasValue ? ToAreaPatternName(areaPattern.Value) : AreaPattern;
    }

    public int GetEffectiveAreaValue(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.AreaValue ?? AreaValue;

    public int GetEffectiveRangeValue(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.RangeValue ?? RangeValue;

    public int GetEffectiveRangeValue(int skillLevel, int movePointCapacity)
    {
        if (RangeMovePointCapacityMultiplier <= 0)
            return GetEffectiveRangeValue(skillLevel);
        long dynamicRange =
            (long)System.Math.Max(movePointCapacity, 0) * RangeMovePointCapacityMultiplier;
        return dynamicRange >= int.MaxValue ? int.MaxValue : (int)dynamicRange;
    }

    public int GetEffectiveMaxTargetCount(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.MaxTargetCount ?? MaxTargetCount;

    public int GetEffectiveRandomChainAttackCount(int skillLevel) =>
        BuildLevelOverride(skillLevel)?.RandomChainAttackCount ?? RandomChainAttackCount;

    public bool HasCastingTime(int skillLevel) => GetEffectiveCastingTimeTu(skillLevel) > 0;

    public bool HasSpellFateControl() => SpellFateModeKind == CombatSpellFateMode.ControlRoll;

    internal CombatSkillDefinition WithStaminaCost(int staminaCost) =>
        new(
            SkillId,
            TargetMode,
            TargetTeamFilter,
            RangePattern,
            RangeValue,
            AreaPattern,
            AreaValue,
            RequiresLos,
            ApCost,
            MpCost,
            staminaCost,
            CooldownTu,
            CastingTimeTu,
            CastingMaintenanceDc,
            CastingSpellControlDc,
            PendingCastBindingMode,
            AttackRollBonus,
            AttackResolutionMode,
            AuraCost,
            LevelOverrides,
            MasteryTriggerMode,
            MasteryAmountMode,
            SpellFateMode,
            SpellCriticalMode,
            SpellCriticalMpRefundPercent,
            FumbleProtectionCurve,
            FumbleProtectionExtraMpPercent,
            BacklashMode,
            BacklashTargetFilter,
            BacklashOffsetRadius,
            AreaOriginMode,
            AreaDirectionMode,
            AiTags,
            DeliveryCategories,
            SpecialResolutionProfileId,
            TargetSelectionMode,
            MinTargetCount,
            MaxTargetCount,
            AllowRepeatTarget,
            MaxHitsPerTarget,
            SelectionOrderMode,
            EffectDefinitions,
            PassiveEffectDefinitions,
            CastVariants,
            RequiredWeaponFamilies,
            ExcludedWeaponFamilies,
            ExcludedWeaponTypeIds,
            RequiresEquippedShield,
            MasteryLowHpBonusMultiplier,
            MasteryLowHpThresholdPercent,
            WeaponRangePolicy,
            ProjectileKind,
            AttackRollBonusStatusId,
            AttackRollBonusStatusStackDivisor,
            RandomChainAttackCount,
            RandomChainContinueOnMiss,
            RequiredWeaponTypeIds,
            AllowsNaturalWeapon,
            Windup,
            RequiresHeavyWeapon,
            AttackDefenseMode,
            SpellReaction,
            RangeMovePointCapacityMultiplier,
            DirectionalPiercing,
            GroundEffectRequireFullArea,
            GroundEffectRequireEmpty,
            GroundEffectRequireTraversable,
            ApproachAttack,
            LineThroughAttack,
            MasteryBaseAmount,
            RangedWeaponReaction,
            SequentialLineHit,
            UnitTargetResolutionMode,
            MpCostPerTargetSlot,
            StaminaCostPerTargetSlot,
            ExcludedTargetCreatureTypeTags,
            RearAttack,
            GroundPresentationStyle,
            AnimationProfileId,
            AttackDeliveryKind,
            RequiredTargetCreatureTypeTags,
            RequireApplicableRecoveryTarget
        );

    internal CombatSkillDefinition WithArea(StringName areaPattern, int areaValue) =>
        new(
            SkillId,
            TargetMode,
            TargetTeamFilter,
            RangePattern,
            RangeValue,
            areaPattern,
            areaValue,
            RequiresLos,
            ApCost,
            MpCost,
            StaminaCost,
            CooldownTu,
            CastingTimeTu,
            CastingMaintenanceDc,
            CastingSpellControlDc,
            PendingCastBindingMode,
            AttackRollBonus,
            AttackResolutionMode,
            AuraCost,
            LevelOverrides,
            MasteryTriggerMode,
            MasteryAmountMode,
            SpellFateMode,
            SpellCriticalMode,
            SpellCriticalMpRefundPercent,
            FumbleProtectionCurve,
            FumbleProtectionExtraMpPercent,
            BacklashMode,
            BacklashTargetFilter,
            BacklashOffsetRadius,
            AreaOriginMode,
            AreaDirectionMode,
            AiTags,
            DeliveryCategories,
            SpecialResolutionProfileId,
            TargetSelectionMode,
            MinTargetCount,
            MaxTargetCount,
            AllowRepeatTarget,
            MaxHitsPerTarget,
            SelectionOrderMode,
            EffectDefinitions,
            PassiveEffectDefinitions,
            CastVariants,
            RequiredWeaponFamilies,
            ExcludedWeaponFamilies,
            ExcludedWeaponTypeIds,
            RequiresEquippedShield,
            MasteryLowHpBonusMultiplier,
            MasteryLowHpThresholdPercent,
            WeaponRangePolicy,
            ProjectileKind,
            AttackRollBonusStatusId,
            AttackRollBonusStatusStackDivisor,
            RandomChainAttackCount,
            RandomChainContinueOnMiss,
            RequiredWeaponTypeIds,
            AllowsNaturalWeapon,
            Windup,
            RequiresHeavyWeapon,
            AttackDefenseMode,
            SpellReaction,
            RangeMovePointCapacityMultiplier,
            DirectionalPiercing,
            GroundEffectRequireFullArea,
            GroundEffectRequireEmpty,
            GroundEffectRequireTraversable,
            ApproachAttack,
            LineThroughAttack,
            MasteryBaseAmount,
            RangedWeaponReaction,
            SequentialLineHit,
            UnitTargetResolutionMode,
            MpCostPerTargetSlot,
            StaminaCostPerTargetSlot,
            ExcludedTargetCreatureTypeTags,
            RearAttack,
            GroundPresentationStyle,
            AnimationProfileId,
            AttackDeliveryKind,
            RequiredTargetCreatureTypeTags,
            RequireApplicableRecoveryTarget
        );

    public int GetFumbleProtectionLimit(int skillLevel)
    {
        if (FumbleProtectionCurve.Count == 0)
            return 0;
        int index = Math.Clamp(skillLevel, 0, FumbleProtectionCurve.Count - 1);
        return Math.Max(FumbleProtectionCurve[index], 0);
    }

    public bool UsesGroundAnchorDriftBacklash() =>
        BacklashModeKind == CombatSkillBacklashMode.GroundAnchorDrift;

    public IReadOnlyList<CombatCastVariantDefinition> GetUnlockedCastVariants(int skillLevel)
    {
        if (CastVariants.Count == 0)
            return EmptyCastVariants;
        var result = new List<CombatCastVariantDefinition>();
        foreach (CombatCastVariantDefinition variant in CastVariants)
        {
            if (variant != null && skillLevel >= variant.MinSkillLevel)
                result.Add(variant);
        }
        return result.Count > 0
            ? new ReadOnlyCollection<CombatCastVariantDefinition>(result)
            : EmptyCastVariants;
    }

#if !CONTENT_JSON_OFFLINE
    internal static CombatSkillDefinition FromDiagnosticFixture(
        CombatSkillDef source,
        StringName fallbackSkillId,
        string path
    )
    {
        if (source == null)
            return null;
        string sourceLabel = string.IsNullOrWhiteSpace(path)
            ? $"<CombatSkillDef:{fallbackSkillId}>"
            : path;
        var context = new JsonContentEntryContext(
            SkillContentJsonAuthoringDomain.DomainId,
            fallbackSkillId.ToString(),
            sourceLabel,
            "/entries/0"
        );
        ContentImportStageResult<CombatSkillImportModel> adapted =
            SkillDiagnosticFixtureProjection.TryProjectCombat(context, source, fallbackSkillId);
        if (adapted.HasValue)
        {
            return SkillDefinitionProjector.ProjectCombat(
                adapted.Value,
                adapted.Value.SkillId
            );
        }
        throw BuildAdaptationFailure(sourceLabel, adapted.Diagnostics);
    }
#endif

    private static InvalidDataException BuildAdaptationFailure(
        string sourceLabel,
        IReadOnlyList<ContentJsonDiagnostic> diagnostics
    )
    {
        var details = new List<string>(diagnostics.Count);
        foreach (ContentJsonDiagnostic diagnostic in diagnostics)
        {
            details.Add(
                $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"
            );
        }
        return new InvalidDataException(
            $"Combat skill diagnostic fixture '{sourceLabel}' cannot enter the canonical import model: "
                + string.Join(" | ", details)
        );
    }

    private CombatSkillLevelOverrideImportModel BuildLevelOverride(int skillLevel)
    {
        if (LevelOverrides.Count == 0)
            return null;
        CombatSkillLevelOverrideImportModel merged = null;
        foreach ((int level, CombatSkillLevelOverrideImportModel levelOverride) in LevelOverrides)
        {
            if (level < 0)
                continue;
            if (level > skillLevel)
                break;
            merged = merged == null ? levelOverride : merged.Overlay(levelOverride);
        }
        return merged;
    }

    private static IReadOnlyDictionary<int, CombatSkillLevelOverrideImportModel> FreezeLevelOverrides(
        IReadOnlyDictionary<int, CombatSkillLevelOverrideImportModel> values
    ) => SkillTypedLevelValueMaps.Freeze(values);

    private static StringName ToAreaPatternName(CombatSkillLevelOverrideAreaPattern value)
    {
        return value switch
        {
            CombatSkillLevelOverrideAreaPattern.Single => "single",
            CombatSkillLevelOverrideAreaPattern.Self => "self",
            CombatSkillLevelOverrideAreaPattern.Diamond => "diamond",
            CombatSkillLevelOverrideAreaPattern.Square => "square",
            CombatSkillLevelOverrideAreaPattern.Radius => "radius",
            CombatSkillLevelOverrideAreaPattern.Cross => "cross",
            CombatSkillLevelOverrideAreaPattern.Line => "line",
            CombatSkillLevelOverrideAreaPattern.Cone => "cone",
            CombatSkillLevelOverrideAreaPattern.NarrowCone => "narrow_cone",
            CombatSkillLevelOverrideAreaPattern.FrontArc => "front_arc",
            _ => "",
        };
    }

}

public enum CombatCastSquare2CornerKind
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

public sealed class CombatCastVariantDefinition
{
    public CombatCastVariantDefinition(
        StringName variantId,
        string displayName,
        string description,
        int minSkillLevel,
        StringName targetMode,
        StringName footprintPattern,
        int requiredCoordCount,
        IReadOnlyList<StringName> allowedBaseTerrains,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        CombatCastSquare2CornerKind? square2Corner = null,
        StringName projectileKindOverride = default
    )
    {
        VariantId = variantId;
        DisplayName = displayName ?? "";
        Description = description ?? "";
        MinSkillLevel = minSkillLevel;
        TargetMode = targetMode;
        FootprintPattern = footprintPattern;
        RequiredCoordCount = requiredCoordCount;
        AllowedBaseTerrains = SkillDefinitionCollectionFreeze.List(
            allowedBaseTerrains
        );
        EffectDefinitions = SkillDefinitionCollectionFreeze.List(effectDefinitions);
        ProjectileKindOverride = projectileKindOverride;
        if (square2Corner.HasValue && !Enum.IsDefined(square2Corner.Value))
            throw new ArgumentOutOfRangeException(nameof(square2Corner));
        Square2Corner = square2Corner;
    }

    public StringName VariantId { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public int MinSkillLevel { get; }
    public StringName TargetMode { get; }
    public StringName FootprintPattern { get; }
    public int RequiredCoordCount { get; }
    public IReadOnlyList<StringName> AllowedBaseTerrains { get; }
    public IReadOnlyList<CombatEffectDefinition> EffectDefinitions { get; }
    public StringName ProjectileKindOverride { get; }
    public CombatCastSquare2CornerKind? Square2Corner { get; }
    internal BattleTargetMode TargetModeKind => BattleTypedNames.ToTargetMode(TargetMode);
    internal CombatCastFootprintPattern FootprintPatternKind =>
        CombatSkillTargetingContentRules.ToFootprintPattern(FootprintPattern);
    internal CombatProjectileKind ProjectileKindOverrideTyped =>
        CombatProjectileContentRules.ToProjectileKind(ProjectileKindOverride);

}

public sealed class CombatDamageSegmentDefinition
{
    public CombatDamageSegmentDefinition(
        StringName damageTag,
        int power,
        int diceCount,
        int diceSides,
        int diceBonus,
        double preResistanceDamageMultiplier,
        IReadOnlyList<StringName> damageTags = null,
        IReadOnlyList<StringName> mitigationBypassDamageTags = null,
        IReadOnlyList<StringName> mitigationBypassTiers = null,
        bool doubleDiceOnCritical = false
    )
    {
        DamageTag = damageTag;
        Power = power;
        DiceCount = diceCount;
        DiceSides = diceSides;
        DiceBonus = diceBonus;
        PreResistanceDamageMultiplier = preResistanceDamageMultiplier;
        DamageTags = SkillDefinitionCollectionFreeze.List(damageTags);
        MitigationBypassDamageTags = SkillDefinitionCollectionFreeze.List(
            mitigationBypassDamageTags
        );
        MitigationBypassTiers = SkillDefinitionCollectionFreeze.List(
            mitigationBypassTiers
        );
        DoubleDiceOnCritical = doubleDiceOnCritical;
    }

    public StringName DamageTag { get; }
    public int Power { get; }
    public int DiceCount { get; }
    public int DiceSides { get; }
    public int DiceBonus { get; }
    public double PreResistanceDamageMultiplier { get; }
    public IReadOnlyList<StringName> DamageTags { get; }
    public IReadOnlyList<StringName> MitigationBypassDamageTags { get; }
    public IReadOnlyList<StringName> MitigationBypassTiers { get; }
    public bool DoubleDiceOnCritical { get; }

}

public sealed class CombatTargetDamageMultiplierRuleDefinition
{
    public CombatTargetDamageMultiplierRuleDefinition(
        IReadOnlyList<StringName> anyCreatureTypeTags,
        IReadOnlyList<StringName> allCreatureTypeTags,
        IReadOnlyList<StringName> excludedCreatureTypeTags,
        int multiplierPercent
    )
    {
        AnyCreatureTypeTags = SkillDefinitionCollectionFreeze.List(
            anyCreatureTypeTags
        );
        AllCreatureTypeTags = SkillDefinitionCollectionFreeze.List(
            allCreatureTypeTags
        );
        ExcludedCreatureTypeTags = SkillDefinitionCollectionFreeze.List(
            excludedCreatureTypeTags
        );
        MultiplierPercent = multiplierPercent;
    }

    public IReadOnlyList<StringName> AnyCreatureTypeTags { get; }
    public IReadOnlyList<StringName> AllCreatureTypeTags { get; }
    public IReadOnlyList<StringName> ExcludedCreatureTypeTags { get; }
    public int MultiplierPercent { get; }

#if !CONTENT_JSON_OFFLINE
    internal bool Matches(BattleUnitState targetUnit)
    {
        if (targetUnit == null)
        {
            return false;
        }
        foreach (StringName excluded in ExcludedCreatureTypeTags)
        {
            if (excluded != "" && targetUnit.HasCreatureTypeTag(excluded))
            {
                return false;
            }
        }
        foreach (StringName required in AllCreatureTypeTags)
        {
            if (required == "" || !targetUnit.HasCreatureTypeTag(required))
            {
                return false;
            }
        }
        if (AnyCreatureTypeTags.Count == 0)
        {
            return AllCreatureTypeTags.Count > 0;
        }
        foreach (StringName candidate in AnyCreatureTypeTags)
        {
            if (candidate != "" && targetUnit.HasCreatureTypeTag(candidate))
            {
                return true;
            }
        }
        return false;
    }
#endif

}

public sealed class CombatWeightedStatusOutcomeDefinition
{
    public CombatWeightedStatusOutcomeDefinition(
        StringName outcomeId,
        int weight,
        CombatEffectDefinition statusEffect
    )
    {
        OutcomeId = SkillContentNameRules.Normalize(outcomeId);
        Weight = weight;
        StatusEffect = statusEffect;
    }

    public StringName OutcomeId { get; }
    public int Weight { get; }
    public CombatEffectDefinition StatusEffect { get; }

}

public sealed record CombatAdditionalStatusApplicationDefinition(
    StringName StatusId,
    int DurationTu
);

public sealed partial class CombatEffectDefinition
{
    public CombatEffectDefinition(
        StringName effectType,
        StringName effectTargetTeamFilter,
        StringName statusId,
        StringName saveFailureStatusId,
        StringName terrainEffectId,
        StringName terrainReplaceTo,
        int heightDelta,
        bool requiresWeapon,
        bool addWeaponDice,
        bool preventRepeatTarget,
        StringName forcedMoveMode,
        int minSkillLevel,
        int maxSkillLevel,
        StringName damageTag,
        int damageRatioPercent,
        double preResistanceDamageMultiplier,
        StringName bonusCondition,
        int hpRatioThresholdPercent,
        StringName damageCategory,
        StringName drBypassTag,
        int diceCount,
        int diceSides,
        int diceBonus,
        int bonusDamageDiceCount,
        int bonusDamageDiceSides,
        int bonusDamageDiceBonus,
        int saveDc,
        StringName saveDcMode,
        StringName saveDcSourceAbility,
        StringName saveAbility,
        bool savePartialOnSuccess,
        StringName saveTag,
        int thresholdBaseValue,
        int thresholdLevelAnchor,
        int thresholdLevelBonusPerDelta,
        int thresholdMaxHpRatioPercent,
        int thresholdCapMaxHpRatioPercent,
        int soulFractureDurationTu,
        int healMultiplierPercent,
        int shieldGainMultiplierPercent,
        int appliedStatusDurationTu,
        int durationTu,
        int tickIntervalTu,
        IReadOnlyList<StringName> effectTags,
        StringName triggerCondition = default,
        int power = 0,
        int rangeBonus = 0,
        int forcedMoveDistance = 0,
        int jumpBaseBudget = 0,
        double jumpStrScale = 0.0,
        double jumpArcRatio = 0.0,
        int jumpRangeMultiplier = 1,
        int jumpMaxHeightDelta = 0,
        int diceSidesBase = 0,
        int diceSidesPerConstitutionMod = 0,
        int diceSidesPerWillpowerMod = 0,
        ICombatEffectPayloadDefinition payload = null,
        IReadOnlyList<StringName> effectCategories = null,
        bool allowRepeatHitsAcrossSteps = false,
        StringName tickEffectType = default,
        StringName lifetimePolicy = default,
        int moveCostDelta = 0,
        StringName renderOverlayId = default,
        int overlayPriority = 0,
        string displayName = "",
        BattleAttackRollModifierSpec accuracyModifierSpec = null,
        StringName doesNotStackWithStatusId = default,
        IReadOnlyList<StringName> doesNotStackWithStatusIds = null,
        IReadOnlyList<StringName> damageTags = null,
        bool useWeaponPhysicalDamageTag = false,
        bool resolveAsWeaponAttack = false,
        bool stopOnMiss = true,
        bool stopOnTargetDown = true,
        bool removeHarmful = false,
        bool removeHarmfulFromAllies = true,
        bool removeBeneficial = false,
        bool removeBeneficialFromEnemies = true,
        bool requireDamageApplied = false,
        int maxStatusRemoved = 0,
        int minHpAfterDamage = 1,
        int deathPreventionPriority = 0,
        int attackRollPenalty = -1,
        bool undispellable = false,
        bool dispellableMagic = false,
        bool dispellableHarmfulMagic = false,
        bool dispellableBeneficialMagic = false,
        StringName mitigationTier = default,
        int secondaryHitDcBase = 10,
        int debuffCountThreshold = 3,
        int baseHeal = 8,
        int healPerLevel = 4,
        int conModBase = 2,
        int conModPer2Levels = 1,
        StringName bodySizeCategory = default,
        StringName stackBehavior = default,
        int stackLimit = 0,
        StringName triggerEvent = default,
        StringName triggerStatusId = default,
        StringName consumedStatusId = default,
        StringName requiredTargetStatusId = default,
        int requiredTargetStatusMinStacks = 0,
        int dicePerConsumedStack = 0,
        int diceSidesPerStack = 0,
        int apGain = 0,
        int freeMovePointsGain = 0,
        bool countsAsDebuffOverride = false,
        bool countsAsDebuff = false,
        bool lockCounterattack = false,
        bool lockGuard = false,
        bool lockDodgeBonus = false,
        bool lockCrit = false,
        int saveBonus = 0,
        int controlSaveBonus = 0,
        int passiveReduction = 0,
        int contentDr = 0,
        int guardBlock = 0,
        int mainSkillLockOtherDebuffCount = 0,
        IReadOnlyList<StringName> saveAdvantageTags = null,
        IReadOnlyList<StringName> saveDisadvantageTags = null,
        IReadOnlyList<StringName> saveImmunityTags = null,
        IReadOnlyList<EquipmentSlotWeightDefinition> equipmentDurabilitySlotWeights = null,
        StringName requiredTargetStatusSourceSelector = default,
        StringName bonusConditionCreatureTypeTag = default,
        StringName bonusConditionTargetStatusId = default,
        int bonusConditionTargetStatusMinStacks = 0,
        IReadOnlyList<StringName> mitigationBypassDamageTags = null,
        IReadOnlyList<StringName> mitigationBypassTiers = null,
        IReadOnlyList<CombatDamageSegmentDefinition> extraDamageSegments = null,
        IReadOnlyList<CombatTargetDamageMultiplierRuleDefinition> targetDamageMultiplierRules = null,
        int attackRollBonus = 0,
        bool consumeOnNextAttackCheck = false,
        bool consumeOnNextSave = false,
        bool attackRollAdvantage = false,
        int sourceBoundWeaponBonusDamageDiceCount = 0,
        int sourceBoundWeaponBonusDamageDiceSides = 0,
        int sourceBoundWeaponBonusDamageDiceBonus = 0,
        int chargeTrapImmunityMinSkillLevel = -1,
        StringName pathStepAreaPattern = default,
        int pathStepRadius = 1,
        string pathStepLogLabel = "",
        StringName repeatHitStatusId = default,
        int repeatHitStatusThreshold = 0,
        int repeatHitStatusMinSkillLevel = 0,
        int repeatHitStatusPower = 1,
        int repeatHitStatusDurationTu = 0,
        string repeatHitStatusLogTemplate = "",
        int fixedAttackCount = 0,
        int weaponDiceMultiplier = 1,
        int bonusWeaponDiceMultiplier = 0,
        bool bonusDamageSeparateEvent = false,
        int meleeComboStackGainBonus = 0,
        StringName comboAttackBonusStatusId = default,
        int comboAttackBonusStackDivisor = 0,
        StringName upkeepResource = default,
        int upkeepIntervalTu = 0,
        int upkeepBaseCost = 0,
        int upkeepEscalationIntervalTu = 0,
        int upkeepCostMultiplier = 1,
        bool breakOnHardControl = false,
        StringName terminationStatusId = default,
        int terminationStatusDurationTu = 0,
        int terminationAttackRollPenalty = 0,
        int terminationCooldownTu = 0,
        StringName requiredTargetCreatureTypeTag = default,
        BattleCognitionKind requiredTargetMinCognition =
            BattleCognitionKind.Unknown,
        int sourceRetreatDistance = 0,
        int grappleMaxHeightGain = 0,
        int healToHpPercentFloor = 0,
        int healMissingHpPercent = 0,
        int maxAffectedTargets = 0,
        bool excludeSource = false,
        StringName targetOrder = default,
        StringName terrainContactMode = default,
        int terrainEffectiveTriggerCount = 0,
        bool terrainRequiresGroundContact = false,
        bool terrainRecheckFromInside = false,
        int terrainMaxActiveInstancesPerSource = 0,
        bool terrainReplaceExistingFromSource = false,
        StringName shieldFamily = default,
        StringName shieldAttributeModifierId = default,
        bool shieldRollPerTarget = false,
        int followUpDamageMultiplierPercent = 100,
        IReadOnlyList<int> followUpAttackRollBonusCurve = null,
        int forcedMoveMaxTargetBodySize = 0,
        IReadOnlyList<CombatWeightedStatusOutcomeDefinition> saveFailureStatusOutcomes = null,
        CombatChainDamageDefinition chainDamage = null,
        int saveDcLevel11 = 0,
        int saveDcLevel17 = 0,
        int saveDcBonus = 0,
        bool skipTurn = false,
        bool breakOnPositiveDamage = false,
        StringName onRemovedStatusId = default,
        int onRemovedStatusDurationTu = 0,
        bool onRemovedStatusNaturalExpireOnly = false,
        IReadOnlyList<StringName> onRemovedStatusSaveImmunityTags = null,
        bool onRemovedStatusUndispellable = false,
        bool onRemovedStatusConsumeAfterNormalTurn = false,
        bool forcedWeaponConfusion = false,
        int forcedWeaponConfusionActivationDamageDiceCount = 0,
        int forcedWeaponConfusionActivationDamageDiceSides = 0,
        int forcedWeaponConfusionActivationDamageMaxTriggers = 0,
        bool grantsNonlethalDefeatEligibility = false,
        CombatSourceStatusGrantDefinition sourceStatusGrantOnHit = null,
        bool incomingAttackRollDisadvantage = false,
        bool lockFacing = false,
        bool consumeAfterNormalTurn = false,
        CombatStatusReapplicationPolicy statusReapplicationPolicy = CombatStatusReapplicationPolicy.Refresh,
        int healMaxHpPercent = 0,
        int healWillpowerModifierCoefficient = 0,
        int movePointCapacityDelta = 0,
        IReadOnlyList<StringName> cleanseAllowedStatusIds = null,
        int cleanseMaxStatusKinds = 0,
        bool cleanseExactStatusIds = false,
        bool healFatalDeadOnly = false,
        IReadOnlyList<StringName> requiredTargetCreatureTypeTags = null,
        StringName mitigationBypassRequiredTraitId = default,
        StringName requiredActualHpLossDamageTag = default,
        StringName dispelRequiredSaveTag = default,
        StringName dispelRequiredStatusId = default,
        IReadOnlyList<CombatAdditionalStatusApplicationDefinition> additionalStatusApplications = null,
        bool selfSaveBeforeTimelineTick = false
    )
    {
        EffectType = effectType;
        EffectTargetTeamFilter = effectTargetTeamFilter;
        RequiredTargetCreatureTypeTag = SkillContentNameRules.Normalize(
            requiredTargetCreatureTypeTag
        );
        RequiredTargetMinCognition =
            requiredTargetMinCognition;
        StatusId = statusId;
        SaveFailureStatusId = saveFailureStatusId;
        SaveFailureStatusOutcomes = SkillDefinitionCollectionFreeze.List(
            saveFailureStatusOutcomes
        );
        AdditionalStatusApplications = SkillDefinitionCollectionFreeze.List(
            additionalStatusApplications
        );
        TerrainEffectId = terrainEffectId;
        TerrainContactMode = terrainContactMode;
        TerrainEffectiveTriggerCount = terrainEffectiveTriggerCount;
        TerrainRequiresGroundContact = terrainRequiresGroundContact;
        TerrainRecheckFromInside = terrainRecheckFromInside;
        TerrainMaxActiveInstancesPerSource = terrainMaxActiveInstancesPerSource;
        TerrainReplaceExistingFromSource = terrainReplaceExistingFromSource;
        TerrainReplaceTo = terrainReplaceTo;
        HeightDelta = heightDelta;
        RequiresWeapon = requiresWeapon;
        AddWeaponDice = addWeaponDice;
        PreventRepeatTarget = preventRepeatTarget;
        ChainDamage = chainDamage;
        ForcedMoveMode = forcedMoveMode;
        MinSkillLevel = minSkillLevel;
        MaxSkillLevel = maxSkillLevel;
        DamageTag = damageTag;
        DamageRatioPercent = damageRatioPercent;
        PreResistanceDamageMultiplier = preResistanceDamageMultiplier;
        WeaponDiceMultiplier = weaponDiceMultiplier;
        BonusWeaponDiceMultiplier = bonusWeaponDiceMultiplier;
        BonusCondition = bonusCondition;
        BonusConditionCreatureTypeTag = bonusConditionCreatureTypeTag;
        BonusConditionTargetStatusId = SkillContentNameRules.Normalize(
            bonusConditionTargetStatusId
        );
        BonusConditionTargetStatusMinStacks = bonusConditionTargetStatusMinStacks;
        HpRatioThresholdPercent = hpRatioThresholdPercent;
        DamageCategory = damageCategory;
        DrBypassTag = drBypassTag;
        DiceCount = diceCount;
        DiceSides = diceSides;
        DiceBonus = diceBonus;
        BonusDamageDiceCount = bonusDamageDiceCount;
        BonusDamageDiceSides = bonusDamageDiceSides;
        BonusDamageDiceBonus = bonusDamageDiceBonus;
        BonusDamageSeparateEvent = bonusDamageSeparateEvent;
        MeleeComboStackGainBonus = meleeComboStackGainBonus;
        ComboAttackBonusStatusId = SkillContentNameRules.Normalize(
            comboAttackBonusStatusId
        );
        ComboAttackBonusStackDivisor = comboAttackBonusStackDivisor;
        UpkeepResource = SkillContentNameRules.Normalize(upkeepResource);
        UpkeepIntervalTu = upkeepIntervalTu;
        UpkeepBaseCost = upkeepBaseCost;
        UpkeepEscalationIntervalTu = upkeepEscalationIntervalTu;
        UpkeepCostMultiplier = upkeepCostMultiplier;
        BreakOnHardControl = breakOnHardControl;
        TerminationStatusId = SkillContentNameRules.Normalize(terminationStatusId);
        TerminationStatusDurationTu = terminationStatusDurationTu;
        TerminationAttackRollPenalty = terminationAttackRollPenalty;
        TerminationCooldownTu = terminationCooldownTu;
        SourceBoundWeaponBonusDamageDiceCount = sourceBoundWeaponBonusDamageDiceCount;
        SourceBoundWeaponBonusDamageDiceSides = sourceBoundWeaponBonusDamageDiceSides;
        SourceBoundWeaponBonusDamageDiceBonus = sourceBoundWeaponBonusDamageDiceBonus;
        ChargeTrapImmunityMinSkillLevel = chargeTrapImmunityMinSkillLevel;
        SaveDc = saveDc;
        SaveDcLevel11 = saveDcLevel11;
        SaveDcLevel17 = saveDcLevel17;
        SaveDcBonus = saveDcBonus;
        SaveDcMode = saveDcMode;
        SaveDcSourceAbility = saveDcSourceAbility;
        SaveAbility = saveAbility;
        SavePartialOnSuccess = savePartialOnSuccess;
        SaveTag = saveTag;
        ThresholdBaseValue = thresholdBaseValue;
        ThresholdLevelAnchor = thresholdLevelAnchor;
        ThresholdLevelBonusPerDelta = thresholdLevelBonusPerDelta;
        ThresholdMaxHpRatioPercent = thresholdMaxHpRatioPercent;
        ThresholdCapMaxHpRatioPercent = thresholdCapMaxHpRatioPercent;
        SoulFractureDurationTu = soulFractureDurationTu;
        HealMultiplierPercent = healMultiplierPercent;
        ShieldGainMultiplierPercent = shieldGainMultiplierPercent;
        AppliedStatusDurationTu = appliedStatusDurationTu;
        DurationTu = durationTu;
        TickIntervalTu = tickIntervalTu;
        EffectTags = SkillDefinitionCollectionFreeze.List(effectTags);
        TriggerCondition = triggerCondition;
        Power = power;
        HealToHpPercentFloor = healToHpPercentFloor;
        HealMissingHpPercent = healMissingHpPercent;
        HealMaxHpPercent = healMaxHpPercent;
        HealWillpowerModifierCoefficient = healWillpowerModifierCoefficient;
        MovePointCapacityDelta = movePointCapacityDelta;
        CleanseAllowedStatusIds = SkillDefinitionCollectionFreeze.List(cleanseAllowedStatusIds);
        CleanseMaxStatusKinds = cleanseMaxStatusKinds;
        CleanseExactStatusIds = cleanseExactStatusIds;
        HealFatalDeadOnly = healFatalDeadOnly;
        RequiredTargetCreatureTypeTags = SkillDefinitionCollectionFreeze.List(requiredTargetCreatureTypeTags);
        SelfSaveBeforeTimelineTick = selfSaveBeforeTimelineTick;
        MaxAffectedTargets = maxAffectedTargets;
        ExcludeSource = excludeSource;
        TargetOrder = SkillContentNameRules.Normalize(targetOrder);
        RangeBonus = rangeBonus;
        ForcedMoveDistance = forcedMoveDistance;
        ForcedMoveMaxTargetBodySize = forcedMoveMaxTargetBodySize;
        GrappleMaxHeightGain = grappleMaxHeightGain;
        SourceRetreatDistance = sourceRetreatDistance;
        JumpBaseBudget = jumpBaseBudget;
        JumpStrScale = jumpStrScale;
        JumpArcRatio = jumpArcRatio;
        JumpRangeMultiplier = jumpRangeMultiplier;
        JumpMaxHeightDelta = jumpMaxHeightDelta;
        DiceSidesBase = diceSidesBase;
        DiceSidesPerConstitutionMod = diceSidesPerConstitutionMod;
        DiceSidesPerWillpowerMod = diceSidesPerWillpowerMod;
        ShieldFamily = SkillContentNameRules.Normalize(shieldFamily);
        ShieldAttributeModifierId = SkillContentNameRules.Normalize(
            shieldAttributeModifierId
        );
        ShieldAttributeModifierKind = AttributeSnapshot.ToIdKind(
            ShieldAttributeModifierId
        );
        ShieldRollPerTarget = shieldRollPerTarget;
        Payload = payload ?? EmptyCombatEffectPayloadDefinition.Instance;
        EffectCategories = SkillDefinitionCollectionFreeze.List(effectCategories);
        AllowRepeatHitsAcrossSteps = allowRepeatHitsAcrossSteps;
        TickEffectType = tickEffectType;
        LifetimePolicy = lifetimePolicy == "" ? (StringName)"timed" : lifetimePolicy;
        MoveCostDelta = moveCostDelta;
        RenderOverlayId = renderOverlayId;
        OverlayPriority = overlayPriority;
        DisplayName = displayName ?? "";
        _accuracyModifierSpec = accuracyModifierSpec?.Clone();
        DoesNotStackWithStatusId = doesNotStackWithStatusId;
        DoesNotStackWithStatusIds = SkillDefinitionCollectionFreeze.List(
            doesNotStackWithStatusIds
        );
        DamageTags = SkillDefinitionCollectionFreeze.List(damageTags);
        MitigationBypassDamageTags = SkillDefinitionCollectionFreeze.List(
            mitigationBypassDamageTags
        );
        MitigationBypassTiers = SkillDefinitionCollectionFreeze.List(
            mitigationBypassTiers
        );
        MitigationBypassRequiredTraitId = SkillContentNameRules.Normalize(
            mitigationBypassRequiredTraitId
        );
        UseWeaponPhysicalDamageTag = useWeaponPhysicalDamageTag;
        ResolveAsWeaponAttack = resolveAsWeaponAttack;
        StopOnMiss = stopOnMiss;
        StopOnTargetDown = stopOnTargetDown;
        FixedAttackCount = fixedAttackCount;
        FollowUpDamageMultiplierPercent = followUpDamageMultiplierPercent;
        FollowUpAttackRollBonusCurve = SkillDefinitionCollectionFreeze.List(
            followUpAttackRollBonusCurve
        );
        RemoveHarmful = removeHarmful;
        RemoveHarmfulFromAllies = removeHarmfulFromAllies;
        RemoveBeneficial = removeBeneficial;
        RemoveBeneficialFromEnemies = removeBeneficialFromEnemies;
        RequireDamageApplied = requireDamageApplied;
        RequiredActualHpLossDamageTag = SkillContentNameRules.Normalize(
            requiredActualHpLossDamageTag
        );
        DispelRequiredSaveTag = SkillContentNameRules.Normalize(
            dispelRequiredSaveTag
        );
        DispelRequiredStatusId = SkillContentNameRules.Normalize(dispelRequiredStatusId);
        MaxStatusRemoved = maxStatusRemoved;
        MinHpAfterDamage = minHpAfterDamage;
        DeathPreventionPriority = deathPreventionPriority;
        AttackRollPenalty = attackRollPenalty;
        AttackRollBonus = attackRollBonus;
        AttackRollAdvantage = attackRollAdvantage;
        ConsumeOnNextAttackCheck = consumeOnNextAttackCheck;
        ConsumeOnNextSave = consumeOnNextSave;
        Undispellable = undispellable;
        DispellableMagic = dispellableMagic;
        DispellableHarmfulMagic = dispellableHarmfulMagic;
        DispellableBeneficialMagic = dispellableBeneficialMagic;
        MitigationTier = mitigationTier;
        SecondaryHitDcBase = secondaryHitDcBase;
        DebuffCountThreshold = debuffCountThreshold;
        BaseHeal = baseHeal;
        HealPerLevel = healPerLevel;
        ConModBase = conModBase;
        ConModPer2Levels = conModPer2Levels;
        BodySizeCategory = bodySizeCategory;
        StackBehavior = stackBehavior == "" ? (StringName)"refresh" : stackBehavior;
        StackLimit = stackLimit;
        TriggerEvent = triggerEvent;
        TriggerStatusId = triggerStatusId;
        ConsumedStatusId = consumedStatusId;
        RequiredTargetStatusId = requiredTargetStatusId;
        RequiredTargetStatusMinStacks = requiredTargetStatusMinStacks;
        DicePerConsumedStack = dicePerConsumedStack;
        DiceSidesPerStack = diceSidesPerStack;
        ApGain = apGain;
        FreeMovePointsGain = freeMovePointsGain;
        CountsAsDebuffOverride = countsAsDebuffOverride;
        CountsAsDebuff = countsAsDebuff;
        LockCounterattack = lockCounterattack;
        LockGuard = lockGuard;
        LockDodgeBonus = lockDodgeBonus;
        IncomingAttackRollDisadvantage = incomingAttackRollDisadvantage;
        LockCrit = lockCrit;
        SkipTurn = skipTurn;
        LockFacing = lockFacing;
        ConsumeAfterNormalTurn = consumeAfterNormalTurn;
        StatusReapplicationPolicy = statusReapplicationPolicy;
        BreakOnPositiveDamage = breakOnPositiveDamage;
        OnRemovedStatusId = SkillContentNameRules.Normalize(onRemovedStatusId);
        OnRemovedStatusDurationTu = onRemovedStatusDurationTu;
        OnRemovedStatusNaturalExpireOnly = onRemovedStatusNaturalExpireOnly;
        OnRemovedStatusSaveImmunityTags = SkillDefinitionCollectionFreeze.List(
            onRemovedStatusSaveImmunityTags
        );
        OnRemovedStatusUndispellable = onRemovedStatusUndispellable;
        OnRemovedStatusConsumeAfterNormalTurn = onRemovedStatusConsumeAfterNormalTurn;
        ForcedWeaponConfusion = forcedWeaponConfusion;
        ForcedWeaponConfusionActivationDamageDiceCount =
            forcedWeaponConfusionActivationDamageDiceCount;
        ForcedWeaponConfusionActivationDamageDiceSides =
            forcedWeaponConfusionActivationDamageDiceSides;
        ForcedWeaponConfusionActivationDamageMaxTriggers =
            forcedWeaponConfusionActivationDamageMaxTriggers;
        GrantsNonlethalDefeatEligibility = grantsNonlethalDefeatEligibility;
        SourceStatusGrantOnHit = sourceStatusGrantOnHit;
        SaveBonus = saveBonus;
        ControlSaveBonus = controlSaveBonus;
        PassiveReduction = passiveReduction;
        ContentDr = contentDr;
        GuardBlock = guardBlock;
        MainSkillLockOtherDebuffCount = mainSkillLockOtherDebuffCount;
        SaveAdvantageTags = SkillDefinitionCollectionFreeze.List(
            saveAdvantageTags
        );
        SaveDisadvantageTags = SkillDefinitionCollectionFreeze.List(
            saveDisadvantageTags
        );
        SaveImmunityTags = SkillDefinitionCollectionFreeze.List(saveImmunityTags);
        EquipmentDurabilitySlotWeights = SkillDefinitionCollectionFreeze.List(
            equipmentDurabilitySlotWeights
        );
        RequiredTargetStatusSourceSelector = requiredTargetStatusSourceSelector;
        ExtraDamageSegments = SkillDefinitionCollectionFreeze.List(
            extraDamageSegments
        );
        TargetDamageMultiplierRules = SkillDefinitionCollectionFreeze.List(
            targetDamageMultiplierRules
        );
        PathStepAreaPattern =
            pathStepAreaPattern == "" ? (StringName)"diamond" : pathStepAreaPattern;
        PathStepRadius = pathStepRadius;
        PathStepLogLabel = pathStepLogLabel ?? "";
        RepeatHitStatusId = repeatHitStatusId;
        RepeatHitStatusThreshold = repeatHitStatusThreshold;
        RepeatHitStatusMinSkillLevel = repeatHitStatusMinSkillLevel;
        RepeatHitStatusPower = repeatHitStatusPower;
        RepeatHitStatusDurationTu = repeatHitStatusDurationTu;
        RepeatHitStatusLogTemplate = repeatHitStatusLogTemplate ?? "";
    }

    public StringName EffectType { get; }
    public StringName EffectTargetTeamFilter { get; }
    public StringName RequiredTargetCreatureTypeTag { get; }
    public BattleCognitionKind RequiredTargetMinCognition { get; }
    public StringName StatusId { get; }
    public StringName SaveFailureStatusId { get; }
    public IReadOnlyList<CombatWeightedStatusOutcomeDefinition> SaveFailureStatusOutcomes { get; }
    public StringName TerrainEffectId { get; }
    public StringName TerrainContactMode { get; }
    internal CombatTerrainContactMode TerrainContactModeKind =>
        CombatTerrainContactModeRules.ToMode(TerrainContactMode);
    public int TerrainEffectiveTriggerCount { get; }
    public bool TerrainRequiresGroundContact { get; }
    public bool TerrainRecheckFromInside { get; }
    public int TerrainMaxActiveInstancesPerSource { get; }
    public bool TerrainReplaceExistingFromSource { get; }
    public StringName TerrainReplaceTo { get; }
    public int HeightDelta { get; }
    public bool RequiresWeapon { get; }
    public bool AddWeaponDice { get; }
    public bool PreventRepeatTarget { get; }
    public CombatChainDamageDefinition ChainDamage { get; }
    public StringName ForcedMoveMode { get; }
    public int MinSkillLevel { get; }
    public int MaxSkillLevel { get; }
    public StringName DamageTag { get; }
    public int DamageRatioPercent { get; }
    public double PreResistanceDamageMultiplier { get; }
    public int WeaponDiceMultiplier { get; }
    public int BonusWeaponDiceMultiplier { get; }
    public StringName BonusCondition { get; }
    public StringName BonusConditionCreatureTypeTag { get; }
    public StringName BonusConditionTargetStatusId { get; }
    public int BonusConditionTargetStatusMinStacks { get; }
    public int HpRatioThresholdPercent { get; }
    public StringName DamageCategory { get; }
    public StringName DrBypassTag { get; }
    public int DiceCount { get; private set; }
    public int DiceSides { get; }
    public int DiceBonus { get; }
    public int BonusDamageDiceCount { get; }
    public int BonusDamageDiceSides { get; }
    public int BonusDamageDiceBonus { get; }
    public bool BonusDamageSeparateEvent { get; }
    public int MeleeComboStackGainBonus { get; }
    public StringName ComboAttackBonusStatusId { get; }
    public int ComboAttackBonusStackDivisor { get; }
    public StringName UpkeepResource { get; }
    public int UpkeepIntervalTu { get; }
    public int UpkeepBaseCost { get; }
    public int UpkeepEscalationIntervalTu { get; }
    public int UpkeepCostMultiplier { get; }
    public bool BreakOnHardControl { get; }
    public StringName TerminationStatusId { get; }
    public int TerminationStatusDurationTu { get; }
    public int TerminationAttackRollPenalty { get; }
    public int TerminationCooldownTu { get; }
    public int SourceBoundWeaponBonusDamageDiceCount { get; }
    public int SourceBoundWeaponBonusDamageDiceSides { get; }
    public int SourceBoundWeaponBonusDamageDiceBonus { get; }
    public int ChargeTrapImmunityMinSkillLevel { get; }
    public int SaveDc { get; private set; }
    public int SaveDcLevel11 { get; }
    public int SaveDcLevel17 { get; }
    public int GetSaveDcForCharacterLevel(int level) => level >= 17 ? SaveDcLevel17 : level >= 11 ? SaveDcLevel11 : SaveDc;
    public int SaveDcBonus { get; }
    public StringName SaveDcMode { get; }
    public StringName SaveDcSourceAbility { get; }
    public StringName SaveAbility { get; }
    public bool SavePartialOnSuccess { get; }
    public StringName SaveTag { get; }
    public int ThresholdBaseValue { get; }
    public int ThresholdLevelAnchor { get; }
    public int ThresholdLevelBonusPerDelta { get; }
    public int ThresholdMaxHpRatioPercent { get; }
    public int ThresholdCapMaxHpRatioPercent { get; }
    public int SoulFractureDurationTu { get; }
    public int HealMultiplierPercent { get; }
    public int ShieldGainMultiplierPercent { get; }
    public int AppliedStatusDurationTu { get; private set; }
    public int DurationTu { get; }
    public int TickIntervalTu { get; }
    public IReadOnlyList<StringName> EffectTags { get; }
    public StringName TriggerCondition { get; }
    public int Power { get; }
    public int HealToHpPercentFloor { get; }
    public int HealMissingHpPercent { get; }
    public int HealMaxHpPercent { get; }
    public int HealWillpowerModifierCoefficient { get; }
    public int MovePointCapacityDelta { get; }
    public IReadOnlyList<StringName> CleanseAllowedStatusIds { get; }
    public int CleanseMaxStatusKinds { get; }
    public bool CleanseExactStatusIds { get; }
    public bool HealFatalDeadOnly { get; }
    public IReadOnlyList<StringName> RequiredTargetCreatureTypeTags { get; }
    public bool SelfSaveBeforeTimelineTick { get; }
    public int MaxAffectedTargets { get; }
    public bool ExcludeSource { get; }
    public StringName TargetOrder { get; }
    public int RangeBonus { get; }
    public int ForcedMoveDistance { get; }
    public int ForcedMoveMaxTargetBodySize { get; }
    public int GrappleMaxHeightGain { get; }
    public int SourceRetreatDistance { get; }
    public int JumpBaseBudget { get; }
    public double JumpStrScale { get; }
    public double JumpArcRatio { get; }
    public int JumpRangeMultiplier { get; }
    public int JumpMaxHeightDelta { get; }
    public int DiceSidesBase { get; }
    public int DiceSidesPerConstitutionMod { get; }
    public int DiceSidesPerWillpowerMod { get; }
    public StringName ShieldFamily { get; }
    public StringName ShieldAttributeModifierId { get; }
    internal AttributeSnapshotIdKind ShieldAttributeModifierKind { get; }
    public bool ShieldRollPerTarget { get; }
    public ICombatEffectPayloadDefinition Payload { get; }
    public IReadOnlyList<StringName> EffectCategories { get; }
    public bool AllowRepeatHitsAcrossSteps { get; }
    public StringName TickEffectType { get; }
    internal BattleEffectKind TickEffectKind =>
        BattleTypedNames.ToEffectKind(TickEffectType);
    internal BattleTerrainEffectRuntimeKind TerrainTickEffectKind =>
        BattleTypedNames.ToTerrainEffectRuntimeKind(TickEffectType);
    public StringName LifetimePolicy { get; }
    internal CombatEffectLifetimePolicy LifetimePolicyKind =>
        CombatEffectContentRules.ToLifetimePolicy(LifetimePolicy);
    public int MoveCostDelta { get; }
    public StringName RenderOverlayId { get; }
    public int OverlayPriority { get; }
    public string DisplayName { get; }
    private readonly BattleAttackRollModifierSpec _accuracyModifierSpec;
    public BattleAttackRollModifierSpec AccuracyModifierSpec =>
        _accuracyModifierSpec?.Clone();
    public StringName DoesNotStackWithStatusId { get; }
    public IReadOnlyList<StringName> DoesNotStackWithStatusIds { get; }
    public IReadOnlyList<StringName> DamageTags { get; }
    public IReadOnlyList<StringName> MitigationBypassDamageTags { get; }
    public IReadOnlyList<StringName> MitigationBypassTiers { get; }
    public StringName MitigationBypassRequiredTraitId { get; }
    public bool UseWeaponPhysicalDamageTag { get; }
    public bool ResolveAsWeaponAttack { get; }
    public bool StopOnMiss { get; }
    public bool StopOnTargetDown { get; }
    public int FixedAttackCount { get; }
    public int FollowUpDamageMultiplierPercent { get; }
    public IReadOnlyList<int> FollowUpAttackRollBonusCurve { get; }
    public bool RemoveHarmful { get; }
    public bool RemoveHarmfulFromAllies { get; }
    public bool RemoveBeneficial { get; }
    public bool RemoveBeneficialFromEnemies { get; }
    public bool RequireDamageApplied { get; }
    public StringName RequiredActualHpLossDamageTag { get; }
    public StringName DispelRequiredSaveTag { get; }
    public StringName DispelRequiredStatusId { get; }
    public int MaxStatusRemoved { get; }
    public int MinHpAfterDamage { get; }
    public int DeathPreventionPriority { get; }
    public int AttackRollPenalty { get; }
    public int AttackRollBonus { get; }
    public bool AttackRollAdvantage { get; }
    public bool ConsumeOnNextAttackCheck { get; }
    public bool ConsumeOnNextSave { get; }
    public bool Undispellable { get; }
    public bool DispellableMagic { get; }
    public bool DispellableHarmfulMagic { get; }
    public bool DispellableBeneficialMagic { get; }
    public StringName MitigationTier { get; }
    public int SecondaryHitDcBase { get; }
    public int DebuffCountThreshold { get; }
    public int BaseHeal { get; }
    public int HealPerLevel { get; }
    public int ConModBase { get; }
    public int ConModPer2Levels { get; }
    public StringName BodySizeCategory { get; }
    public StringName StackBehavior { get; }
    public int StackLimit { get; }
    public StringName TriggerEvent { get; }
    public StringName TriggerStatusId { get; }
    public StringName ConsumedStatusId { get; }
    public StringName RequiredTargetStatusId { get; }
    public int RequiredTargetStatusMinStacks { get; }
    public StringName RequiredTargetStatusSourceSelector { get; }
    public int DicePerConsumedStack { get; }
    public int DiceSidesPerStack { get; }
    public int ApGain { get; }
    public int FreeMovePointsGain { get; }
    public bool CountsAsDebuffOverride { get; }
    public bool CountsAsDebuff { get; }
    public bool LockCounterattack { get; }
    public bool LockGuard { get; }
    public bool LockDodgeBonus { get; }
    public bool IncomingAttackRollDisadvantage { get; }
    public bool LockCrit { get; }
    public bool SkipTurn { get; }
    public bool LockFacing { get; }
    public bool ConsumeAfterNormalTurn { get; }
    public CombatStatusReapplicationPolicy StatusReapplicationPolicy { get; }
    public bool BreakOnPositiveDamage { get; }
    public StringName OnRemovedStatusId { get; }
    public int OnRemovedStatusDurationTu { get; }
    public bool OnRemovedStatusNaturalExpireOnly { get; }
    public IReadOnlyList<StringName> OnRemovedStatusSaveImmunityTags { get; }
    public bool OnRemovedStatusUndispellable { get; }
    public bool OnRemovedStatusConsumeAfterNormalTurn { get; }
    public bool ForcedWeaponConfusion { get; }
    public int ForcedWeaponConfusionActivationDamageDiceCount { get; }
    public int ForcedWeaponConfusionActivationDamageDiceSides { get; }
    public int ForcedWeaponConfusionActivationDamageMaxTriggers { get; }
    public bool GrantsNonlethalDefeatEligibility { get; }
    public CombatSourceStatusGrantDefinition SourceStatusGrantOnHit { get; }
    public int SaveBonus { get; }
    public int ControlSaveBonus { get; }
    public int PassiveReduction { get; }
    public int ContentDr { get; }
    public int GuardBlock { get; }
    public int MainSkillLockOtherDebuffCount { get; }
    public IReadOnlyList<StringName> SaveAdvantageTags { get; }
    public IReadOnlyList<StringName> SaveDisadvantageTags { get; }
    public IReadOnlyList<StringName> SaveImmunityTags { get; }
    public IReadOnlyList<EquipmentSlotWeightDefinition> EquipmentDurabilitySlotWeights { get; }
    public IReadOnlyList<CombatDamageSegmentDefinition> ExtraDamageSegments { get; }
    public IReadOnlyList<CombatTargetDamageMultiplierRuleDefinition> TargetDamageMultiplierRules { get; }
    public IReadOnlyList<CombatAdditionalStatusApplicationDefinition> AdditionalStatusApplications { get; }
    public StringName PathStepAreaPattern { get; }
    internal BattleAreaPattern PathStepAreaPatternKind =>
        BattleTypedNames.ToAreaPattern(PathStepAreaPattern);
    public int PathStepRadius { get; }
    public string PathStepLogLabel { get; }
    public StringName RepeatHitStatusId { get; }
    public int RepeatHitStatusThreshold { get; }
    public int RepeatHitStatusMinSkillLevel { get; }
    public int RepeatHitStatusPower { get; }
    public int RepeatHitStatusDurationTu { get; }
    public string RepeatHitStatusLogTemplate { get; }
    internal BattleEffectKind EffectKind => BattleTypedNames.ToEffectKind(EffectType);
    internal BattleDamageBonusConditionKind BonusConditionKind =>
        BattleTypedNames.ToDamageBonusConditionKind(BonusCondition);
    internal CombatEffectTriggerCondition TriggerConditionKind =>
        CombatEffectContentRules.ToTriggerCondition(TriggerCondition);
    internal CombatEffectTriggerEvent TriggerEventKind =>
        CombatEffectContentRules.ToTriggerEvent(TriggerEvent);
    internal CombatEffectTargetOrder TargetOrderKind =>
        CombatEffectContentRules.ToTargetOrder(TargetOrder);
    internal BattleForcedMoveMode ForcedMoveModeKind =>
        BattleTypedNames.ToForcedMoveMode(ForcedMoveMode);
    internal bool IsUnlockedAtSkillLevel(int skillLevel)
    {
        int normalizedLevel = System.Math.Max(skillLevel, 0);
        return normalizedLevel >= System.Math.Max(MinSkillLevel, 0)
            && (MaxSkillLevel < 0 || normalizedLevel <= MaxSkillLevel);
    }
    internal int GetFollowUpAttackRollBonus(int skillLevel)
    {
        if (FollowUpAttackRollBonusCurve == null || FollowUpAttackRollBonusCurve.Count == 0)
        {
            return 0;
        }
        int index = Math.Clamp(skillLevel, 0, FollowUpAttackRollBonusCurve.Count - 1);
        return System.Math.Max(FollowUpAttackRollBonusCurve[index], 0);
    }
    internal BattleSaveDcMode SaveDcModeKind =>
        BattleSaveContentRules.ToSaveDcMode(SaveDcMode);

    internal bool HasEffectTagTyped(StringName tag)
    {
        if (tag == "" || EffectTags == null)
        {
            return false;
        }
        foreach (StringName effectTag in EffectTags)
        {
            if (effectTag == tag)
            {
                return true;
            }
        }
        return false;
    }

    internal CombatEffectDefinition WithEffectType(StringName effectType)
    {
        return new CombatEffectDefinition(
            effectType,
            EffectTargetTeamFilter,
            StatusId,
            SaveFailureStatusId,
            TerrainEffectId,
            TerrainReplaceTo,
            HeightDelta,
            RequiresWeapon,
            AddWeaponDice,
            PreventRepeatTarget,
            ForcedMoveMode,
            MinSkillLevel,
            MaxSkillLevel,
            DamageTag,
            DamageRatioPercent,
            PreResistanceDamageMultiplier,
            BonusCondition,
            HpRatioThresholdPercent,
            DamageCategory,
            DrBypassTag,
            DiceCount,
            DiceSides,
            DiceBonus,
            BonusDamageDiceCount,
            BonusDamageDiceSides,
            BonusDamageDiceBonus,
            SaveDc,
            SaveDcMode,
            SaveDcSourceAbility,
            SaveAbility,
            SavePartialOnSuccess,
            SaveTag,
            ThresholdBaseValue,
            ThresholdLevelAnchor,
            ThresholdLevelBonusPerDelta,
            ThresholdMaxHpRatioPercent,
            ThresholdCapMaxHpRatioPercent,
            SoulFractureDurationTu,
            HealMultiplierPercent,
            ShieldGainMultiplierPercent,
            AppliedStatusDurationTu,
            DurationTu,
            TickIntervalTu,
            EffectTags,
            TriggerCondition,
            Power,
            RangeBonus,
            ForcedMoveDistance,
            JumpBaseBudget,
            JumpStrScale,
            JumpArcRatio,
            JumpRangeMultiplier,
            JumpMaxHeightDelta,
            DiceSidesBase,
            DiceSidesPerConstitutionMod,
            DiceSidesPerWillpowerMod,
            Payload,
            EffectCategories,
            AllowRepeatHitsAcrossSteps,
            TickEffectType,
            LifetimePolicy,
            MoveCostDelta,
            RenderOverlayId,
            OverlayPriority,
            DisplayName,
            AccuracyModifierSpec,
            DoesNotStackWithStatusId,
            DoesNotStackWithStatusIds,
            DamageTags,
            UseWeaponPhysicalDamageTag,
            ResolveAsWeaponAttack,
            StopOnMiss,
            StopOnTargetDown,
            RemoveHarmful,
            RemoveHarmfulFromAllies,
            RemoveBeneficial,
            RemoveBeneficialFromEnemies,
            RequireDamageApplied,
            MaxStatusRemoved,
            MinHpAfterDamage,
            DeathPreventionPriority,
            AttackRollPenalty,
            Undispellable,
            DispellableMagic,
            DispellableHarmfulMagic,
            DispellableBeneficialMagic,
            MitigationTier,
            SecondaryHitDcBase,
            DebuffCountThreshold,
            BaseHeal,
            HealPerLevel,
            ConModBase,
            ConModPer2Levels,
            BodySizeCategory,
            StackBehavior,
            StackLimit,
            TriggerEvent,
            TriggerStatusId,
            ConsumedStatusId,
            RequiredTargetStatusId,
            RequiredTargetStatusMinStacks,
            DicePerConsumedStack,
            DiceSidesPerStack,
            ApGain,
            FreeMovePointsGain,
            CountsAsDebuffOverride,
            CountsAsDebuff,
            LockCounterattack,
            LockGuard,
            LockDodgeBonus,
            LockCrit,
            SaveBonus,
            ControlSaveBonus,
            PassiveReduction,
            ContentDr,
            GuardBlock,
            MainSkillLockOtherDebuffCount,
            SaveAdvantageTags,
            SaveDisadvantageTags,
            SaveImmunityTags,
            EquipmentDurabilitySlotWeights,
            RequiredTargetStatusSourceSelector,
            BonusConditionCreatureTypeTag,
            BonusConditionTargetStatusId,
            BonusConditionTargetStatusMinStacks,
            MitigationBypassDamageTags,
            MitigationBypassTiers,
            ExtraDamageSegments,
            TargetDamageMultiplierRules,
            attackRollAdvantage: AttackRollAdvantage,
            attackRollBonus: AttackRollBonus,
            consumeOnNextAttackCheck: ConsumeOnNextAttackCheck,
            consumeOnNextSave: ConsumeOnNextSave,
            sourceBoundWeaponBonusDamageDiceCount: SourceBoundWeaponBonusDamageDiceCount,
            sourceBoundWeaponBonusDamageDiceSides: SourceBoundWeaponBonusDamageDiceSides,
            sourceBoundWeaponBonusDamageDiceBonus: SourceBoundWeaponBonusDamageDiceBonus,
            chargeTrapImmunityMinSkillLevel: ChargeTrapImmunityMinSkillLevel,
            pathStepAreaPattern: PathStepAreaPattern,
            pathStepRadius: PathStepRadius,
            pathStepLogLabel: PathStepLogLabel,
            repeatHitStatusId: RepeatHitStatusId,
            repeatHitStatusThreshold: RepeatHitStatusThreshold,
            repeatHitStatusMinSkillLevel: RepeatHitStatusMinSkillLevel,
            repeatHitStatusPower: RepeatHitStatusPower,
            repeatHitStatusDurationTu: RepeatHitStatusDurationTu,
            repeatHitStatusLogTemplate: RepeatHitStatusLogTemplate,
            fixedAttackCount: FixedAttackCount,
            weaponDiceMultiplier: WeaponDiceMultiplier,
            bonusWeaponDiceMultiplier: BonusWeaponDiceMultiplier,
            bonusDamageSeparateEvent: BonusDamageSeparateEvent,
            meleeComboStackGainBonus: MeleeComboStackGainBonus,
            comboAttackBonusStatusId: ComboAttackBonusStatusId,
            comboAttackBonusStackDivisor: ComboAttackBonusStackDivisor,
            upkeepResource: UpkeepResource,
            upkeepIntervalTu: UpkeepIntervalTu,
            upkeepBaseCost: UpkeepBaseCost,
            upkeepEscalationIntervalTu: UpkeepEscalationIntervalTu,
            upkeepCostMultiplier: UpkeepCostMultiplier,
            breakOnHardControl: BreakOnHardControl,
            terminationStatusId: TerminationStatusId,
            terminationStatusDurationTu: TerminationStatusDurationTu,
            terminationAttackRollPenalty: TerminationAttackRollPenalty,
            terminationCooldownTu: TerminationCooldownTu,
            requiredTargetCreatureTypeTag: RequiredTargetCreatureTypeTag,
            requiredTargetMinCognition:
                RequiredTargetMinCognition,
            sourceRetreatDistance: SourceRetreatDistance,
            grappleMaxHeightGain: GrappleMaxHeightGain,
            healToHpPercentFloor: HealToHpPercentFloor,
            healMissingHpPercent: HealMissingHpPercent,
            maxAffectedTargets: MaxAffectedTargets,
            excludeSource: ExcludeSource,
            targetOrder: TargetOrder,
            terrainContactMode: TerrainContactMode,
            terrainEffectiveTriggerCount: TerrainEffectiveTriggerCount,
            terrainRequiresGroundContact: TerrainRequiresGroundContact,
            terrainRecheckFromInside: TerrainRecheckFromInside,
            terrainMaxActiveInstancesPerSource: TerrainMaxActiveInstancesPerSource,
            terrainReplaceExistingFromSource: TerrainReplaceExistingFromSource,
            shieldFamily: ShieldFamily,
            shieldAttributeModifierId: ShieldAttributeModifierId,
            shieldRollPerTarget: ShieldRollPerTarget,
            followUpDamageMultiplierPercent: FollowUpDamageMultiplierPercent,
            followUpAttackRollBonusCurve: FollowUpAttackRollBonusCurve,
            forcedMoveMaxTargetBodySize: ForcedMoveMaxTargetBodySize,
            saveFailureStatusOutcomes: SaveFailureStatusOutcomes,
            chainDamage: ChainDamage,
            saveDcLevel11: SaveDcLevel11,
            saveDcLevel17: SaveDcLevel17,
            saveDcBonus: SaveDcBonus,
            skipTurn: SkipTurn,
            lockFacing: LockFacing,
            consumeAfterNormalTurn: ConsumeAfterNormalTurn,
            statusReapplicationPolicy: StatusReapplicationPolicy,
            healMaxHpPercent: HealMaxHpPercent,
            healWillpowerModifierCoefficient: HealWillpowerModifierCoefficient,
            movePointCapacityDelta: MovePointCapacityDelta,
            cleanseAllowedStatusIds: CleanseAllowedStatusIds,
            cleanseMaxStatusKinds: CleanseMaxStatusKinds,
            cleanseExactStatusIds: CleanseExactStatusIds,
            healFatalDeadOnly: HealFatalDeadOnly,
            requiredTargetCreatureTypeTags: RequiredTargetCreatureTypeTags,
            mitigationBypassRequiredTraitId: MitigationBypassRequiredTraitId,
            requiredActualHpLossDamageTag: RequiredActualHpLossDamageTag,
            dispelRequiredSaveTag: DispelRequiredSaveTag,
            dispelRequiredStatusId: DispelRequiredStatusId,
            additionalStatusApplications: AdditionalStatusApplications,
            selfSaveBeforeTimelineTick: SelfSaveBeforeTimelineTick,
            breakOnPositiveDamage: BreakOnPositiveDamage,
            onRemovedStatusId: OnRemovedStatusId,
            onRemovedStatusDurationTu: OnRemovedStatusDurationTu,
            onRemovedStatusNaturalExpireOnly: OnRemovedStatusNaturalExpireOnly,
            onRemovedStatusSaveImmunityTags: OnRemovedStatusSaveImmunityTags,
            onRemovedStatusUndispellable: OnRemovedStatusUndispellable,
            onRemovedStatusConsumeAfterNormalTurn:
                OnRemovedStatusConsumeAfterNormalTurn,
            forcedWeaponConfusion: ForcedWeaponConfusion,
            forcedWeaponConfusionActivationDamageDiceCount:
                ForcedWeaponConfusionActivationDamageDiceCount,
            forcedWeaponConfusionActivationDamageDiceSides:
                ForcedWeaponConfusionActivationDamageDiceSides,
            forcedWeaponConfusionActivationDamageMaxTriggers:
                ForcedWeaponConfusionActivationDamageMaxTriggers,
            grantsNonlethalDefeatEligibility: GrantsNonlethalDefeatEligibility,
            sourceStatusGrantOnHit: SourceStatusGrantOnHit,
            incomingAttackRollDisadvantage: IncomingAttackRollDisadvantage
        ) { DamageNature = DamageNature, CommandLockCategory = CommandLockCategory, ResourceSiphon = ResourceSiphon, SpatialFormUpgrade = SpatialFormUpgrade };
    }

    internal CombatEffectDefinition WithWeaponDiceMultiplier(int multiplier) =>
        WithPreResistanceDamageMultiplier(
            PreResistanceDamageMultiplier,
            multiplier
        );

    internal CombatEffectDefinition WithPreResistanceDamageMultiplier(
        double multiplier,
        int? weaponDiceMultiplierOverride = null
    )
    {
        return new CombatEffectDefinition(
            EffectType,
            EffectTargetTeamFilter,
            StatusId,
            SaveFailureStatusId,
            TerrainEffectId,
            TerrainReplaceTo,
            HeightDelta,
            RequiresWeapon,
            AddWeaponDice,
            PreventRepeatTarget,
            ForcedMoveMode,
            MinSkillLevel,
            MaxSkillLevel,
            DamageTag,
            DamageRatioPercent,
            multiplier,
            BonusCondition,
            HpRatioThresholdPercent,
            DamageCategory,
            DrBypassTag,
            DiceCount,
            DiceSides,
            DiceBonus,
            BonusDamageDiceCount,
            BonusDamageDiceSides,
            BonusDamageDiceBonus,
            SaveDc,
            SaveDcMode,
            SaveDcSourceAbility,
            SaveAbility,
            SavePartialOnSuccess,
            SaveTag,
            ThresholdBaseValue,
            ThresholdLevelAnchor,
            ThresholdLevelBonusPerDelta,
            ThresholdMaxHpRatioPercent,
            ThresholdCapMaxHpRatioPercent,
            SoulFractureDurationTu,
            HealMultiplierPercent,
            ShieldGainMultiplierPercent,
            AppliedStatusDurationTu,
            DurationTu,
            TickIntervalTu,
            EffectTags,
            TriggerCondition,
            Power,
            RangeBonus,
            ForcedMoveDistance,
            JumpBaseBudget,
            JumpStrScale,
            JumpArcRatio,
            JumpRangeMultiplier,
            JumpMaxHeightDelta,
            DiceSidesBase,
            DiceSidesPerConstitutionMod,
            DiceSidesPerWillpowerMod,
            Payload,
            EffectCategories,
            AllowRepeatHitsAcrossSteps,
            TickEffectType,
            LifetimePolicy,
            MoveCostDelta,
            RenderOverlayId,
            OverlayPriority,
            DisplayName,
            AccuracyModifierSpec,
            DoesNotStackWithStatusId,
            DoesNotStackWithStatusIds,
            DamageTags,
            UseWeaponPhysicalDamageTag,
            ResolveAsWeaponAttack,
            StopOnMiss,
            StopOnTargetDown,
            RemoveHarmful,
            RemoveHarmfulFromAllies,
            RemoveBeneficial,
            RemoveBeneficialFromEnemies,
            RequireDamageApplied,
            MaxStatusRemoved,
            MinHpAfterDamage,
            DeathPreventionPriority,
            AttackRollPenalty,
            Undispellable,
            DispellableMagic,
            DispellableHarmfulMagic,
            DispellableBeneficialMagic,
            MitigationTier,
            SecondaryHitDcBase,
            DebuffCountThreshold,
            BaseHeal,
            HealPerLevel,
            ConModBase,
            ConModPer2Levels,
            BodySizeCategory,
            StackBehavior,
            StackLimit,
            TriggerEvent,
            TriggerStatusId,
            ConsumedStatusId,
            RequiredTargetStatusId,
            RequiredTargetStatusMinStacks,
            DicePerConsumedStack,
            DiceSidesPerStack,
            ApGain,
            FreeMovePointsGain,
            CountsAsDebuffOverride,
            CountsAsDebuff,
            LockCounterattack,
            LockGuard,
            LockDodgeBonus,
            LockCrit,
            SaveBonus,
            ControlSaveBonus,
            PassiveReduction,
            ContentDr,
            GuardBlock,
            MainSkillLockOtherDebuffCount,
            SaveAdvantageTags,
            SaveDisadvantageTags,
            SaveImmunityTags,
            EquipmentDurabilitySlotWeights,
            RequiredTargetStatusSourceSelector,
            BonusConditionCreatureTypeTag,
            BonusConditionTargetStatusId,
            BonusConditionTargetStatusMinStacks,
            MitigationBypassDamageTags,
            MitigationBypassTiers,
            ExtraDamageSegments,
            TargetDamageMultiplierRules,
            attackRollAdvantage: AttackRollAdvantage,
            attackRollBonus: AttackRollBonus,
            consumeOnNextAttackCheck: ConsumeOnNextAttackCheck,
            consumeOnNextSave: ConsumeOnNextSave,
            sourceBoundWeaponBonusDamageDiceCount: SourceBoundWeaponBonusDamageDiceCount,
            sourceBoundWeaponBonusDamageDiceSides: SourceBoundWeaponBonusDamageDiceSides,
            sourceBoundWeaponBonusDamageDiceBonus: SourceBoundWeaponBonusDamageDiceBonus,
            chargeTrapImmunityMinSkillLevel: ChargeTrapImmunityMinSkillLevel,
            pathStepAreaPattern: PathStepAreaPattern,
            pathStepRadius: PathStepRadius,
            pathStepLogLabel: PathStepLogLabel,
            repeatHitStatusId: RepeatHitStatusId,
            repeatHitStatusThreshold: RepeatHitStatusThreshold,
            repeatHitStatusMinSkillLevel: RepeatHitStatusMinSkillLevel,
            repeatHitStatusPower: RepeatHitStatusPower,
            repeatHitStatusDurationTu: RepeatHitStatusDurationTu,
            repeatHitStatusLogTemplate: RepeatHitStatusLogTemplate,
            fixedAttackCount: FixedAttackCount,
            weaponDiceMultiplier:
                weaponDiceMultiplierOverride ?? WeaponDiceMultiplier,
            bonusWeaponDiceMultiplier: BonusWeaponDiceMultiplier,
            bonusDamageSeparateEvent: BonusDamageSeparateEvent,
            meleeComboStackGainBonus: MeleeComboStackGainBonus,
            comboAttackBonusStatusId: ComboAttackBonusStatusId,
            comboAttackBonusStackDivisor: ComboAttackBonusStackDivisor,
            upkeepResource: UpkeepResource,
            upkeepIntervalTu: UpkeepIntervalTu,
            upkeepBaseCost: UpkeepBaseCost,
            upkeepEscalationIntervalTu: UpkeepEscalationIntervalTu,
            upkeepCostMultiplier: UpkeepCostMultiplier,
            breakOnHardControl: BreakOnHardControl,
            terminationStatusId: TerminationStatusId,
            terminationStatusDurationTu: TerminationStatusDurationTu,
            terminationAttackRollPenalty: TerminationAttackRollPenalty,
            terminationCooldownTu: TerminationCooldownTu,
            requiredTargetCreatureTypeTag: RequiredTargetCreatureTypeTag,
            requiredTargetMinCognition:
                RequiredTargetMinCognition,
            sourceRetreatDistance: SourceRetreatDistance,
            grappleMaxHeightGain: GrappleMaxHeightGain,
            healToHpPercentFloor: HealToHpPercentFloor,
            healMissingHpPercent: HealMissingHpPercent,
            maxAffectedTargets: MaxAffectedTargets,
            excludeSource: ExcludeSource,
            targetOrder: TargetOrder,
            terrainContactMode: TerrainContactMode,
            terrainEffectiveTriggerCount: TerrainEffectiveTriggerCount,
            terrainRequiresGroundContact: TerrainRequiresGroundContact,
            terrainRecheckFromInside: TerrainRecheckFromInside,
            terrainMaxActiveInstancesPerSource: TerrainMaxActiveInstancesPerSource,
            terrainReplaceExistingFromSource: TerrainReplaceExistingFromSource,
            shieldFamily: ShieldFamily,
            shieldAttributeModifierId: ShieldAttributeModifierId,
            shieldRollPerTarget: ShieldRollPerTarget,
            followUpDamageMultiplierPercent: FollowUpDamageMultiplierPercent,
            followUpAttackRollBonusCurve: FollowUpAttackRollBonusCurve,
            forcedMoveMaxTargetBodySize: ForcedMoveMaxTargetBodySize,
            saveFailureStatusOutcomes: SaveFailureStatusOutcomes,
            chainDamage: ChainDamage,
            saveDcLevel11: SaveDcLevel11,
            saveDcLevel17: SaveDcLevel17,
            saveDcBonus: SaveDcBonus,
            skipTurn: SkipTurn,
            lockFacing: LockFacing,
            consumeAfterNormalTurn: ConsumeAfterNormalTurn,
            statusReapplicationPolicy: StatusReapplicationPolicy,
            healMaxHpPercent: HealMaxHpPercent,
            healWillpowerModifierCoefficient: HealWillpowerModifierCoefficient,
            movePointCapacityDelta: MovePointCapacityDelta,
            cleanseAllowedStatusIds: CleanseAllowedStatusIds,
            cleanseMaxStatusKinds: CleanseMaxStatusKinds,
            cleanseExactStatusIds: CleanseExactStatusIds,
            healFatalDeadOnly: HealFatalDeadOnly,
            requiredTargetCreatureTypeTags: RequiredTargetCreatureTypeTags,
            mitigationBypassRequiredTraitId: MitigationBypassRequiredTraitId,
            requiredActualHpLossDamageTag: RequiredActualHpLossDamageTag,
            dispelRequiredSaveTag: DispelRequiredSaveTag,
            dispelRequiredStatusId: DispelRequiredStatusId,
            additionalStatusApplications: AdditionalStatusApplications,
            selfSaveBeforeTimelineTick: SelfSaveBeforeTimelineTick,
            breakOnPositiveDamage: BreakOnPositiveDamage,
            onRemovedStatusId: OnRemovedStatusId,
            onRemovedStatusDurationTu: OnRemovedStatusDurationTu,
            onRemovedStatusNaturalExpireOnly: OnRemovedStatusNaturalExpireOnly,
            onRemovedStatusSaveImmunityTags: OnRemovedStatusSaveImmunityTags,
            onRemovedStatusUndispellable: OnRemovedStatusUndispellable,
            onRemovedStatusConsumeAfterNormalTurn:
                OnRemovedStatusConsumeAfterNormalTurn,
            forcedWeaponConfusion: ForcedWeaponConfusion,
            forcedWeaponConfusionActivationDamageDiceCount:
                ForcedWeaponConfusionActivationDamageDiceCount,
            forcedWeaponConfusionActivationDamageDiceSides:
                ForcedWeaponConfusionActivationDamageDiceSides,
            forcedWeaponConfusionActivationDamageMaxTriggers:
                ForcedWeaponConfusionActivationDamageMaxTriggers,
            grantsNonlethalDefeatEligibility: GrantsNonlethalDefeatEligibility,
            sourceStatusGrantOnHit: SourceStatusGrantOnHit,
            incomingAttackRollDisadvantage: IncomingAttackRollDisadvantage
        ) { DamageNature = DamageNature, CommandLockCategory = CommandLockCategory, ResourceSiphon = ResourceSiphon, SpatialFormUpgrade = SpatialFormUpgrade };
    }

#if !CONTENT_JSON_OFFLINE
    internal static CombatEffectDefinition FromDiagnosticFixture(
        CombatEffectDef source,
        string path,
        bool includeSaveFailureStatusOutcomes = true
    )
    {
        if (source == null)
            return null;
        _ = includeSaveFailureStatusOutcomes;
        string sourceLabel = string.IsNullOrWhiteSpace(path)
            ? "<CombatEffectDef>"
            : path;
        var context = new JsonContentEntryContext(
            SkillContentJsonAuthoringDomain.DomainId,
            "skill_definition_diagnostic_fixture",
            sourceLabel,
            "/entries/0"
        );
        ContentImportStageResult<CombatEffectImportModel> adapted =
            SkillDiagnosticFixtureProjection.TryProjectEffect(
                context,
                source,
                "skill_definition_diagnostic_fixture"
            );
        if (adapted.HasValue)
            return SkillDefinitionProjector.ProjectEffect(adapted.Value);
        throw BuildAdaptationFailure(sourceLabel, adapted.Diagnostics);
    }
#endif

    private static InvalidDataException BuildAdaptationFailure(
        string sourceLabel,
        IReadOnlyList<ContentJsonDiagnostic> diagnostics
    )
    {
        var details = new List<string>(diagnostics.Count);
        foreach (ContentJsonDiagnostic diagnostic in diagnostics)
        {
            details.Add(
                $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"
            );
        }
        return new InvalidDataException(
            $"Combat effect diagnostic fixture '{sourceLabel}' cannot enter the canonical import model: "
                + string.Join(" | ", details)
        );
    }


}
