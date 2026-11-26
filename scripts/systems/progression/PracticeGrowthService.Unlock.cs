using System.Collections.Generic;
using Godot;

public sealed partial class PracticeGrowthService
{
    private static readonly StringName AuraActivationSkillId = "aura_activation";
    private static readonly StringName CapacityUnlockGrantId = "aura_capacity_threshold";
    private const int AuraActivationCapacityUnlockThreshold = 120;

    internal static bool SyncAuraActivationUnlock(
        UnitProgress progress,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        if (!skills.TryGetValue(AuraActivationSkillId, out var activation)
            || activation?.RuntimeBehaviorKind != SkillRuntimeBehaviorKind.PracticeAuraActivation)
            return false;

        StringName auraResourceId = CombatResourceIds.ToStringName(CombatResourceIdKind.Aura);
        if (progress.GetSkillProgress(AuraActivationSkillId)?.is_learned == true)
        {
            progress.UnlockCombatResource(auraResourceId);
            return false;
        }

        bool knowsCultivation = false;
        StringName grantSourceId = "";
        foreach (StringName id in progress.GetSortedSkillIdsTyped())
        {
            if (progress.GetSkillProgress(id) is not { is_learned: true } learned
                || !skills.TryGetValue(id, out SkillDefinition definition)
                || GetExclusivePracticeTrack(definition) != TrackCultivation)
                continue;

            knowsCultivation = true;
            int tier = ResolveTierValue(definition.PracticeTier);
            if (tier >= TierIntermediate || (tier == TierBasic && learned.skill_level >= 3))
            {
                grantSourceId = id;
                break;
            }
        }

        if (grantSourceId == "" && knowsCultivation
            && progress.unit_base_attributes?.GetAttributeValue(AuraMaxAttr) >= AuraActivationCapacityUnlockThreshold)
            grantSourceId = CapacityUnlockGrantId;
        if (grantSourceId == "")
            return false;

        progress.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = AuraActivationSkillId,
            is_learned = true,
            skill_level = 1,
            GrantedSourceTypeKind = UnitSkillGrantSourceType.Player,
            granted_source_id = grantSourceId,
        });
        progress.UnlockCombatResource(auraResourceId);
        return true;
    }
}
