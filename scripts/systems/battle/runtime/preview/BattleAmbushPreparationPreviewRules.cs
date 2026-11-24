using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleAmbushPreparationPreviewRules
{
    // A preparation is useful only when an affordable known melee can currently reach
    // a known enemy with a greater canonical damage expectation. No hypothetical target
    // knowledge, movement, unseen qualification or future action is invented here.
    internal static BattleAmbushPreparationPreview Build(
        BattleState state,
        BattleGridService grid,
        BattleDamageResolver resolver,
        BattleEquipmentAbilityRuntimeService service,
        Func<StringName, SkillDefinition> getSkillDefinition,
        BattleUnitState actor,
        SkillDefinition preparationSkill)
    {
        if (state == null || grid == null || resolver == null || service == null
            || getSkillDefinition == null || actor?.IsAlive() != true
            || preparationSkill?.CombatProfile == null) return default;
        var active = service.CollectActiveBindings(actor)
            .Select(a => (Active: a, Payload: BattleAmbushPreparationRules.FindPreparation(a.Binding, preparationSkill.SkillId)))
            .FirstOrDefault(a => a.Payload != null);
        if (active.Payload == null || actor.HasStatusEffect(active.Payload.StatusId)) return default;
        int preparationAp = BattleEquipmentStealthRules.ApCost(actor, preparationSkill.SkillId,
            preparationSkill.CombatProfile.GetEffectiveResourceCostValues(Math.Max(actor.GetKnownSkillLevelTyped(preparationSkill.SkillId), 1)).ApCost);
        var detached = BattleObservationRules.CreateObservedPreviewState(state, grid, actor);
        var after = detached.GetUnit(actor.unit_id);
        after.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = active.Payload.StatusId, stacks = Math.Max(active.Payload.StackDelta, 1), duration = active.Payload.DurationTu,
            source_provenance_unit_id = actor.unit_id, source_provenance_binding_id = active.Active.Binding.BindingId,
            source_provenance_effective_key = active.Active.Source.EffectiveInstanceKey,
            source_provenance_source_kind = BattleEquipmentAbilitySourceState.ToStringName(active.Active.Source.SourceKind),
        });
        int best = 0;
        var reachable = new HashSet<StringName>();
        foreach (var skillId in actor.GetKnownActiveSkillIdsTyped())
        {
            var skill = getSkillDefinition(skillId);
            var combat = skill?.CombatProfile;
            if (combat == null || actor.GetCooldownTyped(skillId) > 0
                || skill.LearnSourceKind == SkillLearnSourceKind.Internal || BattleEquipmentSpellRules.IsNormalSpell(skill)) continue;
            int level = Math.Max(actor.GetKnownSkillLevelTyped(skillId), 1);
            var costs = combat.GetEffectiveResourceCostValues(level);
            if (costs.ApCost > actor.GetCurrentAp() - preparationAp || costs.MpCost > actor.GetCurrentMp()
                || costs.StaminaCost > actor.GetCurrentStamina() || costs.AuraCost > actor.GetCurrentAura()) continue;
            var effects = combat.EffectDefinitions.Where(e => e.EffectKind == BattleEffectKind.Damage
                && e.IsUnlockedAtSkillLevel(level)).ToArray();
            if (effects.Length == 0 || BattleAttackDeliveryRules.Resolve(skill, effects, actor) != BattleAttackDeliveryKind.MeleeWeapon) continue;
            var beforePlan = resolver.CaptureAmbushPreviewPlan(state, actor, skill, true);
            var afterPlan = resolver.CaptureAmbushPreviewPlan(detached.State, after, skill, true);
            foreach (var target in state.AliveUnits())
            {
                if (target.faction_id == actor.faction_id || !BattleObservationRules.CanTarget(state, grid, actor, target)
                    || grid.GetDistanceBetweenUnits(actor, target) > actor.GetWeaponAttackRange()
                    || !BattleObservationRules.HasObservablePath(state, grid, actor, target)) continue;
                var hit = resolver.BuildAmbushAttackPreview(state, actor, target, skill, effects, grid);
                var ids = new[] { target.unit_id };
                var beforeValue = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(state, actor, skill, effects,
                    ids, resolver, grid, Math.Max(hit.StageCount, 1), true, ambushPlan: beforePlan, hitProbabilities: hit);
                var afterValue = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(detached.State, after, skill, effects,
                    ids, resolver, grid, Math.Max(hit.StageCount, 1), true, ambushPlan: afterPlan, hitProbabilities: hit);
                int delta = Math.Max(afterValue.TotalHpDamage - beforeValue.TotalHpDamage, 0);
                if (delta > 0) { best = Math.Max(best, delta); reachable.Add(target.unit_id); }
            }
        }
        return new(best, reachable.Count);
    }
}
