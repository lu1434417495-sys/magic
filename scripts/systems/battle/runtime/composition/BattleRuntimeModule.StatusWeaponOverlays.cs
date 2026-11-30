using System.Collections.Generic;
using System.Text;
using Godot;

public sealed partial class BattleRuntimeModule
{
    // A derived refresh cache, never a gameplay state or save/clone owner.
    private readonly Dictionary<StringName, string> _statusWeaponOverlaySignatures = new();

    private void ResetStatusWeaponOverlays() => _statusWeaponOverlaySignatures.Clear();

    private void ReconcileStatusWeaponOverlays()
    {
        if (_state == null || _unit_factory == null) return;
        var candidates = new List<EquipmentAbilityBindingDefinition>();
        foreach (EquipmentAbilityBindingDefinition binding in GetEquipmentAbilityBindingIndexTyped().Values)
            if (binding?.GetProfiles<EquipmentWeaponProfileOverlayDefinition>().Count > 0 && binding.ActivationStatusId != "") candidates.Add(binding);
        if (candidates.Count == 0) return;
        candidates.Sort((left, right) => string.CompareOrdinal(left.BindingId.ToString(), right.BindingId.ToString()));
        var present = new HashSet<StringName>();
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
        {
            present.Add(unit.unit_id);
            var signature = new StringBuilder();
            foreach (EquipmentAbilityBindingDefinition binding in candidates)
                if (EquipmentWeaponProfileOverlayService.RequirementsMet(unit, binding)
                    && EquipmentWeaponProfileOverlayService.HasOwnedActivation(unit, binding))
                    signature.Append(binding.BindingId).Append(';');
            string current = signature.ToString();
            if (!_statusWeaponOverlaySignatures.TryGetValue(unit.unit_id, out string previous))
            {
                _statusWeaponOverlaySignatures[unit.unit_id] = current;
                if (current == "")
                    continue;
            }
            else if (previous == current)
            {
                continue;
            }
            else
            {
                _statusWeaponOverlaySignatures[unit.unit_id] = current;
            }
            // This rebuilds only weapon projection and cannot recurse into the
            // equipment lifecycle reconciliation that calls this method.
            _unit_factory.RefreshWeaponProjection(unit);
            CurrentEquipmentEventBatch?.AddChangedUnitId(unit.unit_id);
        }
        foreach (StringName id in new List<StringName>(_statusWeaponOverlaySignatures.Keys))
            if (!present.Contains(id)) _statusWeaponOverlaySignatures.Remove(id);
    }
}
