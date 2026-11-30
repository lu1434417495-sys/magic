using System;
using System.Collections.Generic;
using Godot;

internal sealed class RandomStartingSkillResourceSupportService
{
    internal static readonly StringName BasicMeditationSkillId = "basic_meditation";
    internal static readonly StringName BasicCultivationSkillId = "basic_cultivation";
    internal const int StandardMpSeed = 100;
    internal const int StandardAuraSeed = 80;

    private readonly IReadOnlyDictionary<StringName, SkillDefinition> _skillDefinitions;

    internal RandomStartingSkillResourceSupportService(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        _skillDefinitions = skillDefinitions
            ?? throw new ArgumentNullException(nameof(skillDefinitions));
    }

    internal int ApplyManaSupport(
        PartyMemberState memberState,
        SkillDefinition randomStartingSkillDefinition,
        AttributeSourceContext attributeContext = null
    )
    {
        if (memberState?.progression == null || randomStartingSkillDefinition?.CombatProfile == null)
            return 0;

        UnitProgress progression = memberState.progression;
        UnitSkillProgress randomSkillProgress = progression.GetSkillProgress(
            randomStartingSkillDefinition.SkillId
        );
        if (randomSkillProgress == null || !randomSkillProgress.is_learned)
            return 0;

        int skillLevel = Mathf.Max(randomSkillProgress.skill_level, 0);
        CombatSkillResourceCosts costs = BattleTargetSlotCostRules.Resolve(
            randomStartingSkillDefinition.CombatProfile,
            skillLevel,
            1
        );
        if (costs.MpCost > StandardMpSeed || costs.AuraCost > StandardAuraSeed)
        {
            throw new InvalidOperationException(
                $"Random starting skill {randomStartingSkillDefinition.SkillId} exceeds the resource seed limits "
                + $"(MP {costs.MpCost}/{StandardMpSeed}, Aura {costs.AuraCost}/{StandardAuraSeed})."
            );
        }

        SkillDefinition meditation = costs.MpCost > 0
            ? ResolveBasicPracticeDefinition(BasicMeditationSkillId, PracticeGrowthService.TrackMeditation) : null;
        SkillDefinition cultivation = costs.AuraCost > 0
            ? ResolveBasicPracticeDefinition(BasicCultivationSkillId, PracticeGrowthService.TrackCultivation) : null;
        if (cultivation != null)
            ApplySupport(memberState, cultivation, randomStartingSkillDefinition.SkillId, true, attributeContext);
        return meditation == null ? 0
            : ApplySupport(memberState, meditation, randomStartingSkillDefinition.SkillId, false, attributeContext);
    }

    internal static void ReconcileInitialPracticeBindings(
        UnitProgress progression,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        foreach (StringName skillId in progression.GetSortedSkillIdsTyped())
        {
            if (progression.GetSkillProgress(skillId)?.is_learned == true
                && skills.TryGetValue(skillId, out SkillDefinition definition)
                && definition != null)
                PracticeGrowthService.BindLearnedMethod(progression, definition);
        }
    }

    private static int ApplySupport(
        PartyMemberState memberState,
        SkillDefinition method,
        StringName sourceSkillId,
        bool aura,
        AttributeSourceContext attributeContext
    )
    {
        UnitProgress progression = memberState.progression;
        PracticeTrackState track = aura ? progression.PracticeState.Aura : progression.PracticeState.Mp;
        int current = aura ? memberState.GetCurrentAura() : memberState.GetCurrentMp();
        UnitBaseAttributes baseAttributes =
            progression.unit_base_attributes
            ?? throw new InvalidOperationException(
                "Random starting resource support requires unit base attributes."
            );

        UnitSkillProgress methodProgress = progression.GetSkillProgress(method.SkillId);
        if (methodProgress == null)
        {
            methodProgress = new UnitSkillProgress
            {
                skill_id = method.SkillId,
                GrantedSourceTypeKind = UnitSkillGrantSourceType.Player,
                granted_source_id = sourceSkillId,
            };
        }
        methodProgress.is_learned = true;
        progression.SetSkillProgress(methodProgress);

        PracticeGrowthService.BindLearnedMethod(progression, method);
        progression.UnlockCombatResource(
            CombatResourceIds.ToStringName(aura ? CombatResourceIdKind.Aura : CombatResourceIdKind.Mp)
        );
        if (track.SeedGranted)
            return current;

        StringName capacityId = aura ? AttributeService.AURA_MAX : AttributeService.MP_MAX;
        int seed = aura ? StandardAuraSeed : StandardMpSeed;
        int existingBaseCapacity = baseAttributes.GetAttributeValue(capacityId);
        if (existingBaseCapacity < seed)
            baseAttributes.SetAttributeValue(capacityId, seed);
        if (existingBaseCapacity <= 0)
        {
            current = seed;
            if (attributeContext != null)
            {
                var attributes = new AttributeService();
                attributes.SetupContext(attributeContext);
                current = Mathf.Max(attributes.GetTotalValue(capacityId), 0);
            }
            if (aura)
                memberState.SetCurrentAura(current);
            else
                memberState.SetCurrentMp(current);
        }

        track.SeedGranted = true;
        return current;
    }

    private SkillDefinition ResolveBasicPracticeDefinition(StringName methodId, StringName track)
    {
        if (
            !_skillDefinitions.TryGetValue(
                methodId,
                out SkillDefinition definition
            )
            || definition == null
            || definition.SkillTypeKind != SkillTypeKind.Passive
            || definition.PracticeTierKind != SkillPracticeTierKind.Basic
            || definition.Tags.Count != 1
            || !definition.HasTag(track)
        )
        {
            throw new InvalidOperationException(
                $"Random starting resource skills require a valid basic practice skill: {methodId}."
            );
        }

        return definition;
    }
}
