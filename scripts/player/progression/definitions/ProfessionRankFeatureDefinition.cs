using System;
using System.Collections.Generic;
using Godot;

public abstract record ProfessionFeatureEffect;
public sealed record ProfessionAttributeBonusEffect(int HpMax, int StaminaMax) : ProfessionFeatureEffect;
public sealed record ProfessionPhysicalReductionEffect(int Amount, int IntervalTu) : ProfessionFeatureEffect;
public sealed record ProfessionStaminaDiscountEffect(int Percent, StringName RequiredSkillTag) : ProfessionFeatureEffect;
public sealed record ProfessionLowHealthRecoveryEffect(int ThresholdPercent, int Hp, int Stamina) : ProfessionFeatureEffect;
public sealed record ProfessionSaveBonusEffect : ProfessionFeatureEffect
{
    public ProfessionSaveBonusEffect(IReadOnlyList<StringName> saveTags, int bonus)
    {
        SaveTags = ProgressionDefinitionProjection.FreezeValues(saveTags, "ProfessionSaveBonusEffect.SaveTags");
        Bonus = bonus;
    }
    public IReadOnlyList<StringName> SaveTags { get; }
    public int Bonus { get; }
}

public sealed record ActiveProfessionFeature(
    StringName SourceProfessionId, StringName FeatureId, string DisplayName,
    string Description, int Rank, ProfessionFeatureEffect Effect);

public sealed record ProfessionAttributeGrowthSegment(int FromRank, int ToRank, int HpPerRank, int StaminaPerRank);
public sealed record ProfessionFeatureTier(int MinRank, ProfessionFeatureEffect Effect);

public sealed class ProfessionRankFeatureDefinition
{
    public ProfessionRankFeatureDefinition(StringName featureId, string displayName, string description,
        IReadOnlyList<ProfessionAttributeGrowthSegment> attributeGrowth,
        IReadOnlyList<ProfessionFeatureTier> tiers)
    {
        FeatureId = featureId;
        DisplayName = displayName;
        Description = description;
        AttributeGrowth = ProgressionDefinitionProjection.FreezeValues(attributeGrowth, "ProfessionRankFeatureDefinition.AttributeGrowth");
        Tiers = ProgressionDefinitionProjection.FreezeValues(tiers, "ProfessionRankFeatureDefinition.Tiers");
    }
    public StringName FeatureId { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public IReadOnlyList<ProfessionAttributeGrowthSegment> AttributeGrowth { get; }
    public IReadOnlyList<ProfessionFeatureTier> Tiers { get; }

    public ProfessionFeatureEffect Resolve(int rank)
    {
        if (rank <= 0) return null;
        if (AttributeGrowth.Count > 0)
        {
            int hp = 0, stamina = 0;
            foreach (var segment in AttributeGrowth)
            {
                int count = Math.Max(0, Math.Min(rank, segment.ToRank) - segment.FromRank + 1);
                hp = checked(hp + checked(count * segment.HpPerRank));
                stamina = checked(stamina + checked(count * segment.StaminaPerRank));
            }
            return new ProfessionAttributeBonusEffect(hp, stamina);
        }
        ProfessionFeatureEffect result = null;
        foreach (var tier in Tiers)
            if (rank >= tier.MinRank) result = tier.Effect;
        return result;
    }
}
