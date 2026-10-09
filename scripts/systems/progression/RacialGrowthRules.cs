using System;
using System.IO;
using Godot;

/// <summary>Identity profile selection and read-only maturity projection. Age never grants points here.</summary>
public static class RacialGrowthRules
{
    public static AgeProfileDefinition ResolveAgeProfile(
        ProgressionIdentityCatalogData catalog, StringName raceId, StringName subraceId)
    {
        if (catalog == null || !catalog.RaceDefs.TryGetValue(raceId, out var race))
            return null;
        StringName profileId = race.AgeProfileId;
        if (catalog.SubraceDefs.TryGetValue(subraceId, out var subrace)
            && subrace.ParentRaceId == raceId && subrace.AgeProfileIdOverride != "")
            profileId = subrace.AgeProfileIdOverride;
        return catalog.AgeProfileDefs.TryGetValue(profileId, out var profile)
            && profile.RaceId == raceId ? profile : null;
    }

    public static RacialGrowthProfileDefinition ResolveGrowthProfile(
        ProgressionIdentityCatalogData catalog, StringName raceId, StringName subraceId)
    {
        if (catalog == null || !catalog.RaceDefs.TryGetValue(raceId, out var race))
            return null;
        StringName profileId = race.RacialGrowthProfileId;
        if (catalog.SubraceDefs.TryGetValue(subraceId, out var subrace)
            && subrace.ParentRaceId == raceId && subrace.RacialGrowthProfileIdOverride != "")
            profileId = subrace.RacialGrowthProfileIdOverride;
        return profileId != "" && catalog.RacialGrowthProfileDefs.TryGetValue(profileId, out var profile)
            && profile.RaceId == raceId ? profile : null;
    }

    public static RacialGrowthStageDefinition ResolveStage(RacialGrowthProfileDefinition profile, int points)
    {
        if (profile == null)
            return null;
        if (points < 0 || points > profile.Cap)
            throw new ArgumentOutOfRangeException(nameof(points), points, "Growth points must be within the profile cap.");
        RacialGrowthStageDefinition result = null;
        foreach (var stage in profile.Stages)
        {
            if (stage.MinimumPoints > points)
                break;
            result = stage;
        }
        return result ?? throw new InvalidDataException($"Growth profile '{profile.ProfileId}' has no stage for {points} points.");
    }

    public static StringName ResolveNaturalAgeStage(AgeProfileDefinition profile, int age)
    {
        if (profile == null)
            return "";
        if (age >= profile.VenerableAge) return "venerable";
        if (age >= profile.OldAge) return "old";
        if (age >= profile.MiddleAge) return "middle_age";
        if (age >= profile.AdultAge) return "adult";
        if (age >= profile.YoungAdultAge) return "young_adult";
        if (age >= profile.TeenAge) return "teen";
        return "child";
    }

    public static AgeStageRuleDefinition ResolveAgeRule(AgeProfileDefinition profile, int biologicalAge)
    {
        StringName stageId = ResolveNaturalAgeStage(profile, biologicalAge);
        if (profile != null)
            foreach (var stage in profile.StageRules)
                if (stage.StageId == stageId)
                    return stage;
        return null;
    }

    public static void ApplyAttributeSources(
        AttributeSourceContext context, PartyMemberState member, ProgressionIdentityCatalogData catalog)
    {
        if (context == null || member == null)
            return;
        context.racial_growth_stage = null;
        context.racial_growth_profile_id = "";
        var age = ResolveAgeProfile(catalog, member.race_id, member.subrace_id);
        var growth = ResolveGrowthProfile(catalog, member.race_id, member.subrace_id);
        if (growth == null)
        {
            var effectiveAgeRule = ResolveEffectiveAgeRule(age, member);
            context.SetEffectiveAgeStage(
                effectiveAgeRule,
                member.effective_age_stage_source_type,
                member.effective_age_stage_source_id
            );
            return;
        }

        var ageRule = ResolveAgeRule(age, member.biological_age_years);
        context.SetEffectiveAgeStage(ageRule, "age", ageRule?.StageId ?? new StringName(""));
        if (member.racial_growth_profile_id != growth.ProfileId)
            throw new InvalidDataException($"Member '{member.member_id}' has an inconsistent racial growth profile.");
        context.racial_growth_stage = ResolveStage(growth, member.racial_growth_points);
        context.racial_growth_profile_id = growth.ProfileId;
    }

    private static AgeStageRuleDefinition ResolveEffectiveAgeRule(
        AgeProfileDefinition profile,
        PartyMemberState member
    )
    {
        if (profile == null || member == null)
            return null;
        StringName stageId = member.effective_age_stage_id != ""
            ? member.effective_age_stage_id
            : member.natural_age_stage_id;
        foreach (var stage in profile.StageRules)
            if (stage != null && stage.StageId == stageId)
                return stage;
        return null;
    }
}
