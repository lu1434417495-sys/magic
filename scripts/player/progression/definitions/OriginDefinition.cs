using System.Collections.Generic;
using Godot;

public sealed class OriginDefinition
{
    public OriginDefinition(
        StringName originId,
        IReadOnlyList<StringName> allowedRaceIds,
        string displayName,
        string description,
        bool allowsAttributeChoice,
        bool isDefault,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers,
        IReadOnlyList<StringName> traitIds
    )
    {
        OriginId = originId;
        AllowedRaceIds = IdentityDefinitionProjection.FreezeList(
            allowedRaceIds,
            "OriginDefinition.AllowedRaceIds"
        );
        DisplayName = IdentityDefinitionProjection.CopyString(
            displayName,
            "OriginDefinition.DisplayName"
        );
        Description = IdentityDefinitionProjection.CopyString(
            description,
            "OriginDefinition.Description"
        );
        AllowsAttributeChoice = allowsAttributeChoice;
        IsDefault = isDefault;
        AttributeModifiers = IdentityDefinitionProjection.FreezeList(
            attributeModifiers,
            "OriginDefinition.AttributeModifiers"
        );
        TraitIds = IdentityDefinitionProjection.FreezeList(
            traitIds,
            "OriginDefinition.TraitIds"
        );
    }

    public StringName OriginId { get; }
    public IReadOnlyList<StringName> AllowedRaceIds { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public bool AllowsAttributeChoice { get; }
    public bool IsDefault { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
    public IReadOnlyList<StringName> TraitIds { get; }
}
