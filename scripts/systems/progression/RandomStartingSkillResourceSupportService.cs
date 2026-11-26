using System;
using System.Collections.Generic;
using Godot;

internal sealed class RandomStartingSkillResourceSupportService
{
    internal static readonly StringName BasicMeditationSkillId = "basic_meditation";
    internal const int StandardMpSeed = 100;

    private static readonly StringName MeditationTag = "meditation";
    private static readonly StringName MpMaxAttributeId = "mp_max";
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
        int mpCost = BattleTargetSlotCostRules.Resolve(
            randomStartingSkillDefinition.CombatProfile,
            skillLevel,
            1
        ).MpCost;
        if (mpCost <= 0)
            return 0;
        if (mpCost > StandardMpSeed)
        {
            throw new InvalidOperationException(
                $"Random starting MP skill cost must not exceed {StandardMpSeed}, got {mpCost} for {randomStartingSkillDefinition.SkillId}."
            );
        }

        PracticeTrackState mpPractice = progression.PracticeState.Mp;
        if (mpPractice.SeedGranted)
            return memberState.GetCurrentMp();

        SkillDefinition meditationDefinition = ResolveBasicMeditationDefinition();
        UnitBaseAttributes baseAttributes =
            progression.unit_base_attributes
            ?? throw new InvalidOperationException(
                "Random starting mana support requires unit base attributes."
            );

        UnitSkillProgress meditationProgress = progression.GetSkillProgress(
            BasicMeditationSkillId
        );
        if (meditationProgress == null)
        {
            meditationProgress = new UnitSkillProgress
            {
                skill_id = BasicMeditationSkillId,
                is_learned = true,
                skill_level = 0,
                is_core = false,
                granted_source_type = UnitSkillProgress.ToStringName(
                    UnitSkillGrantSourceType.Player
                ),
                granted_source_id = randomStartingSkillDefinition.SkillId,
            };
            progression.SetSkillProgress(meditationProgress);
        }
        else
        {
            meditationProgress.is_learned = true;
        }

        PracticeGrowthService.BindLearnedMethod(progression, meditationDefinition);
        progression.UnlockCombatResource(
            CombatResourceIds.ToStringName(CombatResourceIdKind.Mp)
        );

        int existingBaseCapacity = Mathf.Max(
            baseAttributes.GetAttributeValue(MpMaxAttributeId),
            0
        );
        int currentMp = memberState.GetCurrentMp();
        if (existingBaseCapacity < StandardMpSeed)
            baseAttributes.SetAttributeValue(MpMaxAttributeId, StandardMpSeed);
        if (existingBaseCapacity <= 0)
        {
            int effectiveCapacity = StandardMpSeed;
            if (attributeContext != null)
            {
                var attributes = new AttributeService();
                attributes.SetupContext(attributeContext);
                effectiveCapacity = Mathf.Max(attributes.GetTotalValue(MpMaxAttributeId), 0);
            }
            memberState.SetCurrentMp(effectiveCapacity);
            currentMp = effectiveCapacity;
        }

        mpPractice.SeedGranted = true;
        return currentMp;
    }

    private SkillDefinition ResolveBasicMeditationDefinition()
    {
        if (
            !_skillDefinitions.TryGetValue(
                BasicMeditationSkillId,
                out SkillDefinition meditationDefinition
            )
            || meditationDefinition == null
            || meditationDefinition.SkillTypeKind != SkillTypeKind.Passive
            || meditationDefinition.PracticeTierKind != SkillPracticeTierKind.Basic
            || meditationDefinition.Tags.Count != 1
            || !meditationDefinition.HasTag(MeditationTag)
        )
        {
            throw new InvalidOperationException(
                $"Random starting MP skills require a valid basic meditation skill: {BasicMeditationSkillId}."
            );
        }

        return meditationDefinition;
    }
}
