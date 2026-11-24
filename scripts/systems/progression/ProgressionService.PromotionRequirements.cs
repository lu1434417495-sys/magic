using System;
using System.Collections.Generic;
using Godot;

public sealed partial class ProgressionService
{
    public PromotionRequirementProgress GetPromotionRequirementProgress(StringName professionId,
        StringName triggerSkillId = default)
    {
        ProfessionDefinition profession = GetProfessionDef(professionId);
        int rank = (GetProfessionProgress(professionId)?.rank ?? 0) + 1;
        if (_unit_progress == null || profession == null || rank > profession.MaxRank)
            return null;
        triggerSkillId ??= "";
        bool isUnlock = rank == 1;
        bool allowUnassigned = isUnlock;
        IReadOnlyList<TagRequirementDefinition> tagRules = GetTagRulesForTarget(profession, rank, isUnlock);
        IReadOnlyList<TagRequirementDefinition> assignedCoreRules = GetTagRulesForRole(tagRules, TagRequirementSelectionRole.AssignedCore);
        IReadOnlyList<TagRequirementDefinition> qualifierRules = GetTagRulesForRole(tagRules, TagRequirementSelectionRole.Qualifier);
        UnitSkillProgress trigger = _unit_progress.GetSkillProgress(triggerSkillId);
        SkillDefinition triggerDefinition = GetSkillDefinition(triggerSkillId);
        var projected = GetPreviewAssignedCoreSkillIdsForSelection(professionId, isUnlock, triggerSkillId);
        List<PromotionTagRequirementProgress> requirements = new();
        foreach (TagRequirementDefinition requirement in tagRules)
        {
            int current = 0, preview = 0;
            foreach (StringName id in _unit_progress.GetSortedSkillIdsTyped())
            {
                if (_rule_service.SkillMatchesTagRequirement(id, professionId, requirement, allowUnassigned))
                    current++;
                if (_rule_service.SkillMatchesTagRequirement(id, professionId, requirement, allowUnassigned, projected))
                    preview++;
            }
            requirements.Add(new(requirement, current, preview));
        }
        bool triggerMatches = tagRules.Count == 0
            || (assignedCoreRules.Count == 0
                ? IsRequiredSkillIdSelectable(triggerSkillId, professionId, allowUnassigned, projected)
                : MatchesAnyTagRule(triggerSkillId, professionId, assignedCoreRules, allowUnassigned, projected))
            || (isUnlock && qualifierRules.Count > 0
                && MatchesAnyTagRule(triggerSkillId, professionId, qualifierRules, allowUnassigned, projected));
        return new(rank, triggerSkillId, trigger?.skill_level ?? 0,
            triggerDefinition == null ? 0 : PromotionEligibilityRules.GetMilestoneLevel(triggerDefinition, _unit_progress),
            triggerMatches && PromotionEligibilityRules.IsReadyTrigger(triggerDefinition, trigger, _unit_progress), requirements);
    }
}
