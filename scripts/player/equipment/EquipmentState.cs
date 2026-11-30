using System.Collections.Generic;
using Godot;

public class EquipmentState
{
    private static readonly StringName EmptyStringName = new("");
    private readonly Dictionary<StringName, EquipmentEntryState> _equipped_slots = new();
    private readonly Dictionary<StringName, StringName> _slot_to_entry_slot = new();

    private static bool IsEmpty(StringName value) => value == null || value.IsEmpty;

    internal Dictionary<StringName, EquipmentEntryState>.Enumerator EnumerateEntriesTyped() =>
        _equipped_slots.GetEnumerator();

    public StringName GetEquippedItemId(StringName slot_id)
    {
        var e = GetEntryForSlot(slot_id);
        return e != null ? e.item_id : EmptyStringName;
    }

    public StringName GetEquippedInstanceId(StringName slot_id)
    {
        var e = GetEntryForSlot(slot_id);
        return e != null ? e.instance_id : EmptyStringName;
    }

    public EquipmentInstanceState GetEquippedInstance(StringName slot_id)
    {
        var e = GetEntryForSlot(slot_id);
        return e?.GetEquipmentInstance();
    }

    public EquipmentEntryState GetEntry(StringName entry_slot_id)
    {
        return !IsEmpty(entry_slot_id) && _equipped_slots.TryGetValue(entry_slot_id, out var entry)
            ? entry
            : null;
    }

    public EquipmentEntryState GetEntryForSlot(StringName slot_id)
    {
        var es = ResolveEntrySlotForSlot(slot_id);
        return IsEmpty(es) ? null : GetEntry(es);
    }

    public IReadOnlyList<StringName> GetOccupiedSlotIdsForEntryTyped(StringName entry_slot_id)
    {
        var e = GetEntry(entry_slot_id);
        return e != null ? new List<StringName>(e.occupied_slot_ids) : new List<StringName>();
    }

    public bool SetEquippedEntry(
        StringName entry_slot_id,
        StringName item_id,
        IEnumerable<StringName> occupied,
        EquipmentInstanceState equipment_instance = null
    )
    {
        var ne = entry_slot_id ?? EmptyStringName;
        var ni = item_id ?? EmptyStringName;
        if (!EquipmentRules.IsValidSlot(ne))
            return false;
        if (IsEmpty(ni))
        {
            ClearEntrySlot(ne);
            return true;
        }
        var ei = _normalize_equipment_instance(equipment_instance, ni);
        if (ei == null)
            return false;
        var entry = new EquipmentEntryState();
        if (!entry.SetEquipmentInstance(ei))
            return false;
        entry.occupied_slot_ids = _normalize_occupied_slot_ids(ne, occupied);
        _store_entry(ne, entry);
        return true;
    }

    public void ClearSlot(StringName slot_id)
    {
        var es = ResolveEntrySlotForSlot(slot_id ?? EmptyStringName);
        if (!IsEmpty(es))
            ClearEntrySlot(es);
    }

    public void ClearEntrySlot(StringName entry_slot_id)
    {
        var n = entry_slot_id ?? EmptyStringName;
        var entry = GetEntry(n);
        if (entry != null)
        {
            foreach (var o in entry.occupied_slot_ids)
            {
                var os = o ?? EmptyStringName;
                if (
                    _slot_to_entry_slot.TryGetValue(os, out StringName entrySlot)
                    && entrySlot == n
                )
                    _slot_to_entry_slot.Remove(os);
            }
        }
        _equipped_slots.Remove(n);
    }

    public EquipmentInstanceState PopEquippedInstance(StringName entry_slot_id)
    {
        var ne = entry_slot_id ?? EmptyStringName;
        var entry = GetEntry(ne);
        if (entry == null)
            return null;
        if (IsEmpty(entry.item_id))
        {
            ClearEntrySlot(ne);
            return null;
        }
        var inst = entry.GetEquipmentInstance();
        if (inst == null)
        {
            ClearEntrySlot(ne);
            return null;
        }
        ClearEntrySlot(ne);
        return inst;
    }

    private StringName ResolveEntrySlotForSlot(StringName slot_id)
    {
        var n = slot_id ?? EmptyStringName;
        if (!EquipmentRules.IsValidSlot(n))
            return EmptyStringName;
        return _slot_to_entry_slot.TryGetValue(n, out StringName ev) ? ev : EmptyStringName;
    }

    public StringName GetEntrySlotForSlot(StringName slot_id) =>
        ResolveEntrySlotForSlot(slot_id);

    public IReadOnlyList<StringName> GetEntrySlotIdsTyped()
    {
        var r = new List<StringName>();
        if (_equipped_slots.Count == 0)
            return r;
        foreach (var sid in EquipmentRules.GetAllSlotIdsTyped())
        {
            if (_equipped_slots.TryGetValue(sid, out var e) && e != null && !e.IsEmpty())
                r.Add(sid);
        }
        return r;
    }

    public IReadOnlyList<StringName> GetFilledSlotIdsTyped()
    {
        var r = new List<StringName>();
        if (_slot_to_entry_slot.Count == 0)
            return r;
        foreach (var sid in EquipmentRules.GetAllSlotIdsTyped())
            if (!IsEmpty(ResolveEntrySlotForSlot(sid)))
                r.Add(sid);
        return r;
    }

    public int GetEquippedCount() => GetEntrySlotIdsTyped().Count;

    public EquipmentState DuplicateState()
    {
        var state = new EquipmentState();
        if (_equipped_slots.Count == 0)
            return state;
        foreach (StringName entrySlotId in EquipmentRules.GetAllSlotIdsTyped())
        {
            if (!_equipped_slots.TryGetValue(entrySlotId, out var sourceEntry) || sourceEntry == null || sourceEntry.IsEmpty())
                continue;
            EquipmentEntryState entry = sourceEntry.DuplicateState();
            if (entry == null || entry.IsEmpty())
                continue;
            state._equipped_slots[entrySlotId] = entry;
            state._register_entry_slots(entrySlotId, entry);
        }
        return state;
    }

    internal EquipmentState DuplicateForMutationSnapshotExact()
    {
        EquipmentState state = new();
        foreach ((StringName slotId, EquipmentEntryState entry) in _equipped_slots)
        {
            state._equipped_slots[slotId] = entry?.DuplicateForMutationSnapshotExact();
        }
        foreach ((StringName slotId, StringName entrySlotId) in _slot_to_entry_slot)
            state._slot_to_entry_slot[slotId] = entrySlotId;
        return state;
    }

    internal IReadOnlyDictionary<StringName, EquipmentEntryState>
        CaptureEquippedSlotsForMutationSnapshotExact() =>
        new Dictionary<StringName, EquipmentEntryState>(_equipped_slots);

    internal IReadOnlyDictionary<StringName, StringName>
        CaptureSlotMappingForMutationSnapshotExact() =>
        new Dictionary<StringName, StringName>(_slot_to_entry_slot);

    public EquipmentState DuplicateWithoutOccupiedSlots(
        IEnumerable<StringName> occupiedSlotIds
    )
    {
        EquipmentState state = DuplicateState();
        var displacedEntrySlotIds = new HashSet<StringName>();
        foreach (StringName rawSlotId in occupiedSlotIds ?? System.Array.Empty<StringName>())
        {
            StringName slotId = rawSlotId ?? EmptyStringName;
            StringName entrySlotId = state.ResolveEntrySlotForSlot(slotId);
            if (!IsEmpty(entrySlotId))
                displacedEntrySlotIds.Add(entrySlotId);
        }
        foreach (StringName entrySlotId in displacedEntrySlotIds)
            state.ClearEntrySlot(entrySlotId);
        return state;
    }

    public Godot.Collections.Dictionary ToDictionary()
    {
        var sd = new Godot.Collections.Dictionary();
        foreach (var es in GetEntrySlotIdsTyped())
        {
            var e = GetEntry(es);
            if (e != null)
                sd[es.ToString()] = e.ToDictionary();
        }
        return new Godot.Collections.Dictionary { { "equipped_slots", sd } };
    }

    public static EquipmentState FromDictionary(Godot.Collections.Dictionary data)
    {
        if (data == null)
            return null;
        if (data.Count != 1 || !data.ContainsKey("equipped_slots"))
            return null;
        var sd = data["equipped_slots"];
        if (sd.VariantType != Variant.Type.Dictionary)
            return null;
        var sdd = sd.AsGodotDictionary();
        var state = new EquipmentState();
        var seenEntries = new HashSet<StringName>();
        var usedOccupiedSlots = new HashSet<StringName>();
        foreach (var key in sdd.Keys)
        {
            if (key.VariantType != Variant.Type.String)
                return null;
            string slotText = key.AsString().StripEdges();
            if (slotText.Length == 0)
                return null;
            var slot_id = new StringName(slotText);
            if (
                !EquipmentRules.IsValidSlot(slot_id)
                || !seenEntries.Add(slot_id)
            )
                return null;
            var entryValue = sdd[key];
            if (entryValue.VariantType != Variant.Type.Dictionary)
                return null;
            var entry = EquipmentEntryState.FromDictionary(entryValue.AsGodotDictionary());
            if (entry == null || entry.IsEmpty())
                return null;
            bool hasSlot = false;
            foreach (var os in entry.occupied_slot_ids)
                if (ProgressionDataUtils.to_string_name(os) == slot_id)
                {
                    hasSlot = true;
                    break;
                }
            if (!hasSlot)
                return null;
            foreach (var os in entry.occupied_slot_ids)
            {
                var osn = ProgressionDataUtils.to_string_name(os);
                if (!usedOccupiedSlots.Add(osn))
                    return null;
            }
            state._equipped_slots[slot_id] = entry;
            state._register_entry_slots(slot_id, entry);
        }
        return state;
    }

    private List<StringName> _normalize_occupied_slot_ids(
        StringName entry_slot_id,
        IEnumerable<StringName> occupied
    )
    {
        var validated = new List<StringName>();
        var seen = new HashSet<StringName>();
        if (occupied != null)
        {
            foreach (var rs in occupied)
            {
                var sid = rs ?? EmptyStringName;
                if (!EquipmentRules.IsValidSlot(sid) || !seen.Add(sid))
                    continue;
                validated.Add(sid);
            }
        }
        if (validated.Count == 0)
            validated.Add(entry_slot_id);
        else if (!seen.Contains(entry_slot_id))
            validated.Insert(0, entry_slot_id);
        return validated;
    }

    private EquipmentInstanceState _normalize_equipment_instance(
        EquipmentInstanceState equipment_instance,
        StringName item_id
    )
    {
        if (equipment_instance == null)
            return null;
        var ni = item_id ?? EmptyStringName;
        return equipment_instance.item_id == ni ? equipment_instance.DuplicateState() : null;
    }

    private void _store_entry(StringName entry_slot_id, EquipmentEntryState entry)
    {
        var n = entry_slot_id ?? EmptyStringName;
        ClearEntrySlot(n);
        var ne = _normalize_entry_object(entry);
        if (ne == null)
            return;
        foreach (var os in ne.occupied_slot_ids)
        {
            var osn = os ?? EmptyStringName;
            if (
                _slot_to_entry_slot.TryGetValue(osn, out StringName existingEntry)
                && existingEntry != n
            )
                ClearEntrySlot(existingEntry);
        }
        _equipped_slots[n] = ne;
        _register_entry_slots(n, ne);
    }

    private void _register_entry_slots(StringName entry_slot_id, EquipmentEntryState entry)
    {
        if (entry == null)
            return;
        _slot_to_entry_slot[entry_slot_id] = entry_slot_id;
        foreach (var os in entry.occupied_slot_ids)
            _slot_to_entry_slot[os ?? EmptyStringName] = entry_slot_id;
    }

    private static EquipmentEntryState _normalize_entry_object(EquipmentEntryState entry)
    {
        return entry == null || entry.IsEmpty() ? null : entry;
    }
}
