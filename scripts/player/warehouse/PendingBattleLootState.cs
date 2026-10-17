using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal enum PendingBattleLootOriginKind
{
    Unknown = 0,
    BattleLoot,
    DeathSalvage,
}

// 战后待领取的一条物品：战斗掉落的堆叠/装备实例，或阵亡队员身上取下的装备实例。
// 装备条目始终携带已具有稳定 instance_id 的完整实例；对外只给 detached 副本。
internal sealed class PendingBattleLootEntryState
{
    private static readonly string[] PayloadFields =
    {
        "entry_id",
        "origin_kind",
        "origin_id",
        "origin_label",
        "item_id",
        "quantity",
        "equipment_instance",
    };

    private const string OriginBattleLoot = "battle_loot";
    private const string OriginDeathSalvage = "death_salvage";

    private readonly EquipmentInstanceState _equipmentInstance;

    private PendingBattleLootEntryState(
        StringName entryId,
        PendingBattleLootOriginKind originKind,
        StringName originId,
        string originLabel,
        StringName itemId,
        int quantity,
        EquipmentInstanceState equipmentInstance
    )
    {
        EntryId = entryId;
        OriginKind = originKind;
        OriginId = originId;
        OriginLabel = originLabel;
        ItemId = itemId;
        Quantity = quantity;
        _equipmentInstance = equipmentInstance;
    }

    internal StringName EntryId { get; }
    internal PendingBattleLootOriginKind OriginKind { get; }
    internal StringName OriginId { get; }
    internal string OriginLabel { get; }
    internal StringName ItemId { get; }
    internal int Quantity { get; }
    internal bool IsEquipmentInstance => _equipmentInstance != null;
    internal StringName EquipmentInstanceId => _equipmentInstance?.instance_id ?? new StringName("");

    internal EquipmentInstanceState DuplicateEquipmentInstance() =>
        _equipmentInstance?.DuplicateState();

    internal static PendingBattleLootEntryState CreateStack(
        StringName entryId,
        PendingBattleLootOriginKind originKind,
        StringName originId,
        string originLabel,
        StringName itemId,
        int quantity
    ) => Create(entryId, originKind, originId, originLabel, itemId, quantity, null);

    internal static PendingBattleLootEntryState CreateEquipment(
        StringName entryId,
        PendingBattleLootOriginKind originKind,
        StringName originId,
        string originLabel,
        EquipmentInstanceState equipmentInstance
    ) =>
        Create(
            entryId,
            originKind,
            originId,
            originLabel,
            equipmentInstance?.item_id ?? new StringName(""),
            1,
            equipmentInstance
        );

    private static PendingBattleLootEntryState Create(
        StringName entryId,
        PendingBattleLootOriginKind originKind,
        StringName originId,
        string originLabel,
        StringName itemId,
        int quantity,
        EquipmentInstanceState equipmentInstance
    )
    {
        StringName normalizedEntryId = ProgressionDataUtils.to_string_name(entryId);
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        string normalizedLabel = (originLabel ?? "").StripEdges();
        EquipmentInstanceState instance = equipmentInstance?.DuplicateState();
        if (
            normalizedEntryId == ""
            || originKind == PendingBattleLootOriginKind.Unknown
            || normalizedLabel.Length == 0
            || normalizedItemId == ""
            || quantity <= 0
        )
            return null;
        if (originKind == PendingBattleLootOriginKind.DeathSalvage && (instance == null || originId == ""))
            return null;
        if (
            instance != null
            && (quantity != 1 || instance.instance_id == "" || instance.item_id != normalizedItemId)
        )
            return null;
        return new PendingBattleLootEntryState(
            normalizedEntryId,
            originKind,
            ProgressionDataUtils.to_string_name(originId),
            normalizedLabel,
            normalizedItemId,
            quantity,
            instance
        );
    }

    internal PendingBattleLootEntryState Duplicate() =>
        new(EntryId, OriginKind, OriginId, OriginLabel, ItemId, Quantity, _equipmentInstance?.DuplicateState());

    internal Dictionary<string, object> BuildSaveSnapshotPlain() =>
        new(StringComparer.Ordinal)
        {
            ["entry_id"] = EntryId.ToString(),
            ["origin_kind"] = ToWireValue(OriginKind),
            ["origin_id"] = OriginId.ToString(),
            ["origin_label"] = OriginLabel,
            ["item_id"] = ItemId.ToString(),
            ["quantity"] = Quantity,
            ["equipment_instance"] = _equipmentInstance != null
                ? _equipmentInstance.BuildSaveSnapshotPlain()
                : new Dictionary<string, object>(StringComparer.Ordinal),
        };

    internal static PendingBattleLootEntryState FromPayload(
        Godot.Collections.Dictionary payload,
        out string failureReason
    )
    {
        failureReason = "";
        if (payload == null || !PendingBattleLootState.HasExactFields(payload, PayloadFields))
        {
            failureReason = "entry: field set does not match the current schema";
            return null;
        }
        if (
            !PendingBattleLootState.TryReadString(payload, "entry_id", out string entryId)
            || !PendingBattleLootState.TryReadString(payload, "origin_kind", out string originKindText)
            || !PendingBattleLootState.TryReadString(payload, "origin_id", out string originId)
            || !PendingBattleLootState.TryReadString(payload, "origin_label", out string originLabel)
            || !PendingBattleLootState.TryReadString(payload, "item_id", out string itemId)
        )
        {
            failureReason = "entry: string fields are malformed";
            return null;
        }
        if (payload["quantity"].VariantType != Variant.Type.Int)
        {
            failureReason = "entry.quantity: expected an int";
            return null;
        }
        if (payload["equipment_instance"].VariantType != Variant.Type.Dictionary)
        {
            failureReason = "entry.equipment_instance: expected a dictionary";
            return null;
        }
        Godot.Collections.Dictionary instancePayload =
            payload["equipment_instance"].AsGodotDictionary();
        EquipmentInstanceState instance = null;
        if (instancePayload.Count > 0)
        {
            instance = EquipmentInstanceState.FromDictionary(instancePayload);
            if (instance == null)
            {
                failureReason = $"entry '{entryId}': equipment_instance decode failed";
                return null;
            }
        }
        PendingBattleLootEntryState entry = Create(
            entryId,
            ToOriginKind(originKindText),
            originId,
            originLabel,
            itemId,
            payload["quantity"].AsInt32(),
            instance
        );
        if (entry == null)
            failureReason = $"entry '{entryId}': values violate the pending loot contract";
        return entry;
    }

    private static string ToWireValue(PendingBattleLootOriginKind kind) =>
        kind switch
        {
            PendingBattleLootOriginKind.BattleLoot => OriginBattleLoot,
            PendingBattleLootOriginKind.DeathSalvage => OriginDeathSalvage,
            _ => "",
        };

    private static PendingBattleLootOriginKind ToOriginKind(string value) =>
        value switch
        {
            OriginBattleLoot => PendingBattleLootOriginKind.BattleLoot,
            OriginDeathSalvage => PendingBattleLootOriginKind.DeathSalvage,
            _ => PendingBattleLootOriginKind.Unknown,
        };
}

// 一场战斗结算后等待玩家在结算窗口中选择的物品批次；属于 Party 存档图。
// 同一时间最多一批；空字典编码表示没有待领取批次。
internal sealed class PendingBattleLootState
{
    private static readonly string[] PayloadFields = { "battle_label", "entries" };

    private PendingBattleLootState(string battleLabel, IReadOnlyList<PendingBattleLootEntryState> entries)
    {
        BattleLabel = battleLabel;
        Entries = entries;
    }

    internal string BattleLabel { get; }
    internal IReadOnlyList<PendingBattleLootEntryState> Entries { get; }

    internal static PendingBattleLootState Create(
        string battleLabel,
        IEnumerable<PendingBattleLootEntryState> entries
    )
    {
        string normalizedLabel = (battleLabel ?? "").StripEdges();
        if (normalizedLabel.Length == 0)
            return null;
        var copied = new List<PendingBattleLootEntryState>();
        var entryIds = new HashSet<StringName>();
        var instanceIds = new HashSet<StringName>();
        foreach (PendingBattleLootEntryState entry in entries ?? Array.Empty<PendingBattleLootEntryState>())
        {
            if (entry == null || !entryIds.Add(entry.EntryId))
                return null;
            if (entry.IsEquipmentInstance && !instanceIds.Add(entry.EquipmentInstanceId))
                return null;
            copied.Add(entry.Duplicate());
        }
        return new PendingBattleLootState(normalizedLabel, new ReadOnlyCollection<PendingBattleLootEntryState>(copied));
    }

    internal PendingBattleLootState Duplicate() => Create(BattleLabel, Entries);

    internal PendingBattleLootEntryState FindEntry(StringName entryId)
    {
        foreach (PendingBattleLootEntryState entry in Entries)
        {
            if (entry.EntryId == entryId)
                return entry;
        }
        return null;
    }

    internal Dictionary<string, object> BuildSaveSnapshotPlain()
    {
        var entries = new List<object>();
        foreach (PendingBattleLootEntryState entry in Entries)
            entries.Add(entry.BuildSaveSnapshotPlain());
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["battle_label"] = BattleLabel,
            ["entries"] = entries,
        };
    }

    internal static bool TryFromPayload(
        Variant rawValue,
        out PendingBattleLootState state,
        out string failureReason
    )
    {
        state = null;
        failureReason = "";
        if (rawValue.VariantType != Variant.Type.Dictionary)
        {
            failureReason = "pending_battle_loot: expected a dictionary";
            return false;
        }
        Godot.Collections.Dictionary payload = rawValue.AsGodotDictionary();
        if (payload.Count == 0)
            return true;
        if (!HasExactFields(payload, PayloadFields))
        {
            failureReason = "pending_battle_loot: field set does not match the current schema";
            return false;
        }
        if (!TryReadString(payload, "battle_label", out string battleLabel))
        {
            failureReason = "pending_battle_loot.battle_label: expected a string";
            return false;
        }
        if (payload["entries"].VariantType != Variant.Type.Array)
        {
            failureReason = "pending_battle_loot.entries: expected an array";
            return false;
        }
        var entries = new List<PendingBattleLootEntryState>();
        foreach (Variant entryValue in payload["entries"].AsGodotArray())
        {
            if (entryValue.VariantType != Variant.Type.Dictionary)
            {
                failureReason = "pending_battle_loot.entries: entry is not a dictionary";
                return false;
            }
            PendingBattleLootEntryState entry = PendingBattleLootEntryState.FromPayload(
                entryValue.AsGodotDictionary(),
                out string entryFailure
            );
            if (entry == null)
            {
                failureReason = $"pending_battle_loot.{entryFailure}";
                return false;
            }
            entries.Add(entry);
        }
        state = Create(battleLabel, entries);
        if (state == null)
        {
            failureReason = "pending_battle_loot: duplicate entry or instance ids, or empty label";
            return false;
        }
        return true;
    }

    internal static bool HasExactFields(Godot.Collections.Dictionary payload, IReadOnlyCollection<string> fields)
    {
        if (payload == null || payload.Count != fields.Count)
            return false;
        foreach (string field in fields)
        {
            if (!payload.ContainsKey(field))
                return false;
        }
        return true;
    }

    internal static bool TryReadString(Godot.Collections.Dictionary payload, string key, out string value)
    {
        value = "";
        if (payload == null || !payload.ContainsKey(key))
            return false;
        Variant raw = payload[key];
        if (raw.VariantType != Variant.Type.String && raw.VariantType != Variant.Type.StringName)
            return false;
        value = raw.AsString();
        return true;
    }
}
