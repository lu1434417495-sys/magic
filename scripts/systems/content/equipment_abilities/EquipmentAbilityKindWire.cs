#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

/// <summary>
/// The only mapping between the typed kinds and their JSON wire ids. Content parses wire
/// ids at the projection boundary; previews and reports write wire ids back through
/// <c>ToWireId</c>. Unknown ids never become a kind. The kind enums and wire tables are
/// generated from tools/equipment_ability_contract_codegen/equipment_ability_contract.json.
/// </summary>
internal static partial class EquipmentAbilityKindWire
{
    internal static string ToWireId(EquipmentAbilityActionKind kind) => Find(ActionWire, kind);

    internal static string ToWireId(EquipmentAbilityConditionKind kind) => Find(ConditionWire, kind);

    internal static string ToWireId(EquipmentAbilityFactKind kind) => Find(FactWire, kind);

    internal static bool TryParseAction(string? wireId, out EquipmentAbilityActionKind kind) =>
        ActionByWire.TryGetValue(wireId ?? "", out kind);

    internal static bool TryParseCondition(string? wireId, out EquipmentAbilityConditionKind kind) =>
        ConditionByWire.TryGetValue(wireId ?? "", out kind);

    internal static bool TryParseFact(string? wireId, out EquipmentAbilityFactKind kind) =>
        FactByWire.TryGetValue(wireId ?? "", out kind);

    private static string Find<TKind>((TKind Kind, string WireId)[] table, TKind kind)
        where TKind : struct, Enum
    {
        foreach ((TKind candidate, string wireId) in table)
        {
            if (EqualityComparer<TKind>.Default.Equals(candidate, kind))
                return wireId;
        }
        return "";
    }

    private static IReadOnlyDictionary<string, TKind> Index<TKind>((TKind Kind, string WireId)[] table)
        where TKind : struct, Enum
    {
        var values = new Dictionary<string, TKind>(StringComparer.Ordinal);
        foreach ((TKind kind, string wireId) in table)
            values.Add(wireId, kind);
        return new ReadOnlyDictionary<string, TKind>(values);
    }

    private static IReadOnlyList<string> WireIds<TKind>((TKind Kind, string WireId)[] table)
    {
        var values = new List<string>(table.Length);
        foreach ((TKind _, string wireId) in table)
            values.Add(wireId);
        return values.AsReadOnly();
    }

    private static IReadOnlyList<string> AuthorableFacts()
    {
        var values = new List<string>(FactWire.Length);
        foreach ((EquipmentAbilityFactKind kind, string wireId) in FactWire)
        {
            if (IsWireAuthorable(kind))
                values.Add(wireId);
        }
        return values.AsReadOnly();
    }
}
