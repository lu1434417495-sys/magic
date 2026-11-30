using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private static readonly StringName ExplorationModifierKindAbilityCheckBonus = "ability_check_bonus";

    private BattleConcealmentService _concealment;
    internal BattleImmediateWeaponAttackService GetImmediateWeaponAttackService() => _immediateWeaponAttackService;
    internal void DrainBeforeMovementContinues(BattleEventBatch batch) => _attackActionCoordinator.DrainBeforeMovementContinues(batch);
    internal BattleConcealmentService Concealment => _state == null || _grid_service == null ? null :
        _concealment ??= new(_state, _grid_service, () => TrueRandomSeedService.RandiRange(1, 20),
            GetBattleAbilityCheckBonus, unit => CurrentEquipmentEventBatch?.AddChangedUnitId(unit.unit_id));

    private int GetBattleAbilityCheckBonus(BattleUnitState unit, AbilityCheckKind kind)
        => BattleStealthBenefitPreviewRules.CheckBonus(_state, _grid_service, unit, kind);

    private void ReconcileEquipmentStealthState()
    {
        if (_state == null || _equipment_ability_runtime_service == null) return;
        var bindingBuffer = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>(8);
        HashSet<string> keys = null;
        foreach (var unit in _state.GetUnitsTyped())
        {
            List<BattleEquipmentStealthSource> sources = null;
            List<AbilityCheckEquipmentBonus> bonuses = null;
            var invisible = unit.ConcealmentState.Invisible;
            string expectedAmbushOwnerKey = invisible != null && invisible.SourceKey.StartsWith("ambush:", StringComparison.Ordinal)
                ? invisible.SourceKey.Substring(7)
                : null;
            bool ambushOwnerStillActive = false;
            _equipment_ability_runtime_service.CollectActiveBindings(
                unit,
                bindingBuffer,
                BattleEquipmentAbilityRuntimeService.BindingCapability.None
            );
            foreach (var active in bindingBuffer)
            {
                string ownerKey = null;
                if (expectedAmbushOwnerKey != null && !ambushOwnerStillActive)
                {
                    ownerKey = _equipment_ability_runtime_service.GetOrCreateChargeSourceKey(active);
                    if (ownerKey == expectedAmbushOwnerKey) ambushOwnerStillActive = true;
                }
                var stealthProfiles = active.Binding.GetProfiles<EquipmentStealthProfileDefinition>();
                if (stealthProfiles.Count > 0)
                {
                    foreach (var p in stealthProfiles)
                        if (p.RequiredStatusId is null || p.RequiredStatusId.IsEmpty || unit.HasStatusEffect(p.RequiredStatusId))
                        {
                            ownerKey ??= _equipment_ability_runtime_service.GetOrCreateChargeSourceKey(active);
                            (sources ??= new List<BattleEquipmentStealthSource>()).Add(new(ownerKey + ":stealth:" + p.ProfileId, ownerKey, active.Binding.BindingId, p));
                        }
                }
                foreach (var p in active.Binding.GetProfiles<EquipmentExplorationModifierDefinition>())
                    if (p.Kind == ExplorationModifierKindAbilityCheckBonus) (bonuses ??= new List<AbilityCheckEquipmentBonus>()).Add(new()
                    {
                        BindingId = active.Binding.BindingId, ModifierId = p.ModifierId,
                        SourceEquipmentInstanceId = active.Source.SourceEquipmentInstanceId,
                        CheckKind = AbilityCheckService.Parse(p.CheckKind), Bonus = p.Bonus,
                        EnvironmentTag = p.EnvironmentTag, ReplacementGroupId = p.ReplacementGroupId,
                        RequiredTargetCreatureTag = p.RequiredTargetCreatureTag,
                    });
            }
            var oldSources = unit.EquipmentStealthState.Sources;
            if (oldSources.Count > 0)
            {
                if (sources == null)
                {
                    foreach (var old in oldSources) Concealment?.RemoveSource(unit, old.Key);
                }
                else
                {
                    if (keys == null) keys = new HashSet<string>(StringComparer.Ordinal);
                    else keys.Clear();
                    foreach (var s in sources) keys.Add(s.Key);
                    foreach (var old in oldSources)
                        if (!keys.Contains(old.Key)) Concealment?.RemoveSource(unit, old.Key);
                }
            }
            // Completion invisibility is owned by the original ability source, not its item id.
            if (expectedAmbushOwnerKey != null && !ambushOwnerStillActive)
                Concealment?.RemoveSource(unit, invisible.SourceKey);
            unit.EquipmentStealthState.Sources = sources != null
                ? sources.AsReadOnly()
                : Array.Empty<BattleEquipmentStealthSource>();
            unit.EquipmentStealthState.CheckBonuses = bonuses != null
                ? bonuses.AsReadOnly()
                : Array.Empty<AbilityCheckEquipmentBonus>();
        }
    }

    internal void OnStealthSkillCommitted(BattleUnitState actor, SkillDefinition skill, BattleEventBatch batch)
    {
        if (actor == null || skill == null) return;
        var root = _attackActionCoordinator?.CurrentRootDamageState;
        bool normal = _state?.active_unit_id == actor.unit_id && _state.PhaseKind == BattlePhaseKind.UnitActing
            && skill.LearnSourceKind != SkillLearnSourceKind.Internal && !BattleEquipmentSpellRules.IsNormalSpell(skill);
        if (root != null && root.GetAmbushPlan(actor.unit_id) == null && normal)
        {
            var qualifications = new Dictionary<StringName, bool>();
            foreach (var target in _state.GetUnitsTyped())
                qualifications[target.unit_id] = BattleConcealmentRules.CaptureQualification(
                    _state, _grid_service, actor, target).HasUnseenQualification;
            root.RegisterAmbushPlan(actor.unit_id, _equipment_ability_runtime_service.CaptureAmbushPlan(_state, actor, qualifications, normal));
        }
        foreach (var source in BattleEquipmentStealthRules.ForSkill(actor, skill.SkillId))
            if (source.Profile.OncePerAcceptedAction)
                actor.EquipmentStealthState.UsedActionGroups.Add(source.Profile.UsageGroupId.ToString());
        if (!BattleEquipmentStealthRules.PreserveConcealment(actor, skill.SkillId))
        {
            BattleConcealmentRules.Reveal(actor);
            Concealment?.EmitSound(actor, BattleEquipmentSpellRules.IsNormalSpell(skill)
                ? BattleSoundKind.ExplicitLoud : BattleSoundKind.OrdinaryWeapon);
            Concealment?.RefreshObservations();
            batch?.AddChangedUnitId(actor.unit_id);
        }
    }

    internal bool ApplyEquipmentStealthSkill(BattleUnitState actor, BattleCommand command, BattleEventBatch batch)
    {
        bool changed = false;
        foreach (var source in BattleEquipmentStealthRules.ForSkill(actor, command.skill_id).ToArray())
        {
            var p = source.Profile;
            switch (p.Operation)
            {
                case EquipmentStealthOperationKind.Hide:
                case EquipmentStealthOperationKind.SmokeHide:
                    var hidden = p.Operation == EquipmentStealthOperationKind.SmokeHide
                        ? Concealment.TrySmokeHide(actor, source.Key, p.Radius, p.SmokeDurationTu,
                            p.DurationTu, p.SmokeGroupId, p.SmokeSubgroupId)
                        : Concealment.TryHide(actor, source.Key, p.DurationTu);
                    batch?.AddLogLine(hidden.UndetectedFactions > 0 ? "藏锋成功。" : "隐匿未能避开敌人的察觉。");
                    changed |= hidden.Attempted;
                    break;
                case EquipmentStealthOperationKind.Invisibility:
                    Concealment.GrantInvisibility(actor, source.Key, p.DurationTu, GetBattleAbilityCheckBonus(actor, AbilityCheckKind.Stealth));
                    if (p.EffectGroupId is not null && !p.EffectGroupId.IsEmpty) actor.EquipmentStealthState.EffectGroups[p.EffectGroupId] = source.Key;
                    changed = true;
                    break;
                case EquipmentStealthOperationKind.SuppressSound:
                    Concealment.GrantSoundSuppression(actor, source.Key, p.DurationTu, p.Radius, p.EndsAfterNextAction);
                    changed = true;
                    break;
                case EquipmentStealthOperationKind.ObscurePresence:
                    Concealment.GrantPerceptionObscurity(actor, source.Key, p.DurationTu, p.Radius, p.PerceptionPenalty);
                    changed = true;
                    break;
                case EquipmentStealthOperationKind.Smoke:
                    Concealment.PlaceSmoke(actor, source.Key, command.target_coord, p.Radius, p.DurationTu,
                        p.SmokeGroupId, p.SmokeSubgroupId);
                    changed = true;
                    break;
                case EquipmentStealthOperationKind.Search:
                    changed |= Concealment.Search(actor, consumeAp: false).Executed;
                    break;
                case EquipmentStealthOperationKind.SeeInvisible:
                    changed |= Concealment.GrantObservationSense(actor, source.Key,
                        checked((_state.timeline?.current_tu ?? 0) + p.DurationTu), p.Radius,
                        seeInvisible: true, ignoreMagicalDarkness: false);
                    break;
            }
        }
        if (changed) batch?.AddChangedUnitId(actor.unit_id);
        return changed;
    }

    private void CompleteAmbushRoot(BattleRootDamageCommandState root, BattleEventBatch batch)
    {
        if (root == null || _state == null) return;
        _equipment_ability_runtime_service.CompleteAmbushHitEffects(root, _state, batch);
        foreach (var entry in root.EnumerateAmbushPlans())
        {
            if (!_state.TryGetUnitTyped(entry.ActorId, out var actor) || !actor.IsAlive()
                || BattleStatusSemanticTable.HasSkipTurnControl(actor)) continue;
            foreach (var request in entry.Plan.CompletionRequests())
                if (_equipment_ability_runtime_service.IsAmbushSourceActive(_state, actor, request))
                {
                    string key = "ambush:" + request.SourceKey;
                    Concealment.GrantInvisibility(actor, key, request.DurationTu, GetBattleAbilityCheckBonus(actor, AbilityCheckKind.Stealth));
                    actor.EquipmentStealthState.EffectGroups[request.EffectGroupId] = key;
                    batch?.AddChangedUnitId(actor.unit_id);
                }
        }
    }
}
