using System;

/// <summary>Writes earned maturity and annual age progress; projections never grant progress.</summary>
internal static class RacialGrowthService
{
    internal static bool CanGrant(PartyMemberState member, ProgressionIdentityCatalogData catalog,
        Godot.StringName profileId, int amount)
    {
        var profile = member == null ? null : RacialGrowthRules.ResolveGrowthProfile(
            catalog, member.race_id, member.subrace_id);
        return amount > 0 && profile != null && profile.ProfileId == profileId
            && member.racial_growth_profile_id == profileId
            && member.racial_growth_points >= 0 && member.racial_growth_points <= profile.Cap;
    }

    internal static int Grant(PartyMemberState member, ProgressionIdentityCatalogData catalog,
        Godot.StringName profileId, int amount)
    {
        if (!CanGrant(member, catalog, profileId, amount))
            return 0;
        var profile = RacialGrowthRules.ResolveGrowthProfile(catalog, member.race_id, member.subrace_id);
        int delta = Math.Min(amount, profile.Cap - member.racial_growth_points);
        member.SetRacialGrowth(profileId, member.racial_growth_points + delta,
            member.racial_growth_year_boundary_world_step);
        return delta;
    }

    internal static bool AdvanceToWorldStep(PartyMemberState member,
        ProgressionIdentityCatalogData catalog, int worldStep)
    {
        if (member == null || !CanGrant(member, catalog, member.racial_growth_profile_id, 1)
            || worldStep <= member.racial_growth_year_boundary_world_step)
            return false;
        int years = (worldStep - member.racial_growth_year_boundary_world_step) / WorldTimeSystem.StepsPerYear;
        if (years == 0)
            return false;
        var age = RacialGrowthRules.ResolveAgeProfile(catalog, member.race_id, member.subrace_id);
        if (age == null)
            return false;
        int nextAge = checked(member.age_years + years);
        int nextBiologicalAge = checked(member.biological_age_years + years);
        Grant(member, catalog, member.racial_growth_profile_id, years);
        member.SetRacialGrowth(member.racial_growth_profile_id, member.racial_growth_points,
            member.racial_growth_year_boundary_world_step + years * WorldTimeSystem.StepsPerYear);
        member.SetAgeProjection(nextAge, nextBiologicalAge, member.astral_memory_years, member.birth_at_world_step);
        var stage = RacialGrowthRules.ResolveNaturalAgeStage(age, nextBiologicalAge);
        member.SetAgeStageProjection(age.ProfileId, stage, stage, "", "");
        return true;
    }
}
