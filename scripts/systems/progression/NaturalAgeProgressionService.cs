using System;

/// <summary>Advances natural age independently of racial maturity or earned growth rewards.</summary>
internal static class NaturalAgeProgressionService
{
    internal static bool AdvanceToWorldStep(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog,
        int worldStep
    )
    {
        if (member == null || worldStep <= member.age_year_boundary_world_step)
            return false;
        int years = (worldStep - member.age_year_boundary_world_step) / WorldTimeSystem.StepsPerYear;
        if (years == 0)
            return false;
        var profile = RacialGrowthRules.ResolveAgeProfile(catalog, member.race_id, member.subrace_id);
        if (profile == null)
            return false;

        int nextAge = checked(member.age_years + years);
        int nextBiologicalAge = checked(member.biological_age_years + years);
        int nextBoundary = checked(member.age_year_boundary_world_step + years * WorldTimeSystem.StepsPerYear);
        var naturalStage = RacialGrowthRules.ResolveNaturalAgeStage(profile, nextBiologicalAge);
        member.SetAgeProjection(nextAge, nextBiologicalAge, member.astral_memory_years, member.birth_at_world_step);
        member.SetAgeYearBoundary(nextBoundary);
        member.SetAgeStageProjection(profile.ProfileId, naturalStage, naturalStage, "", "");
        return true;
    }
}
