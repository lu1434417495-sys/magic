using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private void ReconcileMovementAttackSources()
    {
        if (_state == null || _equipment_ability_runtime_service == null) return;
        foreach (var actor in _state.GetUnitsTyped())
        {
            var old = actor.MovementAttackState.Sources;
            var sources = actor.IsAlive() ? _equipment_ability_runtime_service.CollectActiveBindings(actor)
                .SelectMany(active => active.Binding.GetProfiles<EquipmentMovementAttackProfileDefinition>().Select(p =>
                    new BattleMovementAttackSource(BattleEquipmentAbilityRuntimeService.ChargeSourceKey(active), active.Binding.BindingId, p)))
                .ToArray() : Array.Empty<BattleMovementAttackSource>();
            if (old.Any(o => o.Profile.LevelDiceSteps.Count > 0)
                && !old.Any(o => o.Profile.LevelDiceSteps.Count > 0 && sources.Any(s =>
                    s.Profile.LevelDiceSteps.Count > 0 && s.Profile.GroupId == o.Profile.GroupId)))
                actor.MovementAttackState.ClearPreparation();
            actor.MovementAttackState.Sources = Array.AsReadOnly(sources);
        }
        BattleEquipmentMovementFollowupRules.Reconcile(_state);
    }

    internal void OnMovementAttackSkillCommitted(BattleUnitState actor, SkillDefinition skill)
    {
        if (actor == null || skill == null) return;
        var root = _attackActionCoordinator?.CurrentRootDamageState;
        // Capture before clearing: a miss spends the path but leaves the normal-action success budget.
        if (root != null && root.GetMovementAttackPlan(actor.unit_id) == null)
            root.RegisterMovementAttackPlan(actor.unit_id,
                BattleEquipmentMovementAttackRules.CapturePlan(_state, actor, root.OrdinaryMeleeCommand
                    && !BattleEquipmentSpellRules.IsNormalSpell(skill)));
        bool preserve = actor.MovementAttackState.Sources.Any(s =>
            s.Profile.PreservePreparationSkillId == skill.SkillId);
        if (!preserve) actor.MovementAttackState.ClearPreparation();
    }

    private void CompleteMovementAttackRoot(BattleRootDamageCommandState root, BattleEventBatch batch)
    {
        if (root == null || _state == null) return;
        int now = _state.timeline?.current_tu ?? 0;
        foreach (var entry in root.EnumerateMovementAttackPlans())
        {
            var actor = _state.GetUnit(entry.ActorId);
            foreach (var hit in entry.Plan.TakeCompletions())
            {
                var p = hit.Candidate.Source.Profile;
                var target = _state.GetUnit(hit.TargetUnitId);
                if (actor?.IsAlive() != true || !hit.QualifiedHpDamage || target?.IsAlive() != true
                    || p.BleedStatusId == "" || hit.Candidate.StraightSteps < p.BleedStraightSteps
                    || actor.MovementAttackState.BleedReadyAtTu.GetValueOrDefault(p.GroupId.ToString()) > now
                    || !actor.MovementAttackState.Sources.Any(s => s.SourceKey == hit.Candidate.Source.SourceKey
                        && s.Profile.ProfileId == p.ProfileId)) continue;
                var previous = target.GetStatusEffect(p.BleedStatusId)?.DuplicateState();
                var effect = BattleRuntimeEffectDefinitions.Create(effectType: "status", statusId: p.BleedStatusId,
                    durationTu: p.BleedDurationTu, tickIntervalTu: p.BleedTickIntervalTu,
                    diceCount: p.BleedDiceCount, diceSides: p.BleedDiceSides, damageTag: p.DamageTag,
                    power: 1, stackBehavior: "refresh", stackLimit: 1, displayName: "扑袭流血",
                    countsAsDebuffOverride: true, countsAsDebuff: true);
                var result = _damage_resolver.ResolveEffects(actor, target, new[] { effect },
                    DamageResolutionContext.Empty().WithBattleState(_state)
                        .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                        .WithDamageApplicationHookContext(batch, BattleEffectOrigin.EquipmentDirectReaction()));
                if (!result.Applied || target.GetStatusEffect(p.BleedStatusId) is not { } wound) continue;
                // Group-wide replacement retains an existing wound's attribution and clock.
                wound.source_unit_id = previous?.source_unit_id ?? actor.unit_id;
                wound.next_tick_at_tu = previous?.next_tick_at_tu > now
                    ? previous.next_tick_at_tu : checked(now + p.BleedTickIntervalTu);
                wound.timeline_equipment_generated = true;
                target.SetStatusEffect(wound);
                actor.MovementAttackState.BleedReadyAtTu[p.GroupId.ToString()] = checked(now + p.BleedCooldownTu);
                batch?.AddChangedUnitId(target.unit_id);
                batch?.AddChangedUnitId(actor.unit_id);
                batch?.AddLogLine($"{target.display_name} 被扑袭撕裂，持续 {p.BleedDurationTu} TU。");
            }
        }
    }
}
