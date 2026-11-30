using System;
using System.Collections.Generic;
using Godot;

public enum SettlementTierKind
{
    Unknown = -1,
    Village = 0,
    Town = 1,
    City = 2,
    Capital = 3,
    WorldStronghold = 4,
    Metropolis = 5,
}

public sealed class SettlementDefinition
{
    public SettlementDefinition(
        string templateId,
        string displayName,
        int tier,
        IReadOnlyList<FacilitySlotDefinition> facilitySlots,
        IReadOnlyList<string> guaranteedFacilityIds,
        IReadOnlyList<WeightedFacilityDefinition> optionalFacilityPool,
        int maxOptionalFacilities
    )
    {
        TemplateId = templateId ?? throw new ArgumentNullException(nameof(templateId));
        DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
        Tier = tier;
        FacilitySlots = WorldDefinitionProjection.FreezeValues(
            facilitySlots,
            nameof(facilitySlots)
        );
        GuaranteedFacilityIds = WorldDefinitionProjection.FreezeValues(
            guaranteedFacilityIds,
            nameof(guaranteedFacilityIds)
        );
        OptionalFacilityPool = WorldDefinitionProjection.FreezeValues(
            optionalFacilityPool,
            nameof(optionalFacilityPool)
        );
        MaxOptionalFacilities = maxOptionalFacilities;
    }

    public string TemplateId { get; }
    public string DisplayName { get; }
    public int Tier { get; }
    public SettlementTierKind TierKind => ToTierKind(Tier);
    public IReadOnlyList<FacilitySlotDefinition> FacilitySlots { get; }
    public IReadOnlyList<string> GuaranteedFacilityIds { get; }
    public IReadOnlyList<WeightedFacilityDefinition> OptionalFacilityPool { get; }
    public int MaxOptionalFacilities { get; }
    public Vector2I FootprintSize => GetFootprintSize();
    public string TierName => GetTierName();

    public Vector2I GetFootprintSize() =>
        Tier switch
        {
            (int)SettlementTierKind.Village => new Vector2I(2, 2),
            (int)SettlementTierKind.Town => new Vector2I(3, 3),
            (int)SettlementTierKind.City => new Vector2I(3, 3),
            (int)SettlementTierKind.Capital => new Vector2I(4, 4),
            (int)SettlementTierKind.WorldStronghold => new Vector2I(5, 5),
            (int)SettlementTierKind.Metropolis => new Vector2I(6, 6),
            _ => Vector2I.One,
        };

    public string GetTierName() =>
        Tier switch
        {
            (int)SettlementTierKind.Village => "村",
            (int)SettlementTierKind.Town => "镇",
            (int)SettlementTierKind.City => "城市",
            (int)SettlementTierKind.Capital => "主城",
            (int)SettlementTierKind.WorldStronghold => "世界据点",
            (int)SettlementTierKind.Metropolis => "都会",
            _ => "未知",
        };

    internal static SettlementTierKind ToTierKind(int tier) =>
        tier >= (int)SettlementTierKind.Village && tier <= (int)SettlementTierKind.Metropolis
            ? (SettlementTierKind)tier
            : SettlementTierKind.Unknown;
}
