using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleProfessionFeatureState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "profession_features";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.ProfessionFeatureState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        DefenseNextEligibleTu = 0;
        DeathSequence = 0;
        UsedRecoveryFeatureIds.Clear();
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal IReadOnlyList<ActiveProfessionFeature> Features { get; private set; } = Array.Empty<ActiveProfessionFeature>();
    internal IReadOnlyDictionary<StringName, StringName> CoreAssignments { get; private set; } =
        new Dictionary<StringName, StringName>();
    internal int DefenseNextEligibleTu { get; set; }
    internal long DeathSequence { get; set; }
    internal HashSet<StringName> UsedRecoveryFeatureIds { get; } = new();

    internal void ReplaceProjection(IEnumerable<ActiveProfessionFeature> features,
        IReadOnlyDictionary<StringName, StringName> assignments)
    {
        Features = Array.AsReadOnly((features ?? Array.Empty<ActiveProfessionFeature>()).ToArray());
        CoreAssignments = new System.Collections.ObjectModel.ReadOnlyDictionary<StringName, StringName>(
            assignments?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? new());
    }

    internal BattleProfessionFeatureState Clone()
    {
        var result = new BattleProfessionFeatureState
        {
            DefenseNextEligibleTu = DefenseNextEligibleTu,
            DeathSequence = DeathSequence,
        };
        result.ReplaceProjection(Features, CoreAssignments);
        result.UsedRecoveryFeatureIds.UnionWith(UsedRecoveryFeatureIds);
        return result;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    {
        ["features"] = Features.Select(FeatureToPlain).Cast<object>().ToList(),
        ["core_assignments"] = CoreAssignments.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal)
            .ToDictionary(pair => pair.Key.ToString(), pair => (object)pair.Value.ToString(), StringComparer.Ordinal),
        ["defense_next_eligible_tu"] = DefenseNextEligibleTu,
        ["death_sequence"] = DeathSequence,
        ["used_recovery_feature_ids"] = UsedRecoveryFeatureIds.OrderBy(id => id.ToString(), StringComparer.Ordinal)
            .Select(id => (object)id.ToString()).ToList(),
    };

    private static IReadOnlyDictionary<string, object> FeatureToPlain(ActiveProfessionFeature feature) =>
        new Dictionary<string, object>
        {
            ["source_profession_id"] = feature.SourceProfessionId.ToString(),
            ["feature_id"] = feature.FeatureId.ToString(),
            ["display_name"] = feature.DisplayName,
            ["description"] = feature.Description,
            ["rank"] = feature.Rank,
            ["effect"] = EffectToPlain(feature.Effect),
        };

    private static IReadOnlyDictionary<string, object> EffectToPlain(ProfessionFeatureEffect effect) => effect switch
    {
        ProfessionAttributeBonusEffect value => new Dictionary<string, object>
            { ["kind"] = "attributes", ["hp"] = value.HpMax, ["stamina"] = value.StaminaMax },
        ProfessionPhysicalReductionEffect value => new Dictionary<string, object>
            { ["kind"] = "physical_reduction", ["amount"] = value.Amount, ["interval_tu"] = value.IntervalTu },
        ProfessionStaminaDiscountEffect value => new Dictionary<string, object>
            { ["kind"] = "stamina_discount", ["percent"] = value.Percent, ["required_skill_tag"] = value.RequiredSkillTag.ToString() },
        ProfessionSaveBonusEffect value => new Dictionary<string, object>
            { ["kind"] = "save_bonus", ["bonus"] = value.Bonus, ["save_tags"] = value.SaveTags.Select(tag => (object)tag.ToString()).ToList() },
        ProfessionLowHealthRecoveryEffect value => new Dictionary<string, object>
            { ["kind"] = "low_health_recovery", ["threshold_percent"] = value.ThresholdPercent,
                ["hp"] = value.Hp, ["stamina"] = value.Stamina },
        _ => throw new InvalidOperationException("Unknown profession feature effect."),
    };
}

public partial class BattleUnitState
{
    internal BattleProfessionFeatureState ProfessionFeatureState { get; set; } = new();
    internal IReadOnlyList<ActiveProfessionFeature> ProfessionFeatures => ProfessionFeatureState.Features;
    internal IReadOnlyDictionary<StringName, StringName> ProfessionCoreAssignments => ProfessionFeatureState.CoreAssignments;
    internal int ProfessionDefenseNextEligibleTu
    {
        get => ProfessionFeatureState.DefenseNextEligibleTu;
        set => ProfessionFeatureState.DefenseNextEligibleTu = value;
    }
    internal long ProfessionDeathSequence
    {
        get => ProfessionFeatureState.DeathSequence;
        set => ProfessionFeatureState.DeathSequence = value;
    }
    internal HashSet<StringName> UsedProfessionRecoveryFeatureIds => ProfessionFeatureState.UsedRecoveryFeatureIds;

    internal void SetProfessionFeaturesTyped(IEnumerable<ActiveProfessionFeature> features) =>
        ProfessionFeatureState.ReplaceProjection(features, ProfessionCoreAssignments);

    internal void SetProfessionFeaturesTyped(IEnumerable<ActiveProfessionFeature> features, UnitProgress progress)
    {
        var assignments = new Dictionary<StringName, StringName>();
        if (progress != null)
            foreach (StringName professionId in progress.GetSortedProfessionIdsTyped())
            {
                UnitProfessionProgress profession = progress.GetProfessionProgress(professionId);
                if (profession == null || !profession.is_active || profession.is_hidden) continue;
                foreach (StringName skillId in profession.core_skill_ids)
                    if (progress.GetSkillProgress(skillId) is { is_learned: true, is_core: true })
                        assignments[skillId] = professionId;
            }
        ProfessionFeatureState.ReplaceProjection(features, assignments);
    }
}
