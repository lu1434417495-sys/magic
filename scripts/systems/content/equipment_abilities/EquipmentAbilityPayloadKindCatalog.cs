#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

internal sealed record EquipmentAbilityPayloadKindSpec(
    string Kind,
    Type JsonDtoType,
    Type ImportModelType
);

/// <summary>
/// Kind → strict DTO/ImportModel registrations. The tables are generated from
/// tools/equipment_ability_contract_codegen/equipment_ability_contract.json.
/// </summary>
internal static partial class EquipmentAbilityPayloadKindCatalog
{
    internal static bool TryGetCondition(string? kind, out EquipmentAbilityPayloadKindSpec spec) =>
        Conditions.TryGetValue(kind ?? "", out spec!);
    internal static bool TryGetAction(string? kind, out EquipmentAbilityPayloadKindSpec spec) =>
        Actions.TryGetValue(kind ?? "", out spec!);

    private static EquipmentAbilityPayloadKindSpec Spec<TDto, TImport>(string kind) =>
        new(kind, typeof(TDto), typeof(TImport));

    private static IReadOnlyDictionary<string, EquipmentAbilityPayloadKindSpec> ReadOnly(
        IEnumerable<EquipmentAbilityPayloadKindSpec> specs
    )
    {
        var values = new Dictionary<string, EquipmentAbilityPayloadKindSpec>(StringComparer.Ordinal);
        foreach (EquipmentAbilityPayloadKindSpec spec in specs)
            values.Add(spec.Kind, spec);
        return new ReadOnlyDictionary<string, EquipmentAbilityPayloadKindSpec>(values);
    }

    private static IReadOnlyList<ContentJsonSchemaClosedKindBranch> BuildSchemaBranches(
        IReadOnlyDictionary<string, EquipmentAbilityPayloadKindSpec> values
    )
    {
        var result = new List<ContentJsonSchemaClosedKindBranch>();
        foreach (EquipmentAbilityPayloadKindSpec spec in values.Values)
            result.Add(new ContentJsonSchemaClosedKindBranch(spec.Kind, spec.JsonDtoType));
        return result.AsReadOnly();
    }
}

internal sealed class EquipmentAbilityConditionClosedKindSchemaSpec : IContentJsonSchemaClosedKindSpec
{
    public string DiscriminatorPropertyName => "kind";
    public string PayloadPropertyName => "payload";
    public IReadOnlyList<ContentJsonSchemaClosedKindBranch> Branches =>
        EquipmentAbilityPayloadKindCatalog.ConditionSchemaBranches;
}

internal sealed class EquipmentAbilityActionClosedKindSchemaSpec : IContentJsonSchemaClosedKindSpec
{
    public string DiscriminatorPropertyName => "kind";
    public string PayloadPropertyName => "payload";
    public IReadOnlyList<ContentJsonSchemaClosedKindBranch> Branches =>
        EquipmentAbilityPayloadKindCatalog.ActionSchemaBranches;
}
