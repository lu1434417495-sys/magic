using System;

internal readonly record struct CharacterHealthGrowthContext(
    int RacialHitDieSides,
    int ConstitutionValue,
    int RacialHitDieCount = 1
);

internal static class CharacterHealthGrowthRules
{
    internal static CharacterHealthGrowthContext ResolveContext(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog
    )
    {
        if (!TryResolveContext(member, catalog, out CharacterHealthGrowthContext health))
            throw new InvalidOperationException("Character health growth requires a valid race definition and base attributes.");
        return health;
    }

    internal static bool TryResolveContext(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog,
        out CharacterHealthGrowthContext health
    )
    {
        health = default;
        if (member?.progression?.unit_base_attributes == null || catalog == null
            || !catalog.RaceDefs.TryGetValue(member.race_id, out RaceDefinition race)
            || race == null || race.HitDieCount <= 0 || race.HitDieSides <= 0)
            return false;
        health = ResolveContext(CharacterCreationService.BuildCreationAttributeContext(member, catalog));
        return true;
    }

    internal static CharacterHealthGrowthContext ResolveContext(AttributeSourceContext context)
    {
        if (context?.unit_progress?.unit_base_attributes == null
            || context.race_def == null
            || context.race_def.HitDieCount <= 0
            || context.race_def.HitDieSides <= 0)
        {
            throw new InvalidOperationException("Character health growth requires a valid race definition and base attributes.");
        }

        int racialHitDieCount = context.racial_growth_stage?.RacialHitDieCount
            ?? context.race_def.HitDieCount;
        if (racialHitDieCount <= 0)
            throw new InvalidOperationException("Character health growth requires a positive racial hit die count.");

        // Permanent growth consumes the character's own identity sources, never equipment or temporary buffs.
        var attributes = new AttributeService();
        attributes.SetupContext(context);
        return new CharacterHealthGrowthContext(
            context.race_def.HitDieSides,
            attributes.GetTotalValue("constitution"),
            racialHitDieCount
        );
    }
}
