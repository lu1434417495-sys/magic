#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

internal static class ProfessionRankFeatureValidation
{
    internal static IReadOnlyList<ContentJsonDiagnostic> Validate(JsonContentEntryContext context,
        IReadOnlyList<ProfessionRankFeatureJsonDto> features, int maxRank)
    {
        var errors = new List<ContentJsonDiagnostic>();
        void Invalid(string message, string path) => errors.Add(new ContentJsonDiagnostic(
            "profession.rank_feature.invalid", message, context.SourceLabel, context.JsonPointer + path));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < features.Count; i++)
        {
            var feature = features[i];
            string path = $"/rank_features/{i}";
            if (string.IsNullOrWhiteSpace(feature.FeatureId) || !ids.Add(feature.FeatureId)
                || string.IsNullOrWhiteSpace(feature.DisplayName) || string.IsNullOrWhiteSpace(feature.Description))
                Invalid("Feature requires a unique nonempty ID, display name and description.", path);
            int kinds = (feature.AttributeGrowth.Count > 0 ? 1 : 0)
                + (feature.PhysicalReduction.Count > 0 ? 1 : 0) + (feature.StaminaDiscount.Count > 0 ? 1 : 0)
                + (feature.SaveBonus.Count > 0 ? 1 : 0) + (feature.LowHealthRecovery.Count > 0 ? 1 : 0);
            if (kinds != 1) Invalid("Feature must configure exactly one effect family.", path);
            if (maxRank > 20) Invalid("Rank features support profession ranks 1 through 20.", path);
            int nextRank = 1;
            long hpTotal = 0, staminaTotal = 0;
            foreach (var segment in feature.AttributeGrowth)
            {
                if (segment.FromRank != nextRank || segment.ToRank < segment.FromRank || segment.ToRank > maxRank
                    || segment.HpPerRank < 0 || segment.StaminaPerRank < 0)
                    Invalid("Attribute growth must be contiguous, ordered, nonnegative and within max_rank.", path + "/attribute_growth");
                // Validate each contribution before adding it, so even hostile segment bounds
                // cannot overflow the validator's accumulator.
                long count = (long)segment.ToRank - segment.FromRank + 1;
                if (count > 0 && segment.HpPerRank >= 0 && segment.StaminaPerRank >= 0)
                {
                    long hp = count * segment.HpPerRank;
                    long stamina = count * segment.StaminaPerRank;
                    if (hp > int.MaxValue - hpTotal || stamina > int.MaxValue - staminaTotal)
                        Invalid("Cumulative attribute growth must fit a nonnegative Int32.", path + "/attribute_growth");
                    else
                    {
                        hpTotal += hp;
                        staminaTotal += stamina;
                    }
                }
                nextRank = segment.ToRank + 1;
            }
            if (feature.AttributeGrowth.Count > 0 && nextRank != maxRank + 1)
                Invalid("Attribute growth must cover all profession ranks.", path + "/attribute_growth");
            CheckRanks(feature.PhysicalReduction.Select(x => x.MinRank), path + "/physical_reduction");
            CheckRanks(feature.StaminaDiscount.Select(x => x.MinRank), path + "/stamina_discount");
            CheckRanks(feature.SaveBonus.Select(x => x.MinRank), path + "/save_bonus");
            CheckRanks(feature.LowHealthRecovery.Select(x => x.MinRank), path + "/low_health_recovery");
            foreach (var tier in feature.PhysicalReduction)
                if (tier.Amount <= 0 || tier.IntervalTu <= 0)
                    Invalid("Physical reduction amount and TU interval must be positive.", path + "/physical_reduction");
            foreach (var tier in feature.StaminaDiscount)
                if (tier.Percent <= 0 || tier.Percent > 100 || string.IsNullOrWhiteSpace(tier.RequiredSkillTag))
                    Invalid("Stamina discount requires a skill tag and percent in 1..100.", path + "/stamina_discount");
            foreach (var tier in feature.SaveBonus)
                if (tier.Bonus <= 0 || tier.SaveTags.Count == 0
                    || tier.SaveTags.Distinct(StringComparer.Ordinal).Count() != tier.SaveTags.Count
                    || tier.SaveTags.Any(tag => !BattleSaveContentRules.IsValidSaveTag(tag)))
                    Invalid("Save bonus requires positive bonus and unique formal save tags.", path + "/save_bonus");
            foreach (var tier in feature.LowHealthRecovery)
                if (tier.ThresholdPercent <= 0 || tier.ThresholdPercent > 100 || tier.Hp < 0 || tier.Stamina < 0
                    || (tier.Hp == 0 && tier.Stamina == 0))
                    Invalid("Low health recovery requires threshold in 1..100 and positive resource recovery.", path + "/low_health_recovery");
        }
        return errors;

        void CheckRanks(IEnumerable<int> ranks, string path)
        {
            int previous = 0;
            foreach (int rank in ranks)
            {
                if (rank <= previous || rank > maxRank) Invalid("Tiers must have strictly increasing ranks within 1..max_rank.", path);
                previous = rank;
            }
        }
    }
}
