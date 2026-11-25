using System;
using System.Linq;
using Godot;

// Opt-in bridge for native presentation runners that need production-owned weapon activation.
// Low-level fixtures may continue to install synthetic projections without being changed globally.
internal static class NativePresentationEquipmentFixture
{
    internal static void EquipAuthoredWeapon(
        GameRuntimeFacade runtime,
        BattleUnitState unit,
        StringName memberId,
        StringName itemId
    )
    {
        if (runtime == null)
            throw new ArgumentNullException(nameof(runtime));
        if (unit == null)
            throw new ArgumentNullException(nameof(unit));
        if (memberId == "")
            throw new ArgumentException("Native presentation equipment requires a member id.", nameof(memberId));
        if (!runtime.GetItemDefsTyped().TryGetValue(itemId, out ItemDefinition item))
            throw new InvalidOperationException($"Authored presentation weapon '{itemId}' is missing.");

        StringName[] entrySlots = item.GetEquipmentSlotIdsTyped().ToArray();
        if (entrySlots.Length == 0)
            throw new InvalidOperationException($"Authored presentation weapon '{itemId}' has no equipment slot.");
        StringName entrySlot = entrySlots[0];
        StringName[] occupiedSlots = item.GetFinalOccupiedSlotIdsTyped(entrySlot).ToArray();

        var equipment = new EquipmentState();
        bool equipped = equipment.SetEquippedEntry(
            entrySlot,
            itemId,
            occupiedSlots,
            EquipmentInstanceState.CreateInstance(itemId, $"native-presentation:{memberId}:{itemId}")
        );
        if (!equipped)
            throw new InvalidOperationException($"Could not equip authored presentation weapon '{itemId}'.");

        var member = new PartyMemberState
        {
            member_id = memberId,
            display_name = unit.display_name,
            progression = new UnitProgress { unit_id = memberId, character_level = 1 },
            equipment_state = equipment,
        };
        PartyState party = runtime.GetPartyState()
            ?? throw new InvalidOperationException("Native presentation runtime has no party state.");
        party.SetMemberState(member);
        if (!party.active_member_ids.Contains(memberId))
            party.active_member_ids.Add(memberId);

        unit.source_member_id = memberId;
        unit.SetEquipmentView(equipment);
        runtime.GetBattleRuntime()._unit_factory.RefreshWeaponProjection(unit);

        BattleUnitWeaponProjectionReadView projection = unit.GetWeaponProjectionReadViewTyped();
        if (projection.Values.ItemId != itemId)
            throw new InvalidOperationException(
                $"Runtime did not activate authored presentation weapon '{itemId}' for '{memberId}'."
            );
    }
}
