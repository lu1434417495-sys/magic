using System.Collections.Generic;

internal interface IBattleEquipmentMovementQuery
{
    IReadOnlyList<BattleEquipmentMovementCostAuraResult> CollectMovementCostAuras(
        BattleEquipmentMovementCostAuraContext context
    );

    IReadOnlyList<BattleEquipmentTerrainMoveCostSurchargeExemptionResult>
        CollectTerrainMoveCostSurchargeExemptions(
            BattleEquipmentTerrainMoveCostSurchargeContext context
        );
}
