using System;
using System.Collections;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public enum EquipmentAbilitySourceKind
{
    Unknown = 0,
    PlayerPersistentEquipment,
    EnemyBattleOnlyEquipment,
    PlayerPersistentGearSetThreshold,
    BattleStatusDerived,
}

public sealed class BattleEquipmentAbilitySourceState
{
    private static readonly StringName EmptyStringName = new("");
    private static readonly StringName SourceKindPlayerPersistentEquipment =
        "player_persistent_equipment";
    private static readonly StringName SourceKindPlayerPersistentGearSetThreshold =
        "player_persistent_gear_set_threshold";
    private static readonly StringName SourceKindEnemyBattleOnlyEquipment =
        "enemy_battle_only_equipment";
    private static readonly StringName SourceKindBattleStatusDerived =
        "battle_status_derived";

    private static bool IsEmpty(StringName value) => value == null || value.IsEmpty;

    private static readonly string[] RequiredFields =
    {
        "effective_instance_key",
        "equipment_def_id",
        "source_equipment_instance_id",
        "gear_set_id",
        "source_kind",
        "ability_ids",
    };

    public StringName EffectiveInstanceKey { get; set; } = EmptyStringName;
    public StringName EquipmentDefId { get; set; } = EmptyStringName;
    public StringName SourceEquipmentInstanceId { get; set; } = EmptyStringName;
    public StringName GearSetId { get; set; } = EmptyStringName;
    public EquipmentAbilitySourceKind SourceKind { get; set; } =
        EquipmentAbilitySourceKind.Unknown;
    public List<StringName> AbilityIds { get; set; } = new();

    public BattleEquipmentAbilitySourceState DuplicateState()
    {
        return new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = EffectiveInstanceKey,
            EquipmentDefId = EquipmentDefId,
            SourceEquipmentInstanceId = SourceEquipmentInstanceId,
            GearSetId = GearSetId,
            SourceKind = SourceKind,
            AbilityIds = new List<StringName>(AbilityIds ?? new List<StringName>()),
        };
    }

    internal GDictionary ToDictionary()
    {
        return new GDictionary
        {
            ["effective_instance_key"] = EffectiveInstanceKey.ToString(),
            ["equipment_def_id"] = EquipmentDefId.ToString(),
            ["source_equipment_instance_id"] = SourceEquipmentInstanceId.ToString(),
            ["gear_set_id"] = GearSetId.ToString(),
            ["source_kind"] = ToStringName(SourceKind).ToString(),
            ["ability_ids"] = AbilityIdsToPayloadArray(AbilityIds),
        };
    }

    internal static BattleEquipmentAbilitySourceState FromDictionary(GDictionary payload)
    {
        if (!IsValidPayload(payload))
            return null;

        return new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = ToStringName(payload["effective_instance_key"]),
            EquipmentDefId = ToStringName(payload["equipment_def_id"]),
            SourceEquipmentInstanceId = ToStringName(payload["source_equipment_instance_id"]),
            GearSetId = ToStringName(payload["gear_set_id"]),
            SourceKind = ToSourceKind(ToStringName(payload["source_kind"])),
            AbilityIds = AbilityIdsFromPayloadArray(payload["ability_ids"].AsGodotArray()),
        };
    }

    internal static StringName ToStringName(EquipmentAbilitySourceKind kind)
    {
        return kind switch
        {
            EquipmentAbilitySourceKind.PlayerPersistentEquipment =>
                SourceKindPlayerPersistentEquipment,
            EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold =>
                SourceKindPlayerPersistentGearSetThreshold,
            EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment =>
                SourceKindEnemyBattleOnlyEquipment,
            EquipmentAbilitySourceKind.BattleStatusDerived =>
                SourceKindBattleStatusDerived,
            _ => EmptyStringName,
        };
    }

    internal static EquipmentAbilitySourceKind ToSourceKind(StringName value)
    {
        if (value == SourceKindPlayerPersistentEquipment)
            return EquipmentAbilitySourceKind.PlayerPersistentEquipment;
        if (value == SourceKindPlayerPersistentGearSetThreshold)
            return EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold;
        if (value == SourceKindEnemyBattleOnlyEquipment)
            return EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment;
        if (value == SourceKindBattleStatusDerived)
            return EquipmentAbilitySourceKind.BattleStatusDerived;
        return EquipmentAbilitySourceKind.Unknown;
    }

    private static bool IsValidPayload(GDictionary payload)
    {
        if (payload == null || payload.Count != RequiredFields.Length)
            return false;
        foreach (string fieldName in RequiredFields)
            if (!payload.ContainsKey(fieldName))
                return false;
        foreach (Variant rawKey in payload.Keys)
            if (rawKey.VariantType != Variant.Type.String || !ContainsField(rawKey.AsString()))
                return false;

        foreach (
            string fieldName in new[]
            {
                "effective_instance_key",
                "equipment_def_id",
                "source_equipment_instance_id",
                "gear_set_id",
                "source_kind",
            }
        )
        {
            if (!IsStringNameField(payload, fieldName))
                return false;
        }

        if (payload["ability_ids"].VariantType != Variant.Type.Array)
            return false;

        StringName effectiveInstanceKey = ToStringName(payload["effective_instance_key"]);
        StringName equipmentDefId = ToStringName(payload["equipment_def_id"]);
        StringName sourceEquipmentInstanceId = ToStringName(
            payload["source_equipment_instance_id"]
        );
        StringName gearSetId = ToStringName(payload["gear_set_id"]);
        EquipmentAbilitySourceKind sourceKind = ToSourceKind(ToStringName(payload["source_kind"]));
        List<StringName> abilityIds = AbilityIdsFromPayloadArray(
            payload["ability_ids"].AsGodotArray()
        );

        if (IsEmpty(effectiveInstanceKey) || IsEmpty(equipmentDefId))
            return false;
        if (sourceKind == EquipmentAbilitySourceKind.Unknown)
            return false;
        if (abilityIds == null || abilityIds.Count == 0)
            return false;
        if (
            sourceKind
                is EquipmentAbilitySourceKind.PlayerPersistentEquipment
                    or EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold
            && IsEmpty(sourceEquipmentInstanceId)
        )
            return false;
        if (
            sourceKind == EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold
                ? IsEmpty(gearSetId)
                : !IsEmpty(gearSetId)
        )
            return false;
        if (
            sourceKind
                is EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment
                    or EquipmentAbilitySourceKind.BattleStatusDerived
            && !IsEmpty(sourceEquipmentInstanceId)
        )
            return false;

        return true;
    }

    private static GArray AbilityIdsToPayloadArray(IEnumerable<StringName> abilityIds)
    {
        GArray result = new();
        if (abilityIds == null)
            return result;
        foreach (StringName abilityId in abilityIds)
        {
            if (!IsEmpty(abilityId))
                result.Add(abilityId.ToString());
        }
        return result;
    }

    private static List<StringName> AbilityIdsFromPayloadArray(GArray values)
    {
        if (values == null)
            return null;
        List<StringName> result = new();
        HashSet<StringName> seen = new();
        foreach (Variant value in values)
        {
            if (!IsStringNamePayloadType(value.VariantType.ToString()))
                return null;
            StringName normalized = ToStringName(value);
            if (IsEmpty(normalized) || !seen.Add(normalized))
                return null;
            result.Add(normalized);
        }
        return result;
    }

    private static bool ContainsField(string value)
    {
        foreach (string fieldName in RequiredFields)
            if (fieldName == value)
                return true;
        return false;
    }

    private static bool IsStringNameField(GDictionary data, string key)
    {
        return data != null
            && data.ContainsKey(key)
            && IsStringNamePayloadType(data[key].VariantType.ToString());
    }

    private static bool IsStringNamePayloadType(string valueType)
    {
        return valueType == "String" || valueType == "StringName";
    }

    private static StringName ToStringName(Variant value)
    {
        return ProgressionDataUtils.to_string_name(value);
    }
}

internal sealed class BattleEquipmentAbilityIdReadView :
    IReadOnlyList<StringName>
{
    private static readonly List<StringName> Empty = new();
    private readonly List<StringName> _values;

    internal BattleEquipmentAbilityIdReadView(
        List<StringName> values
    )
    {
        _values = values;
    }

    internal bool IsPresent => _values != null;

    private List<StringName> Values => _values ?? Empty;

    public int Count => Values.Count;

    public StringName this[int index] => Values[index];

    internal bool Contains(StringName value) =>
        Values.Contains(value);

    public List<StringName>.Enumerator GetEnumerator() =>
        Values.GetEnumerator();

    IEnumerator<StringName>
        IEnumerable<StringName>.GetEnumerator() =>
            GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}

internal sealed class BattleEquipmentAbilitySourceReadView
{
    private static readonly StringName EmptyId = new();
    private readonly StringName _statusUnitId;
    private readonly string _statusBindingId;
    private StringName _effectiveInstanceKey;

    internal BattleEquipmentAbilitySourceReadView(
        BattleEquipmentAbilitySourceState source
    )
    {
        _effectiveInstanceKey = source.EffectiveInstanceKey;
        EquipmentDefId = source.EquipmentDefId;
        SourceEquipmentInstanceId =
            source.SourceEquipmentInstanceId;
        GearSetId = source.GearSetId;
        SourceKind = source.SourceKind;
        AbilityIds = source.AbilityIds == null
            ? null
            : new BattleEquipmentAbilityIdReadView(
                source.AbilityIds
            );
    }

    internal BattleEquipmentAbilitySourceReadView(
        StringName statusUnitId,
        string statusBindingId,
        StringName statusEquipmentId,
        BattleEquipmentAbilityIdReadView abilityIds
    )
    {
        _statusUnitId = statusUnitId;
        _statusBindingId = statusBindingId;
        EquipmentDefId = statusEquipmentId;
        SourceEquipmentInstanceId = EmptyId;
        GearSetId = EmptyId;
        SourceKind = EquipmentAbilitySourceKind.BattleStatusDerived;
        AbilityIds = abilityIds;
    }

    // Most profile queries only need the binding and source kind.
    // Build the status identity when a consumer needs its effective key.
    internal StringName EffectiveInstanceKey => _statusBindingId == null
        ? _effectiveInstanceKey
        : _effectiveInstanceKey ??= new StringName($"battle_status:{_statusUnitId}:{_statusBindingId}");
    internal StringName EquipmentDefId { get; }
    internal StringName SourceEquipmentInstanceId { get; }
    internal StringName GearSetId { get; }
    internal EquipmentAbilitySourceKind SourceKind { get; }
    internal BattleEquipmentAbilityIdReadView AbilityIds { get; }
}

internal readonly struct
    BattleEquipmentAbilitySourceListReadView :
        IReadOnlyList<BattleEquipmentAbilitySourceReadView>
{
    private static readonly
        List<BattleEquipmentAbilitySourceReadView> Empty =
            new();
    private readonly List<BattleEquipmentAbilitySourceReadView>
        _values;

    internal BattleEquipmentAbilitySourceListReadView(
        List<BattleEquipmentAbilitySourceReadView> values
    )
    {
        _values = values;
    }

    internal bool IsPresent => _values != null;

    private List<BattleEquipmentAbilitySourceReadView>
        Values =>
            _values ?? Empty;

    public int Count => Values.Count;

    public BattleEquipmentAbilitySourceReadView this[
        int index
    ] =>
        Values[index];

    public List<BattleEquipmentAbilitySourceReadView>
        .Enumerator GetEnumerator() =>
            Values.GetEnumerator();

    IEnumerator<BattleEquipmentAbilitySourceReadView>
        IEnumerable<BattleEquipmentAbilitySourceReadView>
            .GetEnumerator() =>
                GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
