using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Godot;

public sealed class TraitDefinition
{
    public TraitDefinition(
        StringName traitId,
        string displayName,
        string description,
        IReadOnlyList<StringName> categories,
        IReadOnlyList<StringName> allowedSourceKinds,
        StringName effectType,
        StringName triggerType,
        StringName stackPolicy,
        StringName chargeScope,
        StringName chargeResetTiming,
        StringName highestRollCompareKey,
        int visionRange,
        int proficiencyChoiceCount,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers,
        IReadOnlyList<StringName> saveAdvantageTags,
        IReadOnlyList<StringName> saveDisadvantageTags,
        IReadOnlyList<StringName> saveImmunityTags,
        IReadOnlyList<TraitDamageResistanceEntryDefinition> damageResistanceEntries,
        IReadOnlyList<TraitSaveBonusEntryDefinition> saveBonusEntries,
        IReadOnlyList<TraitSaveTagBonusEntryDefinition> saveTagBonusEntries,
        IReadOnlyList<TraitPassiveStatusEffectDefinition> passiveStatusEffects,
        IReadOnlyList<TraitRollValueSchemaEntryDefinition> rollValueSchema,
        int masteryGainMultiplier = 1,
        int forcedMoveDistanceReduction = 0,
        int equippedBodyArmorAcBonus = 0,
        int jumpDistanceBonus = 0,
        int jumpArcHeightBonus = 0,
        int fallDamageLayerReduction = 0,
        int knockbackDistanceBonus = 0,
        int nearbyAllyMeleeAttackBonus = 0,
        int directionalAcPenaltyReduction = 0,
        bool ambushQualificationImmunity = false,
        IReadOnlyList<StringName> grantedMovementTags = null
    )
    {
        TraitId = traitId;
        DisplayName = ProgressionDefinitionProjection.RequireString(
            displayName,
            "TraitDefinition.DisplayName"
        );
        Description = ProgressionDefinitionProjection.RequireString(
            description,
            "TraitDefinition.Description"
        );
        Categories = ProgressionDefinitionProjection.FreezeValues(
            categories,
            "TraitDefinition.Categories"
        );
        AllowedSourceKinds = ProgressionDefinitionProjection.FreezeValues(
            allowedSourceKinds,
            "TraitDefinition.AllowedSourceKinds"
        );
        EffectType = effectType;
        TriggerType = triggerType;
        StackPolicy = stackPolicy;
        ChargeScope = chargeScope;
        ChargeResetTiming = chargeResetTiming;
        ConfiguredHighestRollCompareKey = highestRollCompareKey;
        VisionRange = visionRange;
        ProficiencyChoiceCount = proficiencyChoiceCount;
        MasteryGainMultiplier = masteryGainMultiplier;
        ForcedMoveDistanceReduction = forcedMoveDistanceReduction;
        EquippedBodyArmorAcBonus = equippedBodyArmorAcBonus;
        JumpDistanceBonus = jumpDistanceBonus;
        JumpArcHeightBonus = jumpArcHeightBonus;
        FallDamageLayerReduction = fallDamageLayerReduction;
        KnockbackDistanceBonus = knockbackDistanceBonus;
        NearbyAllyMeleeAttackBonus = nearbyAllyMeleeAttackBonus;
        DirectionalAcPenaltyReduction = directionalAcPenaltyReduction;
        AmbushQualificationImmunity = ambushQualificationImmunity;
        GrantedMovementTags = ProgressionDefinitionProjection.FreezeValues(
            grantedMovementTags ?? Array.Empty<StringName>(),
            "TraitDefinition.GrantedMovementTags"
        );
        AttributeModifiers = ProgressionDefinitionProjection.FreezeValues(
            attributeModifiers,
            "TraitDefinition.AttributeModifiers"
        );
        SaveAdvantageTags = ProgressionDefinitionProjection.FreezeValues(
            saveAdvantageTags,
            "TraitDefinition.SaveAdvantageTags"
        );
        SaveDisadvantageTags = ProgressionDefinitionProjection.FreezeValues(
            saveDisadvantageTags,
            "TraitDefinition.SaveDisadvantageTags"
        );
        SaveImmunityTags = ProgressionDefinitionProjection.FreezeValues(
            saveImmunityTags,
            "TraitDefinition.SaveImmunityTags"
        );
        DamageResistanceEntries = ProgressionDefinitionProjection.FreezeValues(
            damageResistanceEntries,
            "TraitDefinition.DamageResistanceEntries"
        );
        SaveBonusEntries = ProgressionDefinitionProjection.FreezeValues(
            saveBonusEntries,
            "TraitDefinition.SaveBonusEntries"
        );
        SaveTagBonusEntries = ProgressionDefinitionProjection.FreezeValues(
            saveTagBonusEntries,
            "TraitDefinition.SaveTagBonusEntries"
        );
        PassiveStatusEffects = ProgressionDefinitionProjection.FreezeValues(
            passiveStatusEffects,
            "TraitDefinition.PassiveStatusEffects"
        );
        RollValueSchema = ProgressionDefinitionProjection.FreezeValues(
            rollValueSchema,
            "TraitDefinition.RollValueSchema"
        );
    }

    public StringName TraitId { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public IReadOnlyList<StringName> Categories { get; }
    public IReadOnlyList<StringName> AllowedSourceKinds { get; }
    public StringName EffectType { get; }
    public StringName TriggerType { get; }
    public StringName StackPolicy { get; }
    public StringName ChargeScope { get; }
    public StringName ChargeResetTiming { get; }

    /// <summary>
    /// The value authored in <c>highest_roll_compare_key</c> before projection defaults apply.
    /// </summary>
    public StringName ConfiguredHighestRollCompareKey { get; }

    public StringName HighestRollCompareKey
    {
        get
        {
            if (ConfiguredHighestRollCompareKey != "")
                return ConfiguredHighestRollCompareKey;

            foreach (TraitRollValueSchemaEntryDefinition entry in RollValueSchema)
            {
                if (entry.ValueTypeKind == TraitRollValueType.Int && entry.Key != "")
                    return entry.Key;
            }

            return "";
        }
    }

    public int VisionRange { get; }
    public int ProficiencyChoiceCount { get; }
    public int MasteryGainMultiplier { get; }
    public int ForcedMoveDistanceReduction { get; }
    public int EquippedBodyArmorAcBonus { get; }
    public int JumpDistanceBonus { get; }
    public int JumpArcHeightBonus { get; }
    public int FallDamageLayerReduction { get; }
    public int KnockbackDistanceBonus { get; }
    public int NearbyAllyMeleeAttackBonus { get; }
    public int DirectionalAcPenaltyReduction { get; }
    public bool AmbushQualificationImmunity { get; }
    public IReadOnlyList<StringName> GrantedMovementTags { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
    public IReadOnlyList<StringName> SaveAdvantageTags { get; }
    public IReadOnlyList<StringName> SaveDisadvantageTags { get; }
    public IReadOnlyList<StringName> SaveImmunityTags { get; }
    public IReadOnlyList<TraitDamageResistanceEntryDefinition> DamageResistanceEntries { get; }
    public IReadOnlyList<TraitSaveBonusEntryDefinition> SaveBonusEntries { get; }
    public IReadOnlyList<TraitSaveTagBonusEntryDefinition> SaveTagBonusEntries { get; }
    public IReadOnlyList<TraitPassiveStatusEffectDefinition> PassiveStatusEffects { get; }
    public IReadOnlyList<TraitRollValueSchemaEntryDefinition> RollValueSchema { get; }

    internal TraitEffectKind EffectKind => TraitContentRules.ToEffectKind(EffectType);
    internal TraitTriggerKind TriggerKind => TraitTriggerContentRules.ToTriggerKind(TriggerType);
    internal TraitStackPolicyKind StackPolicyKind =>
        TraitContentRules.ToStackPolicyKind(StackPolicy);
    internal TraitChargeScopeKind ChargeScopeKind =>
        TraitContentRules.ToChargeScopeKind(ChargeScope);
    internal TraitChargeResetTimingKind ChargeResetTimingKind =>
        TraitContentRules.ToChargeResetTimingKind(ChargeResetTiming);

    internal StringName GetHighestRollCompareKey() => HighestRollCompareKey;

    internal bool IsSourceKindAllowed(TraitSourceKind sourceKind)
    {
        if (sourceKind == TraitSourceKind.Unknown)
            return false;

        StringName expectedSource = TraitContentRules.ToStringName(sourceKind);
        foreach (StringName allowedSource in AllowedSourceKinds)
        {
            if (allowedSource == expectedSource)
                return true;
        }

        return false;
    }

}

internal static class ProgressionDefinitionProjection
{
    internal static IReadOnlyList<T> FreezeValues<T>(
        IEnumerable<T> values,
        string path
    )
    {
        if (values == null)
            throw Invalid(path, "collection is null");

        var result = new List<T>();
        int index = 0;
        foreach (T value in values)
        {
            if (value is null)
                throw Invalid(path + $"[{index}]", "value is null");
            result.Add(value);
            index++;
        }

        return new ReadOnlyCollection<T>(result);
    }

    internal static IReadOnlyList<T> CopyBorrowedValues<T>(
        IEnumerable<T> values,
        string path
    )
    {
        if (values == null)
            throw Invalid(path, "collection is null");
        return FreezeValues(values, path);
    }

    internal static IReadOnlyList<TDefinition> ProjectBorrowedValues<TSource, TDefinition>(
        IEnumerable<TSource> values,
        string path,
        Func<TSource, string, TDefinition> projector
    )
        where TSource : class
        where TDefinition : class
    {
        if (values == null)
            throw Invalid(path, "collection is null");
        ArgumentNullException.ThrowIfNull(projector);

        var result = new List<TDefinition>();
        int index = 0;
        foreach (TSource value in values)
        {
            string childPath = $"{path}[{index}]";
            if (value == null)
                throw Invalid(childPath, "resource is null");

            TDefinition definition = projector(value, childPath);
            if (definition == null)
                throw Invalid(childPath, "projector returned null");
            result.Add(definition);
            index++;
        }

        return new ReadOnlyCollection<TDefinition>(result);
    }

    internal static void RequireKnown(bool isKnown, string path, StringName value)
    {
        if (!isKnown)
            throw Invalid(path, $"unsupported value '{value}'");
    }

    internal static string RequireString(string value, string path) =>
        value ?? throw Invalid(path, "string is null");

    internal static string PathId(StringName value) => value == "" ? "<missing>" : value.ToString();

    internal static InvalidDataException Invalid(string path, string message) =>
        new($"Invalid authored content at '{path}': {message}.");
}
