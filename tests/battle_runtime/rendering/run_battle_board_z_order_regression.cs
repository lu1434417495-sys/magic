using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_board_z_order_regression : LifecycleTestSceneTree
{
    private static readonly Vector2I MapSize = new(7, 7);
    private static readonly Vector2I CenterCoord = new(3, 3); // row R = 6, base depth D = 0
    private static readonly Vector2I ValidTargetCoord = new(4, 2); // row R = 6, base depth D = 0
    private static readonly Vector2I LockedTargetCoord = new(2, 4); // row R = 6, base depth D = 0
    private static readonly Vector2I FrontCliffCoord = new(3, 4); // row R = 7, face depth D + 9 = 9

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        BattleBoard2D board = null;
        BattleState state = null;
        LifecycleAuditSnapshot processBaseline = null;
        LifecycleAuditSnapshot boardBaseline = null;
        try
        {
            Root.Size = new Vector2I(1280, 720);
            processBaseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            state = BuildState();
            BattleBoardRenderSnapshot snapshot = BuildEnrichedSnapshot(state);

            PackedScene boardScene = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/ui/battle_board_2d.tscn"
            );
            boardBaseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();

            board = boardScene.Instantiate<BattleBoard2D>();
            Root.AddChild(board);
            await ProcessFrames(1);
            board._controller.PlaybackOptions.Muted = true;
            board.SetViewportSize(new Vector2(1280.0f, 720.0f));

            ConfigureBoard(board, snapshot);
            await ProcessFrames(1);

            AssertDepthHierarchy(board, "初次渲染");
            AssertTargetHighlightProportionalSizing(board);

            // ClearBoard 后节点与 render/terrain-field lease 应完全释放，不残留泄漏。
            board.ClearBoard();
            await ProcessFrames(1);
            AssertClearedState(board, boardBaseline, "ClearBoard");

            // Rebind 后再次渲染，验证 Z-Order 与高亮行为一致且二次清理同样无泄漏。
            ConfigureBoard(board, snapshot);
            await ProcessFrames(1);
            AssertDepthHierarchy(board, "Rebind 后再次渲染");

            board.ClearBoard();
            await ProcessFrames(1);
            AssertClearedState(board, boardBaseline, "Rebind 后 ClearBoard");

            board.QueueFree();
            board = null;
            await ProcessFrames(2);
            AssertAuditBaseline(boardBaseline, "QueueFree 离树后");
        }
        catch (Exception exception)
        {
            _test.Fail($"Battle board z-order regression unhandled exception: {exception}");
        }
        finally
        {
            if (board != null && GodotObject.IsInstanceValid(board))
            {
                board.ClearBoard();
                board.QueueFree();
                board = null;
                await ProcessFrames(2);
            }
            if (state != null)
            {
                BattleTestFixture.DisposeBattleState(state);
                state = null;
            }
            if (processBaseline != null)
                AssertAuditBaseline(processBaseline, "finally");
            RequestTestExit(_test.Finish("Battle board z-order regression"));
        }
    }

    private static BattleState BuildState()
    {
        BattleState state = BattleTestFixture.BuildFlatState("battle_board_z_order", MapSize);
        state.GetCell(CenterCoord).SetTerrain("forest");
        state.GetCell(FrontCliffCoord).SetBaseHeight(3);
        state.RebuildCellColumns();
        state.MarkRuntimeEdgesDirty();

        BattleUnitState ally = BattleTestFixture.BuildUnit(
            "ally_center",
            "player",
            CenterCoord,
            currentHp: 120
        );
        ally.display_name = "中阵队员";
        ally.battle_sprite_asset_id = "battle.unit.player.warrior";

        BattleUnitState target = BattleTestFixture.BuildUnit(
            "enemy_target",
            "hostile",
            ValidTargetCoord,
            currentHp: 90
        );
        target.display_name = "可选敌方";
        target.battle_sprite_asset_id = "battle.unit.enemy.wolf";

        BattleUnitState locked = BattleTestFixture.BuildUnit(
            "enemy_locked",
            "hostile",
            LockedTargetCoord,
            currentHp: 85
        );
        locked.display_name = "锁定敌方";

        BattleTestFixture.InstallUnits(state, new[] { ally }, new[] { target, locked });
        state.active_unit_id = ally.unit_id;
        state.PhaseKind = BattlePhaseKind.UnitActing;
        return state;
    }

    private static BattleBoardRenderSnapshot BuildEnrichedSnapshot(BattleState state)
    {
        BattleBoardRenderSnapshot baseSnapshot = new BattleBoardSnapshotBuilder().Build(state);
        var terrainFields = new[]
        {
            new BattleTerrainFieldVisualSnapshot(
                "z_order_sand_field",
                BattleTerrainFieldVisualKind.Sand,
                "ally_center",
                "sandstorm",
                1,
                1,
                60,
                1,
                "沙暴",
                new[] { new BattleGroundImpactCell(CenterCoord, 0) }
            ),
            new BattleTerrainFieldVisualSnapshot(
                "z_order_rime_field",
                BattleTerrainFieldVisualKind.Rime,
                "ally_center",
                "rime_field",
                1,
                2,
                60,
                1,
                "寒霜",
                new[] { new BattleGroundImpactCell(ValidTargetCoord, 0) }
            ),
        };
        var equipmentAreas = new[]
        {
            new BattleEquipmentAreaVisualSnapshot(
                "ally_center",
                "poison",
                60,
                new[] { CenterCoord }
            ),
        };
        return new BattleBoardRenderSnapshot(
            baseSnapshot.BattleId,
            baseSnapshot.MapSize,
            baseSnapshot.TerrainProfileId,
            baseSnapshot.ActiveUnitId,
            new Dictionary<Vector2I, BattleBoardCellSnapshot>(baseSnapshot.Cells),
            new Dictionary<StringName, BattleBoardUnitSnapshot>(baseSnapshot.Units),
            baseSnapshot.Edges,
            baseSnapshot.ObjectiveMarkerCoords,
            baseSnapshot.AllyUnitIds,
            baseSnapshot.Barriers
        )
        {
            SmokeCells = new[] { CenterCoord },
            EquipmentAreas = equipmentAreas,
            TerrainFields = terrainFields,
        };
    }

    private static void ConfigureBoard(BattleBoard2D board, BattleBoardRenderSnapshot snapshot)
    {
        board.Configure(
            snapshot,
            CenterCoord,
            new[] { LockedTargetCoord },
            new[] { ValidTargetCoord },
            "multi_unit",
            1,
            2,
            new Dictionary<Vector2I, string> { [ValidTargetCoord] = "命中 85%" },
            new[] { new StringName("ally_center") },
            new[] { ValidTargetCoord }
        );
        board._controller.ShowTerrainAttackRayPreview(
            new BattleTerrainAttackDisadvantageContribution(
                "ally_center",
                "sandstorm",
                1,
                "z_order_sand_field",
                1,
                new[] { CenterCoord }
            )
        );
    }

    private void AssertDepthHierarchy(BattleBoard2D board, string label)
    {
        _test.True(board.IsRenderContentReady(), $"{label}: 棋盘必须完成正式渲染。");

        BattleTerrainPaintLayer frontCliffFace = board
            .GetChildren()
            .OfType<BattleTerrainPaintLayer>()
            .FirstOrDefault(layer =>
                layer.Name.ToString().StartsWith("PaintFaceR7", StringComparison.Ordinal)
            );
        _test.True(frontCliffFace != null, $"{label}: 前一行高台 (3,4) 必须生成 PaintFaceR7 岩壁。");

        BattleTerrainPaintLayer grid = board
            .GetChildren()
            .OfType<BattleTerrainPaintLayer>()
            .FirstOrDefault(layer =>
            {
                string layerName = layer.Name.ToString();
                return layerName.StartsWith("TacticalGridH", StringComparison.Ordinal)
                    && layerName.EndsWith("R6", StringComparison.Ordinal);
            });
        Sprite2D tree = board.GetNodeOrNull<Sprite2D>("PaintedOak_3_3");
        Node2D centerUnit = board.unit_layer?.GetNodeOrNull<Node2D>("ally_center");
        Node2D targetUnit = board.unit_layer?.GetNodeOrNull<Node2D>("enemy_target");
        Control healthBar = targetUnit?.GetNodeOrNull<Control>(BattleUnitTokenParts.HealthBarName);

        _test.True(grid != null, $"{label}: 应存在同格战术格线 TacticalGridH*R6。");
        _test.True(tree != null, $"{label}: 应存在同格森林树木 PaintedOak_3_3。");
        _test.True(centerUnit != null, $"{label}: 应存在同格单位 ally_center。");
        _test.True(targetUnit != null, $"{label}: 应存在目标单位 enemy_target。");
        _test.True(healthBar != null, $"{label}: 目标单位应存在血条 HealthBarRoot。");
        if (
            frontCliffFace == null
            || grid == null
            || tree == null
            || centerUnit == null
            || targetUnit == null
            || healthBar == null
        )
            return;

        int gridZ = EffectiveZ(grid);
        int treeZ = EffectiveZ(tree);
        int unitZ = EffectiveZ(centerUnit);
        int targetUnitZ = EffectiveZ(targetUnit);
        int frontCliffZ = EffectiveZ(frontCliffFace);
        int healthBarZ = EffectiveZ(healthBar);

        _test.True(
            gridZ < treeZ && treeZ < unitZ && unitZ < frontCliffZ,
            $"{label}: 基础深度序列应满足 grid({gridZ}) < tree({treeZ}) < unit({unitZ}) < frontCliff({frontCliffZ})。"
        );
        _test.Eq(unitZ, targetUnitZ, $"{label}: 同一对角线行(R=6)的单位应共享相同深度。");

        // 1. 持续地面特效：烟雾、装备区、沙暴场、寒霜场、沙暴干扰预览。
        var smokeFill = board.unit_layer.GetNodeOrNull<Polygon2D>("ConcealmentSmoke_3_3");
        var smokeOutline = board.unit_layer.GetNodeOrNull<Line2D>("ConcealmentSmokeOutline_3_3");
        var equipFill = board.unit_layer.GetNodeOrNull<Polygon2D>("EquipmentArea_3_3");
        var equipOutline = board.unit_layer.GetNodeOrNull<Line2D>("EquipmentAreaOutline_3_3");
        var sandField = board.unit_layer.GetNodeOrNull<Node2D>("SandField_3_3");
        var rimeField = board.unit_layer.GetNodeOrNull<Node2D>("RimeField_4_2");
        var rayPreview = board.unit_layer.GetNodeOrNull<Line2D>("SandInterferencePreview_3_3");

        AssertGroundOverlayZ(smokeFill, "ConcealmentSmoke_3_3", gridZ, unitZ, frontCliffZ, label);
        AssertGroundOverlayZ(
            smokeOutline,
            "ConcealmentSmokeOutline_3_3",
            gridZ,
            unitZ,
            frontCliffZ,
            label
        );
        if (smokeFill != null && smokeOutline != null)
        {
            _test.True(
                EffectiveZ(smokeFill) < EffectiveZ(smokeOutline),
                $"{label}: 烟雾描边应位于烟雾填充之上。"
            );
        }

        AssertGroundOverlayZ(equipFill, "EquipmentArea_3_3", gridZ, unitZ, frontCliffZ, label);
        AssertGroundOverlayZ(
            equipOutline,
            "EquipmentAreaOutline_3_3",
            gridZ,
            unitZ,
            frontCliffZ,
            label
        );
        if (equipFill != null && equipOutline != null)
        {
            _test.True(
                EffectiveZ(equipFill) < EffectiveZ(equipOutline),
                $"{label}: 装备区描边应位于装备区填充之上。"
            );
        }

        AssertGroundOverlayZ(sandField, "SandField_3_3", gridZ, unitZ, frontCliffZ, label);
        AssertGroundOverlayZ(rimeField, "RimeField_4_2", gridZ, targetUnitZ, frontCliffZ, label);

        _test.True(rayPreview != null, $"{label}: 应渲染沙暴干扰预览线 SandInterferencePreview_3_3。");
        if (rayPreview != null)
        {
            int rayZ = EffectiveZ(rayPreview);
            _test.True(
                rayZ > gridZ && rayZ < treeZ && rayZ < unitZ && rayZ < frontCliffZ,
                $"{label}: 沙暴干扰预览线 Z({rayZ}) 应位于格线({gridZ})之上且低于树木({treeZ})/单位({unitZ})/前景岩壁({frontCliffZ})。"
            );
        }

        // 2. 目标高亮层不再钉死在 Z=4095；所有贴地高亮按格深度渲染并严格低于单位、血条与前景岩壁。
        _test.Eq(
            board.target_highlight_layer.ZIndex,
            0,
            $"{label}: TargetHighlightLayer 不得再使用全局固定 Z=4095。"
        );
        _test.True(
            board.target_highlight_layer.ZAsRelative,
            $"{label}: TargetHighlightLayer 应保持相对 Z 排序。"
        );

        var groundHighlights = new (string Name, CanvasItem Node)[]
        {
            (
                "ValidTarget_4_2",
                board.target_highlight_layer.GetNodeOrNull<Polygon2D>("ValidTarget_4_2")
            ),
            (
                "EffectPreview_4_2",
                board.target_highlight_layer.GetNodeOrNull<Polygon2D>("EffectPreview_4_2")
            ),
            (
                "LockedTarget_2_4",
                board.target_highlight_layer.GetNodeOrNull<Polygon2D>("LockedTarget_2_4")
            ),
            (
                "ConfirmReady_3_3",
                board.target_highlight_layer.GetNodeOrNull<Polygon2D>("ConfirmReady_3_3")
            ),
            (
                "CoordinatedActor_ally_center_3_3",
                board.target_highlight_layer.GetNodeOrNull<Polygon2D>(
                    "CoordinatedActor_ally_center_3_3"
                )
            ),
            (
                "CoordinatedActorOutline_ally_center_3_3",
                board.target_highlight_layer.GetNodeOrNull<Line2D>(
                    "CoordinatedActorOutline_ally_center_3_3"
                )
            ),
        };
        foreach ((string name, CanvasItem node) in groundHighlights)
        {
            _test.True(node != null, $"{label}: 应存在贴地目标高亮节点 {name}。");
            if (node == null)
                continue;
            int z = EffectiveZ(node);
            _test.True(node.ZAsRelative, $"{label}: {name} 必须使用相对格深度而非绝对 Z。");
            _test.Ne(z, 4095, $"{label}: {name} 不得使用绝对 Z=4095。");
            _test.True(
                z > gridZ && z < treeZ && z < unitZ && z < frontCliffZ && z < healthBarZ,
                $"{label}: {name} 有效 Z({z}) 应位于格线({gridZ})之上且严格低于树木({treeZ})/单位({unitZ})/前景岩壁({frontCliffZ})/血条({healthBarZ})。"
            );
        }

        // 3. HitBadge 保留在高层绝对 Z=4095，不与贴地高亮混层且位于血条之上。
        Control hitBadge = board.target_highlight_layer.GetNodeOrNull<Control>("HitBadge_4_2");
        _test.True(hitBadge != null, $"{label}: 应存在命中率徽标 HitBadge_4_2。");
        if (hitBadge != null)
        {
            _test.False(hitBadge.ZAsRelative, $"{label}: HitBadge 应使用绝对 Z 独立于贴地高亮层。");
            _test.Eq(EffectiveZ(hitBadge), 4095, $"{label}: HitBadge 应保持在最高层 Z=4095。");
            _test.True(
                EffectiveZ(hitBadge) > healthBarZ,
                $"{label}: HitBadge({EffectiveZ(hitBadge)}) 应位于血条({healthBarZ})之上。"
            );
        }
    }

    private void AssertGroundOverlayZ(
        CanvasItem node,
        string name,
        int gridZ,
        int unitZ,
        int frontCliffZ,
        string label
    )
    {
        _test.True(node != null, $"{label}: 应渲染贴地持续特效 {name}。");
        if (node == null)
            return;
        int z = EffectiveZ(node);
        _test.True(
            z < gridZ && z < unitZ && z < frontCliffZ,
            $"{label}: {name} 有效 Z({z}) 必须严格低于格线({gridZ})、同格单位({unitZ})与前一行岩壁({frontCliffZ})。"
        );
    }

    private void AssertTargetHighlightProportionalSizing(BattleBoard2D board)
    {
        BattleBoardRenderProfile profile = board._controller._render_profile;
        Vector2 originalHalfSize = profile.tile_half_size;
        try
        {
            var defaultHighlight = board.target_highlight_layer.GetNodeOrNull<Polygon2D>(
                "ValidTarget_4_2"
            );
            _test.True(defaultHighlight != null, "默认 profile 下应存在 ValidTarget_4_2。");
            if (defaultHighlight == null)
                return;

            Vector2 defaultExtents = ComputePolygonHalfExtents(defaultHighlight.Polygon);
            float defaultRatioX = defaultExtents.X / originalHalfSize.X;
            float defaultRatioY = defaultExtents.Y / originalHalfSize.Y;

            _test.True(
                defaultExtents.X > 28.0f * 3.0f && defaultExtents.Y > 13.0f * 3.0f,
                $"可选目标菱形({defaultExtents})不应退化为旧硬编码小菱形 (28, 13)。"
            );
            _test.True(
                defaultRatioX > 0.7f && defaultRatioX < 0.98f,
                $"可选目标菱形横向占比({defaultRatioX:F3})应清晰覆盖格面主体并保留合理边距。"
            );
            _test.True(
                Mathf.Abs(defaultRatioX - defaultRatioY) <= 0.005f,
                $"可选目标菱形应保持与 tile_half_size 一致的等距宽高比 ({defaultRatioX:F3} vs {defaultRatioY:F3})。"
            );

            // 改变 profile.tile_half_size 后重绘高亮，验证菱形尺寸严格按 tile_half_size 等比缩放。
            Vector2 scaledHalfSize = new(originalHalfSize.X * 1.5f, originalHalfSize.Y * 1.5f);
            profile.tile_half_size = scaledHalfSize;
            board.UpdateSelection(
                CenterCoord,
                new[] { LockedTargetCoord },
                new[] { ValidTargetCoord },
                "multi_unit",
                1,
                2,
                new Dictionary<Vector2I, string> { [ValidTargetCoord] = "命中 85%" },
                new[] { new StringName("ally_center") },
                new[] { ValidTargetCoord }
            );

            var scaledHighlight = board.target_highlight_layer.GetNodeOrNull<Polygon2D>(
                "ValidTarget_4_2"
            );
            _test.True(scaledHighlight != null, "缩放 tile_half_size 后应重绘 ValidTarget_4_2。");
            if (scaledHighlight != null)
            {
                Vector2 scaledExtents = ComputePolygonHalfExtents(scaledHighlight.Polygon);
                _test.True(
                    Mathf.Abs(scaledExtents.X - defaultExtents.X * 1.5f) <= 0.05f
                        && Mathf.Abs(scaledExtents.Y - defaultExtents.Y * 1.5f) <= 0.05f,
                    $"可选目标菱形应与 tile_half_size 等比缩放：期望 {defaultExtents * 1.5f}，实际 {scaledExtents}。"
                );
            }
        }
        finally
        {
            profile.tile_half_size = originalHalfSize;
        }
    }

    private void AssertClearedState(
        BattleBoard2D board,
        LifecycleAuditSnapshot baseline,
        string label
    )
    {
        _test.Eq(
            board.target_highlight_layer?.GetChildCount() ?? -1,
            0,
            $"{label}: target_highlight_layer 下不得残留任何高亮或 HitBadge 节点。"
        );
        _test.Eq(
            board.unit_layer?.GetChildCount() ?? -1,
            0,
            $"{label}: unit_layer 下不得残留任何单位、烟雾、装备区或地形场节点。"
        );
        _test.Eq(
            board._controller.PersistentTerrainFieldCount,
            0,
            $"{label}: 持续地形场控制器计数应归零。"
        );
        AssertAuditBaseline(baseline, label);
    }

    private void AssertAuditBaseline(LifecycleAuditSnapshot baseline, string label)
    {
        LifecycleAuditSnapshot actual = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(
            actual.ActiveOwnerCount,
            baseline.ActiveOwnerCount,
            $"{label}: ActiveOwnerCount 应回到 baseline。"
        );
        _test.Eq(
            actual.ActiveScopeCount,
            baseline.ActiveScopeCount,
            $"{label}: ActiveScopeCount 应回到 baseline。"
        );
        _test.Eq(
            actual.ActiveLeaseCount,
            baseline.ActiveLeaseCount,
            $"{label}: ActiveLeaseCount 应回到 baseline。"
        );
    }

    private static Vector2 ComputePolygonHalfExtents(Vector2[] polygon)
    {
        float maxX = 0.0f;
        float maxY = 0.0f;
        foreach (Vector2 point in polygon ?? Array.Empty<Vector2>())
        {
            maxX = Mathf.Max(maxX, Mathf.Abs(point.X));
            maxY = Mathf.Max(maxY, Mathf.Abs(point.Y));
        }
        return new Vector2(maxX, maxY);
    }

    private static int EffectiveZ(CanvasItem item)
    {
        int z = item.ZIndex;
        if (!item.ZAsRelative)
            return z;
        Node parent = item.GetParent();
        while (parent is CanvasItem parentItem)
        {
            z += parentItem.ZIndex;
            if (!parentItem.ZAsRelative)
                break;
            parent = parentItem.GetParent();
        }
        return z;
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
