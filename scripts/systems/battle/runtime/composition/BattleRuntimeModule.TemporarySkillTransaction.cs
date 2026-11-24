using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private TemporarySkillResourceTransaction BeginTemporarySkillResourceTransaction(BattleCommand command)
    {
        if (command?.CommandKind != BattleCommandKind.Skill || _state == null) return null;
        var access = new BattleSkillAvailabilityService(_skillCatalog, _skillDefinitionIndex,
            _equipmentAbilityBindingIndex, _itemDefIndex).ValidateSkillCommandEntryAccess(
                _state, command, BattleSkillAvailabilityConsumer.PreviewExecution, GetBattleWorldStep());
        if (!access.Allowed || access.Entry == null) return null;
        bool temporary = access.Entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy;
        bool preparation = access.Entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill
            && _equipmentAbilityBindingIndex.TryGetValue(access.Entry.EquipmentBindingId, out var binding)
            && BattleTemporarySkillRules.TryGetPreparation(binding, access.Entry.EquipmentGrantedActionId, out _, out _);
        return temporary || preparation
            ? new TemporarySkillResourceTransaction(this, _state.GetUnit(command.unit_id)) : null;
    }

    // This journal restores the acting unit's resource/allowance owners on an engine
    // exception only. It does not undo resolved effects, target damage, RNG, reports,
    // timeline progression, or arbitrary external callbacks. A normal miss or immune
    // result commits its cost, exactly like any other successful command submission.
    private sealed class TemporarySkillResourceTransaction
    {
        private readonly BattleRuntimeModule _runtime;
        private readonly BattleState _state;
        private readonly BattleUnitState _unit;
        private readonly int _ap, _mp, _stamina, _aura;
        private readonly BattleUnitCooldownSnapshot _cooldowns;
        private readonly BattleTemporarySkillState _temporarySkills;
        private readonly BattleStringNameIntMap _battleCharges, _turnCharges, _turnLimits;
        private readonly HashSet<StringName> _instanceIds = new();
        private readonly List<(EquipmentInstanceState Instance, EquipmentAbilityUsagePeriodState[] Periods)> _dailyUsage = new();
        private readonly IReadOnlyList<BattleEquipmentPeriodUsageSnapshot> _battleUsage;
        private bool _restored;

        internal TemporarySkillResourceTransaction(BattleRuntimeModule runtime, BattleUnitState unit)
        {
            _runtime = runtime; _state = runtime._state; _unit = unit;
            _ap = unit.GetCurrentAp(); _mp = unit.GetCurrentMp();
            _stamina = unit.GetCurrentStamina(); _aura = unit.GetCurrentAura();
            _cooldowns = unit.CaptureCooldownForMutationSnapshotExact();
            _temporarySkills = unit.TemporarySkills.Clone();
            _battleCharges = unit.CapturePerBattleChargesForMutationSnapshotExact();
            _turnCharges = unit.CapturePerTurnChargesForMutationSnapshotExact();
            _turnLimits = unit.CapturePerTurnChargeLimitsForMutationSnapshotExact();
            var seen = new HashSet<EquipmentInstanceState>();
            foreach (StringName slot in unit.GetEquipmentView().GetEntrySlotIdsTyped())
            {
                var instance = unit.GetEquipmentView().GetEntry(slot)?.GetEquipmentInstance();
                if (instance == null || !seen.Add(instance)) continue;
                _instanceIds.Add(instance.instance_id);
                _dailyUsage.Add((instance, instance.ability_usage_periods.Select(p => p.DuplicateState()).ToArray()));
            }
            _battleUsage = _state.CaptureEquipmentPeriodUses().Where(p => Owns(p.Key.Owner)).ToArray();
        }

        private bool Owns(BattleEquipmentUsageOwnerKey owner) =>
            owner.Kind == BattleEquipmentUsageOwnerKind.GearSetBattle
                ? owner.PrimaryId == _unit.unit_id : _instanceIds.Contains(owner.PrimaryId);

        internal void Rollback()
        {
            if (_restored) return;
            _restored = true;
            _unit.SetCurrentAp(_ap); _unit.SetCurrentMp(_mp);
            _unit.SetCurrentStamina(_stamina); _unit.SetCurrentAura(_aura);
            _unit.RestoreCooldownForMutationSnapshotExact(_cooldowns);
            _unit.RestorePerBattleChargesForMutationSnapshotExact(_battleCharges);
            _unit.RestorePerTurnChargesForMutationSnapshotExact(_turnCharges);
            _unit.RestorePerTurnChargeLimitsForMutationSnapshotExact(_turnLimits);
            _unit.TemporarySkills = _temporarySkills.Clone();
            foreach (var entry in _dailyUsage)
            {
                // Usage commits mutate these battle-view instances directly, without
                // a character gateway write. Preserve each instance and durability.
                entry.Instance.ability_usage_periods.Clear();
                entry.Instance.ability_usage_periods.AddRange(entry.Periods.Select(p => p.DuplicateState()));
            }
            _state.RestoreEquipmentUsageForTemporarySkillTransaction(Owns, _battleUsage);
            // Effects are not reverted: an actual death/source loss must not revive a
            // refunded grant or observation. Reconcile against the resulting owners.
            BattleTemporarySkillRules.Reconcile(_unit, _runtime._equipmentAbilityBindingIndex,
                _state.timeline?.current_tu ?? 0);
        }
    }
}
