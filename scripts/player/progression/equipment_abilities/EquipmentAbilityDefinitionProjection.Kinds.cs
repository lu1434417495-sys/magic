using System;

/// <summary>
/// Wire id → typed kind at the projection boundary. Projection runs only after the binding
/// validator accepted the binding, so an unknown action or condition kind, or an unknown
/// fact on a fact query, means a validation gap and fails loudly instead of publishing an
/// untyped Definition. A literal query carries no fact.
/// </summary>
internal static partial class EquipmentAbilityDefinitionProjection
{
    private static EquipmentAbilityActionKind ParseActionKind(string wireId) =>
        EquipmentAbilityKindWire.TryParseAction(wireId, out EquipmentAbilityActionKind kind)
            ? kind
            : throw new InvalidOperationException($"Unknown equipment ability action kind '{wireId}' reached projection.");

    private static EquipmentAbilityConditionKind ParseConditionKind(string wireId) =>
        EquipmentAbilityKindWire.TryParseCondition(wireId, out EquipmentAbilityConditionKind kind)
            ? kind
            : throw new InvalidOperationException($"Unknown equipment ability condition kind '{wireId}' reached projection.");

    private static EquipmentAbilityFactKind ParseFactKind(string queryKind, string wireId)
    {
        if (queryKind != "fact")
            return EquipmentAbilityFactKind.None;
        return EquipmentAbilityKindWire.TryParseFact(wireId, out EquipmentAbilityFactKind kind)
            && EquipmentAbilityKindWire.IsWireAuthorable(kind)
            ? kind
            : throw new InvalidOperationException($"Unknown equipment ability fact '{wireId}' reached projection.");
    }
}
