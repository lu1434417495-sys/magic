using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    [Flags]
    internal enum BindingCapability
    {
        None = 0,
        MitigationAura = 1 << 0,
        CheckAura = 1 << 1,
        TemporaryHp = 1 << 2,
        SaveModifier = 1 << 3,
        SpellAbsorption = 1 << 4,
        IncomingConversion = 1 << 5,
        ImmunityRecovery = 1 << 6,
        SequentialDamage = 1 << 7,
        ChargeAbsorption = 1 << 8,
    }

    internal delegate IReadOnlyList<ActiveEquipmentAbilityBinding> ActiveBindingQuery(
        BattleUnitState unit,
        BindingCapability capabilityMask = BindingCapability.None,
        EquipmentAbilityTriggerKind? trigger = null,
        List<ActiveEquipmentAbilityBinding> destination = null
    );

    internal sealed class ActiveBindingIndex
    {
        internal static readonly ActiveBindingIndex Empty = new(null);
        private readonly Dictionary<StringName, IndexedBinding> _equipmentBindings;
        private readonly IndexedBinding[] _statusActivatedBindings;

        internal ActiveBindingIndex(
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
        )
        {
            var definitions = new Dictionary<StringName, EquipmentAbilityBindingDefinition>();
            if (bindings != null)
            {
                foreach ((StringName id, EquipmentAbilityBindingDefinition binding) in bindings)
                {
                    if (id?.IsEmpty == false && binding?.BindingId?.IsEmpty == false)
                        definitions[binding.BindingId] = binding;
                }
            }
            Definitions = new ReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>(definitions);

            _equipmentBindings = new Dictionary<StringName, IndexedBinding>(definitions.Count);
            var statusBindings = new List<IndexedBinding>();
            foreach (EquipmentAbilityBindingDefinition binding in definitions.Values)
            {
                var indexed = new IndexedBinding(binding);
                if (indexed.StatusEquipmentId == null)
                    _equipmentBindings.Add(binding.BindingId, indexed);
                else
                {
                    statusBindings.Add(indexed);
                    HasStatusActivatedSequentialDamageCapability |= indexed.Matches(
                        BindingCapability.SequentialDamage,
                        0
                    );
                }
            }
            _statusActivatedBindings = statusBindings.ToArray();
        }

        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Definitions { get; }
        internal bool HasStatusActivatedSequentialDamageCapability { get; }

        internal bool Collect(
            BattleUnitState unit,
            ref List<ActiveEquipmentAbilityBinding> destination,
            BindingCapability capabilityMask,
            EquipmentAbilityTriggerKind? trigger,
            bool stopAtFirst
        )
        {
            if (unit == null || Definitions.Count == 0)
                return false;

            uint triggerMask = trigger.HasValue ? 1u << (int)trigger.Value : 0;
            BattleEquipmentAbilitySourceListReadView sources = unit.GetEquipmentAbilitySourcesReadViewTyped();
            for (int sourceIndex = 0; sourceIndex < sources.Count; sourceIndex++)
            {
                BattleEquipmentAbilitySourceReadView source = sources[sourceIndex];
                BattleEquipmentAbilityIdReadView abilityIds = source?.AbilityIds;
                if (abilityIds == null)
                    continue;

                for (int abilityIndex = 0; abilityIndex < abilityIds.Count; abilityIndex++)
                {
                    StringName id = abilityIds[abilityIndex];
                    if (id?.IsEmpty != false
                        || !_equipmentBindings.TryGetValue(id, out IndexedBinding binding)
                        || !binding.Matches(capabilityMask, triggerMask))
                        continue;
                    if (stopAtFirst)
                        return true;
                    (destination ??= new(2)).Add(binding.Activate(source));
                }
            }

            if (_statusActivatedBindings.Length > 0 && unit.GetStatusEffectCountTyped() != 0)
            {
                foreach (IndexedBinding binding in _statusActivatedBindings)
                {
                    if (!binding.Matches(capabilityMask, triggerMask) || !binding.IsStatusActive(unit))
                        continue;
                    if (stopAtFirst)
                        return true;
                    (destination ??= new(2)).Add(binding.Activate(
                        new BattleEquipmentAbilitySourceReadView(
                            unit.unit_id,
                            binding.OrdinalId,
                            binding.StatusEquipmentId,
                            binding.StatusAbilityIds
                        )
                    ));
                }
            }

            if (destination?.Count > 1)
                destination.Sort(CompareActiveBindings);
            return destination?.Count > 0;
        }

        private static int CompareActiveBindings(
            ActiveEquipmentAbilityBinding left,
            ActiveEquipmentAbilityBinding right
        )
        {
            int priority = left.Priority.CompareTo(right.Priority);
            return priority != 0 ? priority : string.CompareOrdinal(left.OrdinalId, right.OrdinalId);
        }

        private readonly struct IndexedBinding
        {
            private readonly EquipmentAbilityBindingDefinition _definition;
            private readonly int _priority;
            private readonly BindingCapability _capabilities;
            private readonly uint _triggers;

            internal IndexedBinding(EquipmentAbilityBindingDefinition definition)
            {
                _definition = definition;
                OrdinalId = definition.BindingId.ToString();
                if (definition.ActivationStatusId?.IsEmpty == false)
                {
                    StatusEquipmentId = new StringName($"battle_status:{definition.ActivationStatusId}");
                    StatusAbilityIds = new BattleEquipmentAbilityIdReadView(new List<StringName> { definition.BindingId });
                }

                foreach (EquipmentAbilityReactionDefinition reaction in
                    definition.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
                {
                    if (reaction == null)
                        continue;
                    if (_triggers == 0 || reaction.Priority < _priority)
                        _priority = reaction.Priority;
                    _triggers |= 1u << (int)reaction.Trigger;
                }

                if (definition.GetProfiles<EquipmentMitigationAuraDefinition>().Count > 0)
                    _capabilities |= BindingCapability.MitigationAura;
                if (definition.GetProfiles<EquipmentCheckAuraDefinition>().Count > 0)
                    _capabilities |= BindingCapability.CheckAura;
                if (definition.GetProfiles<EquipmentTemporaryHitPointDefinition>().Count > 0)
                    _capabilities |= BindingCapability.TemporaryHp;
                if (definition.GetProfiles<EquipmentSaveModifierDefinition>().Count > 0)
                    _capabilities |= BindingCapability.SaveModifier;
                if (definition.GetProfiles<EquipmentSpellAbsorptionProfileDefinition>().Count > 0)
                    _capabilities |= BindingCapability.SpellAbsorption;
                if (definition.GetProfiles<EquipmentIncomingDamageConversionDefinition>().Count > 0)
                    _capabilities |= BindingCapability.IncomingConversion;
                if (definition.GetProfiles<EquipmentImmunityRecoveryDefinition>().Count > 0)
                    _capabilities |= BindingCapability.ImmunityRecovery;

                IReadOnlyList<EquipmentChargeProfileDefinition> charges =
                    definition.GetProfiles<EquipmentChargeProfileDefinition>();
                if (charges.Count > 0
                    || definition.GetProfiles<EquipmentMeleeBurstDefinition>().Count > 0
                    || definition.GetProfiles<EquipmentDamageResonanceDefinition>().Count > 0
                    || definition.GetProfiles<EquipmentNormalWeaponHitBonusDefinition>().Count > 0)
                    _capabilities |= BindingCapability.SequentialDamage;
                foreach (EquipmentChargeProfileDefinition charge in charges)
                {
                    if (charge?.AbsorbChanceBasisPoints > 0)
                    {
                        _capabilities |= BindingCapability.ChargeAbsorption;
                        break;
                    }
                }
            }

            internal string OrdinalId { get; }
            internal StringName StatusEquipmentId { get; }
            internal BattleEquipmentAbilityIdReadView StatusAbilityIds { get; }

            internal bool Matches(BindingCapability capabilities, uint triggerMask) =>
                (capabilities == BindingCapability.None || (_capabilities & capabilities) != 0)
                && (triggerMask == 0 || (_triggers & triggerMask) != 0);

            internal bool IsStatusActive(BattleUnitState unit)
            {
                if (!unit.HasStatusEffect(_definition.ActivationStatusId))
                    return false;
                if (_definition.RequiredEffectiveTraitIds.Count > 0)
                    foreach (StringName id in _definition.RequiredEffectiveTraitIds)
                        if (!unit.HasEffectiveTrait(id))
                            return false;
                if (_definition.ExcludedEffectiveTraitIds.Count > 0)
                    foreach (StringName id in _definition.ExcludedEffectiveTraitIds)
                        if (unit.HasEffectiveTrait(id))
                            return false;
                return true;
            }

            internal ActiveEquipmentAbilityBinding Activate(BattleEquipmentAbilitySourceReadView source) =>
                new(source, _definition) { Priority = _priority, OrdinalId = OrdinalId };
        }
    }
}
