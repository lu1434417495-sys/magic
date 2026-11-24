using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum BattleTemporarySkillMode { DailyRing, FullSetBattle }
internal readonly record struct BattleTemporarySkillModeKey(StringName UnitId, StringName GearSetId);

public partial class BattleState
{
    private bool _temporarySkillModesInitialized;
    private readonly Dictionary<BattleTemporarySkillModeKey, BattleTemporarySkillMode> _temporarySkillModes = new();
    private readonly HashSet<StringName> _temporarySkillOccupiedInstances = new();

    private sealed class TemporarySkillModeStateComponent : IBattleStateComponent
    {
        private readonly BattleState _owner;
        public TemporarySkillModeStateComponent(BattleState owner) => _owner = owner;
        public string ComponentKey => "temporary_skill_modes";
        public void CloneForPreview(BattleState targetState) => targetState?.CopyTemporarySkillModesFrom(_owner);
        public void ClearForBattleReset() => _owner.ClearTemporarySkillModes();
        public object CaptureMutationStableValue() => _owner.CaptureTemporarySkillModes();
    }

    internal void InitializeTemporarySkillModes(IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        if (_temporarySkillModesInitialized) return;
        _temporarySkillModesInitialized = true;
        foreach (var unit in Units())
            foreach (var source in unit.GetEquipmentAbilitySourcesReadViewTyped())
                foreach (var bindingId in source.AbilityIds)
                    if (bindings.TryGetValue(bindingId, out var binding))
                        foreach (var profile in binding.GetProfiles<EquipmentTemporarySkillProfileDefinition>())
                            if (profile.ModeGearSetId != "")
                            {
                                bool full = unit.HasEffectiveTrait(profile.ModeRequiredTraitId);
                                _temporarySkillModes[new(unit.unit_id, profile.ModeGearSetId)] = full
                                    ? BattleTemporarySkillMode.FullSetBattle : BattleTemporarySkillMode.DailyRing;
                                if (full && source.SourceEquipmentInstanceId != "")
                                    _temporarySkillOccupiedInstances.Add(source.SourceEquipmentInstanceId);
                            }
    }

    internal BattleTemporarySkillMode GetTemporarySkillMode(BattleUnitState unit, EquipmentTemporarySkillProfileDefinition profile) =>
        unit != null && profile != null && _temporarySkillModes.TryGetValue(new(unit.unit_id, profile.ModeGearSetId), out var mode)
            ? mode : BattleTemporarySkillMode.DailyRing;
    internal bool IsTemporarySkillInstanceOccupied(StringName instanceId) => _temporarySkillOccupiedInstances.Contains(instanceId);

    internal void CopyTemporarySkillModesFrom(BattleState source)
    {
        _temporarySkillModesInitialized = source._temporarySkillModesInitialized;
        _temporarySkillModes.Clear(); _temporarySkillOccupiedInstances.Clear();
        foreach (var pair in source._temporarySkillModes) _temporarySkillModes.Add(pair.Key, pair.Value);
        _temporarySkillOccupiedInstances.UnionWith(source._temporarySkillOccupiedInstances);
    }

    internal void ClearTemporarySkillModes()
    {
        _temporarySkillModes.Clear(); _temporarySkillOccupiedInstances.Clear();
        // A finished battle cannot mint a second allowance by rebinding its state.
        _temporarySkillModesInitialized = true;
    }

    internal Dictionary<string, object> CaptureTemporarySkillModes() => new(StringComparer.Ordinal)
    {
        ["initialized"] = _temporarySkillModesInitialized,
        ["modes"] = _temporarySkillModes.OrderBy(p => p.Key.UnitId.ToString(), StringComparer.Ordinal)
            .ThenBy(p => p.Key.GearSetId.ToString(), StringComparer.Ordinal).Select(p => (object)new Dictionary<string, object>
            { ["unit_id"] = p.Key.UnitId.ToString(), ["gear_set_id"] = p.Key.GearSetId.ToString(), ["mode"] = p.Value.ToString() }).ToList(),
        ["occupied_instances"] = _temporarySkillOccupiedInstances.Select(id => id.ToString()).OrderBy(id => id, StringComparer.Ordinal).Cast<object>().ToList(),
    };
}
