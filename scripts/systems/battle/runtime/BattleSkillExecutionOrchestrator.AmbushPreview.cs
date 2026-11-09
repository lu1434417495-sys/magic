using System.Collections.Generic;
using System;
using System.Linq;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private void ProjectStealthBenefits(BattleUnitState actor, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects, BattlePreview preview, bool ordinaryMeleeCommand = true)
    {
        var state = Runtime._state;
        var grid = Runtime.GetGridService();
        preview.StealthBenefit = BattleStealthBenefitPreviewRules.ForSkill(state, grid, actor, skill.SkillId);
        var benefit = preview.StealthBenefit;
        preview.AmbushPreparationBenefit = BattleAmbushPreparationPreviewRules.Build(Runtime, actor, skill);
        if (preview.AmbushPreparationBenefit.IsUseful)
            preview.AddLogLine($"准备：当前可达伏击预计增加 {preview.AmbushPreparationBenefit.ExpectedAdditionalDamage} 点伤害。");
        if (benefit.DurationTu > 0)
            preview.AddLogLine($"{(benefit.IsInvisibility ? "隐形" : "隐匿")}生效概率 {benefit.ProbabilityBasisPoints / 100.0:0.##}%，持续 {benefit.DurationTu} TU（按当前已知观察者估计）。");
        var plan = CaptureAmbushPreviewPlan(actor, skill, ordinaryMeleeCommand);
        if (plan?.Candidates.Any(c => c.Ambush.CompletionInvisibilityDurationTu > 0
                || !string.IsNullOrEmpty(c.Ambush.CompletionStatusId)) != true
            || effects?.Any(e => e.EffectKind == BattleEffectKind.Damage) != true) return;
        if ((skill.CombatProfile.RearAttack != null || skill.CombatProfile.ApproachAttack != null)
            && preview.resolved_anchor_coord != new Vector2I(-1, -1))
            actor = BattleRearAttackRules.ProjectSource(actor, preview.resolved_anchor_coord);
        bool random = skill.CombatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain;
        var targets = random ? preview.RandomChainCandidateUnitIdsTyped : preview.TargetUnitIdsTyped;
        int attempts = skill.CombatProfile.RandomChainAttackCount > 0 ? skill.CombatProfile.RandomChainAttackCount
            : targets.Count * Math.Max(skill.CombatProfile.MaxHitsPerTarget, 1);
        var projection = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill, effects,
            targets, Runtime.GetDamageResolver(), grid, Math.Max(preview.hit_preview?.StageCount ?? 1, 1),
            preview.hit_preview != null, ambushPlan: plan, hitProbabilities: preview.hit_preview,
            resolveRandomChain: random, randomChainAttempts: attempts);
        int duration = plan.Candidates.Max(c => c.Ambush.CompletionInvisibilityDurationTu);
        preview.AmbushCompletionBenefit = new(projection.CompletionInvisibilityProbabilityBasisPoints, duration, true);
        preview.AmbushStatusPreviews = projection.AmbushStatusPreviews;
        if (duration > 0)
            preview.AddLogLine($"再隐形：预计 {projection.CompletionInvisibilityProbabilityBasisPoints / 100.0:0.##}%（按平均伤害估算），持续 {duration} TU。");
    }

    private BattleAmbushCommandPlan CaptureAmbushPreviewPlan(BattleUnitState actor, SkillDefinition skill,
        bool ordinaryMeleeCommand = true)
    {
        var unseen = new Dictionary<StringName, bool>();
        foreach (var unit in Runtime._state.GetUnitsTyped())
            if (unit.faction_id != "" && unit.faction_id != actor.faction_id)
                unseen[unit.unit_id] = BattleConcealmentRules.CaptureQualification(
                    Runtime._state, Runtime.GetGridService(), actor, unit).HasUnseenQualification;
        return Runtime.GetEquipmentAbilityRuntimeService().CaptureAmbushPlan(Runtime._state, actor, unseen,
            Runtime._state.active_unit_id == actor.unit_id
                && skill?.LearnSourceKind != SkillLearnSourceKind.Internal && !BattleEquipmentSpellRules.IsNormalSpell(skill),
            ordinaryMeleeCommand);
    }

    private BattleAttackActionContext BuildAmbushPreviewAction(BattleUnitState actor, BattleCommand command,
        IReadOnlyList<CombatEffectDefinition> effects)
    {
        var delivery = BattleAttackDeliveryRules.Resolve(Runtime.GetSkillDefinitionTyped(command.skill_id), effects, actor);
        if (delivery == BattleAttackDeliveryKind.Unknown) delivery = BattleAttackDeliveryKind.NonWeapon;
        return new(new BattleAttackActionId(1), 1, BattleEffectOrigin.PlayerCommand(), delivery,
            new BattleRootDamageCommandState(ambushActorId: actor.unit_id, ambushPlan: CaptureAmbushPreviewPlan(actor,
                Runtime.GetSkillDefinitionTyped(command.skill_id), Runtime.IsBonusStepEligibleCommand(command))));
    }
}
