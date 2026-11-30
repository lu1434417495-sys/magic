using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAttackModifierResolver
    : IBattleEquipmentMovementQuery
{
    public IReadOnlyList<BattleEquipmentMovementCostAuraResult> CollectMovementCostAuras(
        BattleEquipmentMovementCostAuraContext context
    )
    {
        var result = new List<BattleEquipmentMovementCostAuraResult>();
        if (
            _collectActiveBindings == null
            || context?.BattleState == null
            || context.TargetUnit == null
            || !context.TargetUnit.IsAlive()
        )
        {
            return result;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (StringName sourceUnitId in context.BattleState.GetUnitIdsTyped(sorted: true))
        {
            if (!context.BattleState.TryResolveUnitReadOnly(sourceUnitId, out BattleUnitState sourceUnit)
                || !sourceUnit.IsAlive())
                continue;

            foreach (
                BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active
                in _collectActiveBindings(sourceUnit)
            )
            {
                foreach (
                    EquipmentMovementCostAuraDefinition aura
                    in active.Binding?.GetProfiles<EquipmentMovementCostAuraDefinition>()
                        ?? Array.Empty<EquipmentMovementCostAuraDefinition>()
                )
                {
                    if (
                        aura == null
                        || aura.AuraId == ""
                        || aura.MoveCostDelta <= 0
                        || !BattleTargetTeamRules.IsUnitValidForFilter(
                            sourceUnit,
                            context.TargetUnit,
                            aura.TargetTeamFilter
                        )
                        || BattleGridDistanceService.GetDistanceFromUnitToCoord(
                            sourceUnit,
                            context.TargetCell
                        ) > aura.Radius
                    )
                    {
                        continue;
                    }

                    string key = $"{sourceUnitId}\u001f{active.Binding.BindingId}\u001f{aura.AuraId}";
                    if (!seen.Add(key))
                        continue;
                    result.Add(
                        new BattleEquipmentMovementCostAuraResult
                        {
                            BindingId = active.Binding.BindingId,
                            AuraId = aura.AuraId,
                            SourceUnitId = sourceUnitId,
                            MoveCostDelta = aura.MoveCostDelta,
                            DoesNotStackWithStatusIds = aura.DoesNotStackWithStatusIds,
                            Label = aura.Label,
                        }
                    );
                }
            }
        }

        result.Sort(CompareMovementCostAuraResults);
        return result;
    }

    public IReadOnlyList<BattleEquipmentTerrainMoveCostSurchargeExemptionResult>
        CollectTerrainMoveCostSurchargeExemptions(
            BattleEquipmentTerrainMoveCostSurchargeContext context
        )
    {
        var result = new List<BattleEquipmentTerrainMoveCostSurchargeExemptionResult>();
        if (
            _collectActiveBindings == null
            || context?.BattleState == null
            || context.TargetUnit == null
            || !context.TargetUnit.IsAlive()
        )
        {
            return result;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (
            BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active
            in _collectActiveBindings(context.TargetUnit)
        )
        {
            IReadOnlySet<StringName> terrainIds = active.Binding?.IgnoredTerrainMoveCostSurcharges;
            if (terrainIds == null || terrainIds.Count == 0)
                continue;
            string key = $"{context.TargetUnit.unit_id}\u001f{active.Binding.BindingId}";
            if (!seen.Add(key))
                continue;

            var normalizedTerrainIds = new List<StringName>();
            foreach (StringName terrainId in terrainIds)
            {
                StringName normalized = BattleTerrainRules.NormalizeTerrainId(terrainId);
                if (
                    BattleTerrainRules.IsMoveCostSurchargeExemptible(normalized)
                    && !normalizedTerrainIds.Contains(normalized)
                )
                {
                    normalizedTerrainIds.Add(normalized);
                }
            }
            if (normalizedTerrainIds.Count == 0)
                continue;
            normalizedTerrainIds.Sort(
                static (left, right) => string.CompareOrdinal(left.ToString(), right.ToString())
            );
            result.Add(
                new BattleEquipmentTerrainMoveCostSurchargeExemptionResult
                {
                    BindingId = active.Binding.BindingId,
                    SourceUnitId = context.TargetUnit.unit_id,
                    TerrainIds = normalizedTerrainIds,
                }
            );
        }

        result.Sort(
            static (left, right) =>
                string.CompareOrdinal(left.BindingId.ToString(), right.BindingId.ToString())
        );
        return result;
    }

    private static int CompareMovementCostAuraResults(
        BattleEquipmentMovementCostAuraResult left,
        BattleEquipmentMovementCostAuraResult right
    )
    {
        int sourceOrder = string.CompareOrdinal(
            left.SourceUnitId.ToString(),
            right.SourceUnitId.ToString()
        );
        if (sourceOrder != 0)
            return sourceOrder;
        int bindingOrder = string.CompareOrdinal(
            left.BindingId.ToString(),
            right.BindingId.ToString()
        );
        return bindingOrder != 0
            ? bindingOrder
            : string.CompareOrdinal(left.AuraId.ToString(), right.AuraId.ToString());
    }

    internal static int ResolveMovingAreaCapacityDelta(
        BattleState state,
        BattleUnitState target,
        BattleGridService grid
    )
    {
        if (state == null || target?.IsAlive() != true || grid == null)
            return 0;
        int result = 0;
        foreach (
            BattleEquipmentMovingAreaActivationState activation
            in state.EquipmentMovingAreaState.Activations.Values
        )
        {
            if (activation == null || activation.MovementCapacityDelta >= 0)
                continue;
            BattleUnitState source = state.GetUnit(activation.SourceUnitId);
            if (
                source?.IsAlive() != true
                || source.unit_id == target.unit_id
                || !BattleTargetTeamRules.IsUnitValidForFilter(
                    source,
                    target,
                    activation.TargetTeamFilter
                )
                || !BattleEquipmentMovingAreaRules.CoversTarget(
                    state,
                    grid,
                    source,
                    target,
                    activation.Radius
                )
            )
            {
                continue;
            }
            // Capacity penalties from moving domains share the same strongest-only rule.
            result = Math.Min(result, activation.MovementCapacityDelta);
        }
        return result;
    }
}
