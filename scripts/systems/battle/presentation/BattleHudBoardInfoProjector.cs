using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleHudBoardInfoProjector
{
    private const int RecentBattleLogLineLimit = 3;
    private static readonly StringName TagFly = "fly";

    internal static BattleHudEquipmentMeleeStatusSnapshot BuildEquipmentMeleeStatus(
        IBattleHudContext context,
        BattleState state,
        BattleUnitState activeUnit,
        string resourceSummary
    )
    {
        if (activeUnit == null)
            return BattleHudEquipmentMeleeStatusSnapshot.Hidden;
        int availableCharges = 0;
        int pendingCharges = 0;
        bool hasChargePool = false;
        foreach (
            BattleEquipmentMeleeOptionSnapshot option
            in context?.QueryEquipmentMeleeOptions(activeUnit)
                ?? Array.Empty<BattleEquipmentMeleeOptionSnapshot>()
        )
        {
            if (option == null || option.PoolId == "")
                continue;
            hasChargePool = true;
            availableCharges += Math.Max(option.AvailableCharges, 0);
            pendingCharges += Math.Max(option.PendingCharges, 0);
        }

        int preparedMoveBonus = 0;
        int activeMoveBonus = 0;
        if (activeUnit.EquipmentTemporalState != null)
        {
            foreach (PreparedEquipmentMove move in activeUnit.EquipmentTemporalState.Moves.Values)
            {
                if (move == null || move.Bonus <= 0)
                    continue;
                if (move.Active)
                    activeMoveBonus += move.Bonus;
                else
                    preparedMoveBonus += move.Bonus;
            }
        }

        var summaryParts = new List<string>();
        string huntSummary = BattleEquipmentHuntPresentation.Summary(state, activeUnit);
        if (huntSummary.Length > 0)
            summaryParts.Add(huntSummary);
        string defenseSummary = BattleEquipmentDefensePresentation.BuildShortSummary(state, activeUnit);
        if (defenseSummary.Length > 0)
            summaryParts.Add(defenseSummary);
        if (!string.IsNullOrEmpty(resourceSummary))
            summaryParts.Add(resourceSummary);
        if (hasChargePool)
            summaryParts.Add($"蓄电 {availableCharges} 可用 · {pendingCharges} 待成熟");
        if (preparedMoveBonus > 0)
            summaryParts.Add($"装备移动 +{preparedMoveBonus} 待生效");
        if (activeMoveBonus > 0)
            summaryParts.Add($"装备移动 +{activeMoveBonus} 已生效");
        BattleEquipmentRuntimeStatusSnapshot runtimeStatus =
            context?.QueryEquipmentRuntimeStatus(activeUnit)
            ?? BattleEquipmentRuntimeStatusSnapshot.Empty;
        if (runtimeStatus.HasInsightCapability)
            summaryParts.Add(
                runtimeStatus.ObservableInsightCount > 0
                    ? $"可观察洞见 {runtimeStatus.ObservableInsightCount} · 最近 {runtimeStatus.NearestInsightExpiryRemainingTu} TU"
                    : "可观察洞见 0"
            );
        if (runtimeStatus.HasInsightRefund)
            summaryParts.Add(
                runtimeStatus.RefundRemainingUses <= 0
                    ? "洞见返还余 0 次"
                    : runtimeStatus.RefundCooldownRemainingTu > 0
                    ? $"洞见返还余 {runtimeStatus.RefundRemainingUses} 次 · 冷却 {runtimeStatus.RefundCooldownRemainingTu} TU"
                    : $"洞见返还余 {runtimeStatus.RefundRemainingUses} 次 · 可用"
            );
        if (runtimeStatus.RitualRemainingTu > 0)
            summaryParts.Add($"深渊仪式余 {runtimeStatus.RitualRemainingTu} TU");
        if (
            runtimeStatus.ObservationRadius > 0
            && runtimeStatus.ObservationOwnerOnlyAttackBenefit
        )
        {
            summaryParts.Add(
                $"洞察 {runtimeStatus.ObservationRadius} 格：位置与阵营共享；仅本人攻击消除隐形劣势；烟雾/墙仍阻挡"
            );
        }
        if (runtimeStatus.PreparationRemainingTu > 0)
            summaryParts.Add($"召唤准备余 {runtimeStatus.PreparationRemainingTu} TU");
        if (runtimeStatus.RitualRemainingTu > 0)
            summaryParts.Add($"准备授权余 {runtimeStatus.PreparationAuthorizationsRemaining} 次");
        if (runtimeStatus.PersistentHpMaxPenalty > 0)
            summaryParts.Add(
                $"深渊余痕：生命上限 -{runtimeStatus.PersistentHpMaxPenalty}（至城镇长休）"
            );
        return summaryParts.Count == 0
            ? BattleHudEquipmentMeleeStatusSnapshot.Hidden
            : new BattleHudEquipmentMeleeStatusSnapshot(
                true,
                availableCharges,
                pendingCharges,
                preparedMoveBonus,
                activeMoveBonus,
                string.Join(" · ", summaryParts)
            );
    }

    internal static IReadOnlyList<BattleHudGearSetSummarySnapshot> BuildGearSetSummaries(
        IBattleHudContext context,
        BattleUnitState focusUnit
    )
    {
        var summaries = new List<BattleHudGearSetSummarySnapshot>();
        if (
            context == null
            || focusUnit == null
            || BattleHudFormatting.IsEmpty(focusUnit.source_member_id)
        )
        {
            return summaries.AsReadOnly();
        }
        GearSetEvaluationSnapshot evaluation = context.EvaluateUnitGearSets(focusUnit);
        if (evaluation == null || evaluation.ActiveSets.Count == 0)
            return summaries.AsReadOnly();
        IReadOnlyList<GearSetGrantedActionSummary> grantedActions =
            GearSetGrantedActionProjection.Build(
                evaluation,
                focusUnit.GetEquipmentView(),
                context.GetEquipmentAbilityBindings(),
                context.GetTraitDefinitions(),
                BattleHudFormatting.GetItemDefinitions(context),
                BattleHudFormatting.GetSkillDefinitions(context),
                context.GetBattleWorldStep(),
                context.GetBattleState(),
                focusUnit.unit_id
            );
        foreach (GearSetActivationSummary set in evaluation.ActiveSets)
        {
            if (set == null)
                continue;
            var thresholds = new List<BattleHudGearSetThresholdSnapshot>();
            foreach (GearSetThresholdStatus threshold in set.Thresholds)
            {
                if (threshold == null)
                    continue;
                thresholds.Add(
                    new BattleHudGearSetThresholdSnapshot(
                        threshold.ThresholdId.ToString(),
                        threshold.DisplayName ?? "",
                        threshold.RequiredPieceCount,
                        threshold.IsActive,
                        threshold.MandatoryMemberDisplayNames,
                        threshold.MissingMandatoryMemberDisplayNames
                    )
                );
            }
            var actions = new List<BattleHudGearSetGrantedActionSnapshot>();
            foreach (GearSetGrantedActionSummary action in grantedActions)
            {
                if (action == null || action.GearSetId != set.GearSetId)
                    continue;
                actions.Add(
                    new BattleHudGearSetGrantedActionSnapshot(
                        action.GrantedActionId.ToString(),
                        action.SkillId.ToString(),
                        action.DisplayName ?? "",
                        EquipmentAbilityUsagePeriodKinds.ToStringName(
                            action.UsagePeriodKind
                        ).ToString(),
                        action.MaxUsesPerPeriod,
                        action.IsAvailable,
                        action.RemainingUses,
                        action.DisabledReason.ToString(),
                        GearSetGrantedActionProjection.FormatDisabledReasonLabel(action.DisabledReason)
                    )
                );
            }
            summaries.Add(
                new BattleHudGearSetSummarySnapshot(
                    set.GearSetId.ToString(),
                    set.DisplayName ?? "",
                    set.EquippedPieceCount,
                    set.TotalPieceCount,
                    thresholds,
                    actions
                )
            );
        }
        return summaries.AsReadOnly();
    }

    internal static IReadOnlyList<BattleHudBarrierSnapshot> BuildBarrierSnapshots(
        BattleState battleState
    )
    {
        var snapshots = new List<BattleHudBarrierSnapshot>();
        foreach (
            BattleBarrierInstanceState barrier
            in battleState?.LayeredBarrierStore.ValuesSorted()
                ?? Array.Empty<BattleBarrierInstanceState>()
        )
        {
            if (barrier == null || barrier.IsEmpty || barrier.RemainingTu <= 0)
                continue;

            List<BattleBarrierLayerState> layers = barrier.GetLayersTyped();
            layers.RemoveAll(layer => layer == null || layer.LayerId == "");
            layers.Sort(
                static (left, right) =>
                {
                    int order = left.Order.CompareTo(right.Order);
                    return order != 0
                        ? order
                        : string.CompareOrdinal(
                            left.LayerId.ToString(),
                            right.LayerId.ToString()
                        );
                }
            );
            BattleBarrierLayerState currentLayer = null;
            var brokenLayerNames = new List<string>();
            int activeLayerCount = 0;
            foreach (BattleBarrierLayerState layer in layers)
            {
                if (layer.Broken)
                {
                    brokenLayerNames.Add(BarrierLayerLabel(layer));
                    continue;
                }
                activeLayerCount += 1;
                currentLayer ??= layer;
            }

            string displayName = !string.IsNullOrWhiteSpace(barrier.DisplayName)
                ? barrier.DisplayName
                : !BattleHudFormatting.IsEmpty(barrier.ProfileId)
                    ? barrier.ProfileId.ToString()
                    : "屏障";
            string currentLayerName = currentLayer != null
                ? BarrierLayerLabel(currentLayer)
                : "全部破解";
            string brokenSuffix = brokenLayerNames.Count > 0
                ? $"（{string.Join("、", brokenLayerNames)}）"
                : "";
            int radius = Math.Max(barrier.RadiusCells, 0);
            string areaLabel =
                BattleTypedNames.ToAreaPattern(barrier.AreaPattern) == BattleAreaPattern.Square
                    ? $"{radius * 2 + 1}×{radius * 2 + 1} 格正方形"
                    : $"半径 {radius}";
            string summary =
                $"{displayName} · 锚点 ({barrier.AnchorCoord.X}, {barrier.AnchorCoord.Y}) · {areaLabel} · 当前 {currentLayerName} · 已破 {brokenLayerNames.Count}/{layers.Count}{brokenSuffix} · 剩余 {Math.Max(barrier.RemainingTu, 0)} TU";
            snapshots.Add(
                new BattleHudBarrierSnapshot(
                    barrier.BarrierInstanceId.ToString(),
                    barrier.ProfileId.ToString(),
                    displayName,
                    barrier.SourceUnitId.ToString(),
                    barrier.SourceSkillId.ToString(),
                    barrier.AnchorCoord,
                    Math.Max(barrier.RadiusCells, 0),
                    barrier.AreaPattern.ToString(),
                    Math.Max(barrier.RemainingTu, 0),
                    currentLayer?.LayerId.ToString() ?? "",
                    currentLayerName,
                    activeLayerCount,
                    brokenLayerNames.Count,
                    layers.Count,
                    brokenLayerNames,
                    summary
                )
            );
        }
        return snapshots;
    }

    internal static string BuildBarrierSummaryText(
        IEnumerable<BattleHudBarrierSnapshot> barriers
    )
    {
        var lines = new List<string>();
        foreach (
            BattleHudBarrierSnapshot barrier in barriers ?? Array.Empty<BattleHudBarrierSnapshot>()
        )
        {
            if (barrier != null && !string.IsNullOrWhiteSpace(barrier.SummaryText))
                lines.Add(barrier.SummaryText);
        }
        return string.Join("\n", lines);
    }

    internal static string BuildTileText(
        Vector2I selectedCoord,
        BattleCellState selectedCell,
        BattleUnitState selectedUnit,
        BattleState battleState
    )
    {
        BattleUnitState activeUnit = BattleHudFormatting.GetUnit(
            battleState,
            battleState?.active_unit_id ?? new StringName("")
        );
        string detail = BuildTileDetailText(battleState, selectedCell, activeUnit, selectedUnit);
        string occupant = $"占位 {BattleHudFormatting.FormatUnitName(selectedUnit, "无")}";
        if (string.IsNullOrEmpty(detail))
            return $"地格 {BattleHudFormatting.FormatCoord(selectedCoord)}  ·  无  ·  {occupant}";
        int newlineIndex = detail.IndexOf('\n');
        if (newlineIndex < 0)
            return $"地格 {detail}  ·  {occupant}";
        return $"地格 {detail.Substring(0, newlineIndex)}  ·  {occupant}\n{detail.Substring(newlineIndex + 1)}";
    }

    internal static string BuildTileDetailText(
        BattleState state,
        BattleCellState cell,
        BattleUnitState activeUnit,
        BattleUnitState hoveredUnit
    )
    {
        if (cell == null)
            return "";

        var headerParts = new List<string>
        {
            $"{FormatTileTerrainName(cell)} {BattleHudFormatting.FormatCoord(cell.coord)}",
        };

        string heightText = $"高程 {cell.current_height}";
        if (state != null && activeUnit != null)
        {
            BattleCellState activeCell = state.GetCell(activeUnit.GetAnchorCoord());
            if (activeCell != null)
            {
                int delta = cell.current_height - activeCell.current_height;
                string deltaText =
                    delta > 0 ? $"高差 +{delta}"
                    : delta < 0 ? $"高差 {delta}"
                    : "同高";
                heightText = $"{heightText}（{deltaText}）";
            }
        }
        headerParts.Add(heightText);

        int now = state?.timeline?.current_tu ?? 0;
        headerParts.Add(FormatCellMoveCostLabel(cell, activeUnit, hoveredUnit, now));

        var detailLines = new List<string>();
        if (state != null)
        {
            using var grid = new BattleGridService();
            var illumination = BattleObservationRules.GetIllumination(state, grid, cell.coord);
            string illuminationLabel = FormatIlluminationLabel(illumination);
            if (!string.IsNullOrEmpty(illuminationLabel))
                headerParts.Add(illuminationLabel);

            if (BattleObservationRules.IsSmokeCell(state, cell.coord))
                detailLines.Add("浓烟 · 视线受阻 / 提供隐蔽");

            var equipmentLight = BattleEquipmentIlluminationRules.ResolveCell(
                state,
                grid,
                cell.coord
            );
            if (equipmentLight.IsBright && illumination == BattleIlluminationKind.Bright)
            {
                detailLines.Add(
                    equipmentLight.SuppressesMagicalDarkness
                        ? "装备亮光 · 魔法黑暗受压制"
                        : "装备亮光"
                );
            }

            BattleLocalIlluminationResult moonlight =
                BattleLocalIlluminationRules.ResolveCellMoonlight(state, grid, cell.coord);
            if (moonlight.IsMoonlit)
            {
                detailLines.Add(
                    $"月光照射 · 剩余 {moonlight.RemainingTu} TU · 半径 {moonlight.Radius} 格 · 光源 {BattleHudFormatting.FormatCoord(moonlight.SourceCoord)}"
                );
            }

            AppendTimedTerrainEffectLines(detailLines, cell, now);
            AppendEquipmentAreaLines(detailLines, state, grid, cell.coord, now);
            AppendBarrierCoverageLines(detailLines, state, cell.coord);
        }
        else
        {
            AppendTimedTerrainEffectLines(detailLines, cell, now);
        }

        string headerLine = string.Join(" · ", headerParts);
        if (detailLines.Count == 0)
            return headerLine;
        return headerLine + "\n" + string.Join("\n", detailLines);
    }

    internal static (IReadOnlyList<Vector2I> PathCoords, int MoveCost, int RemainingMovePoints)
        BuildMovementPathPreview(
            BattleState state,
            BattleUnitState activeUnit,
            Vector2I targetCoord
        )
    {
        if (
            state == null
            || activeUnit == null
            || !activeUnit.IsAlive()
            || !BattleHudFormatting.IsManualUnitActing(state, activeUnit)
            || activeUnit.faction_id != BattleObservationRules.GetPlayerFaction(state)
            || !state.ContainsCell(targetCoord)
        )
        {
            return (Array.Empty<Vector2I>(), -1, -1);
        }

        Vector2I origin = activeUnit.GetAnchorCoord();
        if (targetCoord == origin)
            return (Array.Empty<Vector2I>(), -1, -1);

        int availableMovePoints = GetReadOnlyAvailableMovePoints(activeUnit);
        if (availableMovePoints <= 0)
            return (Array.Empty<Vector2I>(), -1, -1);

        using var grid = new BattleGridService();
        using var query = new BattleMovementQueryService();
        query.Setup(
            1L,
            state,
            grid,
            (_, _, stepTargetCoord) =>
                ComputeReadOnlyStepMoveCost(state, grid, activeUnit, stepTargetCoord)
        );
        MovementReachabilityResult result = query.resolve_current_turn_path_target(
            activeUnit.unit_id,
            origin,
            targetCoord,
            availableMovePoints
        );
        if (
            result == null
            || !result.Ok
            || result.TargetCoord != targetCoord
            || result.Cost <= 0
            || result.Cost > availableMovePoints
            || result.Path == null
            || result.Path.Count < 2
        )
        {
            return (Array.Empty<Vector2I>(), -1, -1);
        }

        return (new List<Vector2I>(result.Path).AsReadOnly(), result.Cost, availableMovePoints);
    }

    internal static string BuildTerrainFieldText(BattleCellState cell, BattleState battleState)
    {
        var parts = new List<string>();
        int now = battleState?.timeline?.current_tu ?? 0;
        if (cell != null && battleState != null)
        {
            using var grid = new BattleGridService();
            if (BattleObservationRules.IsSmokeCell(battleState, cell.coord))
                parts.Add("浓烟 · 视线受阻 / 提供隐蔽");
            var equipmentLight = BattleEquipmentIlluminationRules.ResolveCell(
                battleState,
                grid,
                cell.coord
            );
            var illumination = BattleObservationRules.GetIllumination(
                battleState,
                grid,
                cell.coord
            );
            if (illumination == BattleIlluminationKind.Dark)
                parts.Add("黑暗");
            if (equipmentLight.IsBright && illumination == BattleIlluminationKind.Bright)
                parts.Add(
                    equipmentLight.SuppressesMagicalDarkness
                        ? "装备亮光 · 魔法黑暗受压制"
                        : "装备亮光"
                );
            BattleLocalIlluminationResult moonlight =
                BattleLocalIlluminationRules.ResolveCellMoonlight(battleState, grid, cell.coord);
            if (moonlight.IsMoonlit)
            {
                parts.Add(
                    $"月光照射 · 剩余 {moonlight.RemainingTu} TU · 半径 {moonlight.Radius} 格 · 光源 {BattleHudFormatting.FormatCoord(moonlight.SourceCoord)}"
                );
            }
            AppendTimedTerrainEffectLines(parts, cell, now);
            AppendEquipmentAreaLines(parts, battleState, grid, cell.coord, now);
            AppendBarrierCoverageLines(parts, battleState, cell.coord);
            return string.Join("\n", parts);
        }
        AppendTimedTerrainEffectLines(parts, cell, now);
        return string.Join("\n", parts);
    }

    // Tail of the battle log, same source as RuntimeLogDock's battle view
    // (battle_state.log_entries), trimmed to the most recent N non-empty lines for
    // the in-panel LogLabel. Oldest-first so the panel can append top-to-bottom.
    internal static IReadOnlyList<string> BuildRecentBattleLogLines(BattleState battleState)
    {
        var lines = new List<string>();
        IReadOnlyList<string> logEntries = BattleObservedLogProjection.Build(battleState);
        if (logEntries == null)
            return lines;
        var collected = new List<string>();
        for (
            int index = logEntries.Count - 1;
            index >= 0 && collected.Count < RecentBattleLogLineLimit;
            index--
        )
        {
            string message = (logEntries[index] ?? "").StripEdges();
            if (string.IsNullOrEmpty(message))
                continue;
            collected.Add(message);
        }
        for (int index = collected.Count - 1; index >= 0; index--)
            lines.Add(collected[index]);
        return lines;
    }

    private static string BarrierLayerLabel(BattleBarrierLayerState layer)
    {
        if (layer == null)
            return "屏障层";
        return !string.IsNullOrWhiteSpace(layer.DisplayName)
            ? layer.DisplayName
            : !BattleHudFormatting.IsEmpty(layer.LayerId)
                ? layer.LayerId.ToString()
                : "屏障层";
    }

    private static string FormatTileTerrainName(BattleCellState cell)
    {
        if (cell == null)
            return "无";
        BattleTerrainKind kind = BattleTerrainRules.ToTerrainKind(cell.base_terrain);
        if (kind == BattleTerrainKind.Land)
            return "平地";
        if (kind == BattleTerrainKind.Water)
            return "水域";
        string displayName = BattleTerrainRules.GetDisplayName(cell.base_terrain);
        return !string.IsNullOrWhiteSpace(displayName) ? displayName : "平地";
    }

    private static string FormatIlluminationLabel(BattleIlluminationKind illumination) =>
        illumination switch
        {
            BattleIlluminationKind.Dark => "黑暗",
            BattleIlluminationKind.Dim => "微光",
            BattleIlluminationKind.Bright => "亮光",
            _ => "",
        };

    private static string FormatCellMoveCostLabel(
        BattleCellState cell,
        BattleUnitState activeUnit,
        BattleUnitState hoveredUnit,
        int currentTu
    )
    {
        if (cell == null)
            return "不可通行";
        bool isDeepWater = BattleTerrainRules.ToTerrainKind(cell.base_terrain) == BattleTerrainKind.DeepWater;
        bool canEnter = activeUnit != null
            ? (isDeepWater
                ? BattleTerrainRules.CanUnitEnterTerrain(
                    cell.base_terrain,
                    activeUnit.GetMovementTagsReadViewTyped().Tags
                )
                : cell.passable)
            : cell.passable;
        if (!canEnter)
            return "不可通行";

        int baseCost = activeUnit != null
            ? BattleTerrainRules.GetUnitMoveCost(
                cell.base_terrain,
                activeUnit.GetMovementTagsReadViewTyped().Tags
            )
            : Math.Max(cell.move_cost, BattleTerrainRules.GetBaseMoveCost(cell.base_terrain));
        if (baseCost >= 999999)
            return "不可通行";

        int totalCost = Math.Max(
            baseCost + GetTimedTerrainCellMoveCostDelta(cell, activeUnit, currentTu),
            1
        );
        if (hoveredUnit != null && hoveredUnit != activeUnit)
            return $"移动消耗 {totalCost}（已占位）";
        return $"移动消耗 {totalCost}";
    }

    private static int GetTimedTerrainCellMoveCostDelta(
        BattleCellState cell,
        BattleUnitState activeUnit,
        int currentTu
    )
    {
        if (cell?.timed_terrain_effects == null || cell.timed_terrain_effects.Count == 0)
            return 0;
        bool unitFlies = activeUnit?.HasMovementTag(TagFly) == true;
        int maxDelta = 0;
        foreach (BattleTerrainEffectState effect in cell.timed_terrain_effects)
        {
            if (effect == null || effect.move_cost_delta <= 0)
                continue;
            if (effect.GetRemainingTuAt(currentTu) <= 0)
                continue;
            if (effect.terrain_requires_ground_contact && unitFlies)
                continue;
            maxDelta = Math.Max(maxDelta, effect.move_cost_delta);
        }
        return maxDelta;
    }

    private static void AppendTimedTerrainEffectLines(
        List<string> lines,
        BattleCellState cell,
        int currentTu
    )
    {
        foreach (var effect in cell?.timed_terrain_effects ?? new List<BattleTerrainEffectState>())
        {
            int remaining = effect?.GetRemainingTuAt(currentTu) ?? 0;
            if (remaining <= 0)
                continue;
            string effectName = !string.IsNullOrWhiteSpace(effect.display_name)
                ? effect.display_name
                : !BattleHudFormatting.IsEmpty(effect.effect_id)
                    ? effect.effect_id.ToString()
                    : "地形效果";
            if (effect.move_cost_delta > 0)
            {
                lines.Add(
                    $"{effectName} · 剩余{remaining}TU · {(effect.terrain_requires_ground_contact ? "地面" : "")}移动费用+{effect.move_cost_delta}"
                        + (effect.terrain_requires_ground_contact ? "，飞行不受影响" : "")
                );
            }
            else if (
                effect.accuracy_modifier_spec?.AppliesToKind
                == BattleAttackRollModifierApplyTarget.AttackDisadvantage
            )
            {
                lines.Add(
                    $"{effectName} · 剩余{remaining}TU · 所有合法射线均穿区时，远程攻击劣势，双方受影响"
                );
            }
            else
            {
                lines.Add($"{effectName} · 剩余{remaining}TU");
            }
        }
    }

    private static void AppendEquipmentAreaLines(
        List<string> lines,
        BattleState state,
        BattleGridService grid,
        Vector2I coord,
        int currentTu
    )
    {
        if (state?.EquipmentMovingAreaState?.Activations == null || grid == null)
            return;
        StringName playerFaction = BattleObservationRules.GetPlayerFaction(state);
        foreach (
            BattleEquipmentMovingAreaActivationState area
            in state.EquipmentMovingAreaState.Activations
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Value)
        )
        {
            if (area == null || area.ExpiresAtTu <= currentTu)
                continue;
            BattleUnitState source = state.GetUnit(area.SourceUnitId);
            if (source?.IsAlive() != true)
                continue;
            if (
                !BattleObservationRules.ResolveForFaction(state, grid, playerFaction, source)
                    .CanTarget
            )
                continue;
            if (!BattleEquipmentMovingAreaRules.CoversCell(state, grid, source, coord, area.Radius))
                continue;
            int remaining = Math.Max(area.ExpiresAtTu - currentTu, 0);
            string sourceName = BattleHudFormatting.FormatUnitName(source, "单位");
            string tagLabel = FormatDamageTagLabel(area.DamageTag);
            string tagPart = string.IsNullOrEmpty(tagLabel) ? "" : $"{tagLabel}领域 · ";
            lines.Add($"装备区域：{sourceName} · {tagPart}剩余 {remaining} TU");
        }
    }

    private static void AppendBarrierCoverageLines(
        List<string> lines,
        BattleState state,
        Vector2I coord
    )
    {
        if (state?.LayeredBarrierStore == null)
            return;
        foreach (
            BattleBarrierInstanceState barrier
            in state.LayeredBarrierStore.ValuesSorted()
                ?? Array.Empty<BattleBarrierInstanceState>()
        )
        {
            if (barrier == null || barrier.IsEmpty || barrier.RemainingTu <= 0)
                continue;
            if (!IsCoordInsideBarrier(coord, barrier))
                continue;

            List<BattleBarrierLayerState> layers = barrier.GetLayersTyped();
            layers.RemoveAll(layer => layer == null || layer.LayerId == "");
            layers.Sort(
                static (left, right) =>
                {
                    int order = left.Order.CompareTo(right.Order);
                    return order != 0
                        ? order
                        : string.CompareOrdinal(
                            left.LayerId.ToString(),
                            right.LayerId.ToString()
                        );
                }
            );
            BattleBarrierLayerState currentLayer = null;
            int activeLayerCount = 0;
            foreach (BattleBarrierLayerState layer in layers)
            {
                if (layer.Broken)
                    continue;
                activeLayerCount += 1;
                currentLayer ??= layer;
            }
            string displayName = !string.IsNullOrWhiteSpace(barrier.DisplayName)
                ? barrier.DisplayName
                : !BattleHudFormatting.IsEmpty(barrier.ProfileId)
                    ? barrier.ProfileId.ToString()
                    : "屏障";
            string ownerName = BattleHudFormatting.FormatUnitName(
                state.GetUnit(barrier.SourceUnitId),
                "未知"
            );
            string currentLayerName = currentLayer != null
                ? BarrierLayerLabel(currentLayer)
                : "全部破解";
            lines.Add(
                $"屏障：{displayName}（归属 {ownerName} · 当前 {currentLayerName} · 余 {activeLayerCount}/{layers.Count} 层 · {Math.Max(barrier.RemainingTu, 0)} TU）"
            );
        }
    }

    private static bool IsCoordInsideBarrier(Vector2I coord, BattleBarrierInstanceState barrier)
    {
        if (barrier == null)
            return false;
        Vector2I anchor = barrier.AnchorCoord;
        int radius = Mathf.Max(barrier.RadiusCells, 0);
        BattleAreaPattern pattern = BattleTypedNames.ToAreaPattern(barrier.AreaPattern);
        int dx = Mathf.Abs(coord.X - anchor.X);
        int dy = Mathf.Abs(coord.Y - anchor.Y);
        return pattern is BattleAreaPattern.Square or BattleAreaPattern.Radius
            ? Mathf.Max(dx, dy) <= radius
            : dx + dy <= radius;
    }

    private static string FormatDamageTagLabel(StringName damageTag) =>
        BattleHudFormatting.FormatDamageTag(damageTag);

    private static int GetReadOnlyAvailableMovePoints(BattleUnitState unit)
    {
        if (unit == null)
            return 0;
        int normalMovePoints = Math.Max(unit.GetCurrentMovePoints(), 0);
        if (normalMovePoints <= 0)
            return 0;
        if (BattleStatusSemanticTable.HasSkipTurnControl(unit))
            return 0;
        if (!unit.IsNormalMovementLockedThisTurnTyped())
            return normalMovePoints;
        return unit.CanUseLockedMovePointsThisTurnTyped()
            || BattleEquipmentMovementAttackRules.AllowsLockedMovement(unit)
            ? normalMovePoints
            : 0;
    }

    private static int ComputeReadOnlyStepMoveCost(
        BattleState state,
        BattleGridService grid,
        BattleUnitState unit,
        Vector2I targetCoord
    )
    {
        if (state == null || grid == null || unit == null)
            return 1;
        int moveCost = 1;
        foreach (Vector2I occupiedCoord in grid.GetUnitTargetCoords(unit, targetCoord))
        {
            BattleCellState cell = grid.GetCellState(state, occupiedCoord);
            if (cell == null)
                continue;
            moveCost = Math.Max(
                moveCost,
                BattleTerrainRules.GetUnitMoveCost(
                    cell.base_terrain,
                    unit.GetMovementTagsReadViewTyped().Tags
                )
            );
        }
        moveCost += BattleTerrainEffectSystem.GetMoveCostResultForUnitTarget(
            state,
            grid,
            unit,
            targetCoord
        ).PositiveDelta;
        foreach (StringName statusId in unit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = unit.GetStatusEffect(statusId);
            if (status != null)
                moveCost += BattleStatusSemanticTable.GetMoveCostDelta(status);
        }
        return Math.Max(moveCost, 1);
    }
}
