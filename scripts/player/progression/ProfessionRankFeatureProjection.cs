using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class ProfessionRankFeatureProjection
{
    internal static ProfessionRankFeatureDefinition Project(ProfessionRankFeatureJsonDto value)
    {
        var tiers = new List<ProfessionFeatureTier>();
        foreach (var tier in value.PhysicalReduction)
            tiers.Add(new(tier.MinRank, new ProfessionPhysicalReductionEffect(tier.Amount, tier.IntervalTu)));
        foreach (var tier in value.StaminaDiscount)
            tiers.Add(new(tier.MinRank, new ProfessionStaminaDiscountEffect(tier.Percent, new StringName(tier.RequiredSkillTag))));
        foreach (var tier in value.SaveBonus)
            tiers.Add(new(tier.MinRank, new ProfessionSaveBonusEffect(tier.SaveTags.Select(x => new StringName(x)).ToArray(), tier.Bonus)));
        foreach (var tier in value.LowHealthRecovery)
            tiers.Add(new(tier.MinRank, new ProfessionLowHealthRecoveryEffect(tier.ThresholdPercent, tier.Hp, tier.Stamina)));
        return new ProfessionRankFeatureDefinition(new StringName(value.FeatureId), value.DisplayName,
            value.Description, value.AttributeGrowth.Select(x => new ProfessionAttributeGrowthSegment(
                x.FromRank, x.ToRank, x.HpPerRank, x.StaminaPerRank)).ToArray(), tiers);
    }
}
