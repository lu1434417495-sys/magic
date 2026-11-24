using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_p1_board_hover_path_and_threat_regression : LifecycleTestSceneTree
{
    private static readonly Vector2I MapSize = new(7, 7);
    private static readonly Vector2I AllyCoord = new(2, 3);
    private static readonly Vector2I ForestCoord = new(3, 3);
    private static readonly Vector2I MudCoord = new(4, 3);
    private static readonly Vector2I DeepWaterCoord = new(2, 4);
    private static readonly Vector2I FrontCliffCoord = new(3, 4);
    private static readonly Vector2I EnemyCoord = new(5, 3);

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        BattleBoard2D board = null;
        BattleState state = null;
        BattleHoverPreviewOverlay overlay = null;
        LifecycleAuditSnapshot processBaseline = null;
        LifecycleAuditSnapshot boardBaseline = null;
        try
        {
            Root.Size = new Vector2I(1280, 720);
            processBaseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            state = BuildTestState(out BattleUnitState ally, out BattleUnitState enemy);

            TestTileDetailProjection(state, ally, enemy);
            TestMovementPathPreviewProjection(state, ally);

            BattleBoardRenderSnapshot snapshot = new BattleBoardSnapshotBuilder().Build(state);
            TestBoardSnapshotShieldProjection(snapshot, ally.unit_id, enemy.unit_id);

            PackedScene boardScene = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/ui/battle_board_2d.tscn"
            );
            boardBaseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            board = boardScene.Instantiate<BattleBoard2D>();
            Root.AddChild(board);
            await ProcessFrames(1);
            board._controller.PlaybackOptions.Muted = true;
            board.SetViewportSize(new Vector2(1280.0f, 720.0f));
            board.Configure(snapshot, AllyCoord);
            await ProcessFrames(1);

            TestBoardShieldSegmentRendering(board, ally.unit_id, enemy.unit_id);
            TestBoardHoverCursorPathAndThreatOverlays(board, state, ally);

            board.ClearBoard();
            await ProcessFrames(1);
            AssertClearedBoard(board, boardBaseline, "ClearBoard");

            board.QueueFree();
            board = null;
            await ProcessFrames(2);
            AssertAuditBaseline(boardBaseline, "Board QueueFree");

            overlay = new BattleHoverPreviewOverlay();
            Root.AddChild(overlay);
            overlay._Ready();
            TestHoverOverlayCards(overlay, state, ally, enemy);
            overlay.Free();
            overlay = null;
        }
        catch (Exception exception)
        {
            _test.Fail($"P1 board hover/path/threat regression unhandled exception: {exception}");
        }
        finally
        {
            if (overlay != null && GodotObject.IsInstanceValid(overlay))
            {
                overlay.Free();
                overlay = null;
            }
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
            RequestTestExit(_test.Finish("Battle P1 board hover, path, shield and threat regression"));
        }
    }

    private static BattleState BuildTestState(
        out BattleUnitState ally,
        out BattleUnitState enemy
    )
    {
        BattleState state = BattleTestFixture.BuildFlatState("battle_p1_board_hover", MapSize);
        foreach (BattleCellState cell in state.Cells())
            cell.SetBaseHeight(2);
        state.GetCell(ForestCoord).SetTerrain("forest");
        state.GetCell(MudCoord).SetTerrain("mud");
        state.GetCell(MudCoord).SetBaseHeight(4);
        state.GetCell(DeepWaterCoord).SetTerrain("deep_water");
        state.GetCell(DeepWaterCoord).SetBaseHeight(1);
        state.GetCell(FrontCliffCoord).SetBaseHeight(5);

        state.GetCell(ForestCoord).timed_terrain_effects.Add(
            new BattleTerrainEffectState
            {
                field_instance_id = "test_rime_field",
                effect_id = "rime_ground",
                effect_type = "timed_terrain",
                display_name = "寒霜地",
                remaining_tu = 45,
                move_cost_delta = 1,
                terrain_requires_ground_contact = true,
                field_created_tu = 0,
                field_lifetime_updated_tu = 0,
                lifetime_policy = "timed",
            }
        );

        state.RebuildCellColumns();
        state.MarkRuntimeEdgesDirty();

        ally = BattleTestFixture.BuildUnit("ally_hero", "player", AllyCoord, currentHp: 80);
        ally.display_name = "先锋剑士";
        ally.control_mode = "manual";
        ally.attribute_snapshot.SetValue("hp_max", 100);
        ally.SetCurrentMovePoints(4);
        ally.ReplaceShieldStateTyped(30, 40, 60, "arcane_ward", ally.unit_id, "arcane_shield");

        enemy = BattleTestFixture.BuildUnit("enemy_raider", "hostile", EnemyCoord, currentHp: 75);
        enemy.display_name = "劫掠者";
        enemy.attribute_snapshot.SetValue("hp_max", 75);
        enemy.SetCurrentMovePoints(3);

        BattleTestFixture.InstallUnits(state, new[] { ally }, new[] { enemy });
        state.active_unit_id = ally.unit_id;
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.timeline.current_tu = 10;

        ally.ConcealmentState.SmokeFields.Add(
            new BattleConcealmentField
            {
                SourceKey = "test_smoke",
                CreatorUnitId = ally.unit_id,
                ExpiresAtTu = 120,
                Cells = new List<Vector2I> { ForestCoord },
            }
        );

        state.EquipmentMovingAreaState.Activations["test_viper_area"] =
            new BattleEquipmentMovingAreaActivationState(
                SourceUnitId: ally.unit_id,
                SourceEquipmentInstanceId: "eq_viper",
                SourceEffectiveKey: "eq_viper",
                SourceKind: EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                BindingId: "viper_binding",
                AreaId: "viper_area",
                ReplacementGroupId: "viper_group",
                ActivatedSourceStatusId: "viper_active",
                Priority: 1,
                StartTu: 0,
                ExpiresAtTu: 85,
                Radius: 1,
                ContactIntervalTu: 20,
                TargetTeamFilter: "enemy",
                DamageDiceCount: 1,
                DamageDiceSides: 6,
                DamageTag: "poison",
                SaveDc: 14,
                SaveAbility: "constitution",
                SaveTag: "poison",
                HalfDamageOnSaveSuccess: true,
                IgnoreHalfResistance: false,
                SaveFailureStatusId: "",
                SaveFailureStatusDurationTu: 0,
                MovementCapacityDelta: 0,
                SourceArmorClassBonus: 0
            );

        var layer = new BattleBarrierLayerState
        {
            LayerId = "layer_frost",
            DisplayName = "霜幕层",
            Order = 1,
            Broken = false,
        };
        var barrier = new BattleBarrierInstanceState
        {
            BarrierInstanceId = "test_barrier",
            ProfileId = "prism_barrier",
            DisplayName = "棱光屏障",
            SourceUnitId = ally.unit_id,
            SourceSkillId = "prism_wall",
            AnchorCoord = ForestCoord,
            RadiusCells = 1,
            AreaPattern = "square",
            RemainingTu = 50,
            CreatedTu = 0,
            SaveDc = 15,
        };
        barrier.SetLayers(new[] { layer });
        state.LayeredBarrierStore.Put(barrier.BarrierInstanceId, barrier);
        return state;
    }

    private void TestTileDetailProjection(
        BattleState state,
        BattleUnitState ally,
        BattleUnitState enemy
    )
    {
        string forestDetail = BattleHudBoardInfoProjector.BuildTileDetailText(
            state,
            state.GetCell(ForestCoord),
            ally,
            null
        );
        _test.True(forestDetail.Contains("森林"), $"森林格应包含地形名：{forestDetail}");
        _test.True(forestDetail.Contains("高程 2"), $"森林格应包含高程：{forestDetail}");
        _test.True(forestDetail.Contains("同高"), $"同高地格应标注同高：{forestDetail}");
        _test.True(forestDetail.Contains("移动消耗 2"), $"寒霜地叠加后应显示移动消耗 2：{forestDetail}");
        _test.True(forestDetail.Contains("浓烟"), $"烟雾格应显示浓烟：{forestDetail}");
        _test.True(forestDetail.Contains("寒霜地"), $"限时地形效果应显示名称：{forestDetail}");
        _test.True(forestDetail.Contains("装备区域"), $"装备区域覆盖格应显示装备区域：{forestDetail}");
        _test.True(forestDetail.Contains("棱光屏障") && forestDetail.Contains("霜幕层") && forestDetail.Contains("先锋剑士"),
            $"屏障覆盖格应显示屏障名、归属与当前层：{forestDetail}");

        string mudDetail = BattleHudBoardInfoProjector.BuildTileDetailText(
            state,
            state.GetCell(MudCoord),
            ally,
            null
        );
        _test.True(mudDetail.Contains("泥沼"), $"泥沼格应包含地形名：{mudDetail}");
        _test.True(mudDetail.Contains("高程 4"), $"高台泥沼应包含高程 4：{mudDetail}");
        _test.True(mudDetail.Contains("高差 +2"), $"高于行动单位 2 格应标注高差 +2：{mudDetail}");
        _test.True(mudDetail.Contains("移动消耗 2"), $"泥沼基础移动消耗应为 2：{mudDetail}");

        string deepWaterDetail = BattleHudBoardInfoProjector.BuildTileDetailText(
            state,
            state.GetCell(DeepWaterCoord),
            ally,
            null
        );
        _test.True(deepWaterDetail.Contains("深水"), $"深水格应包含地形名：{deepWaterDetail}");
        _test.True(deepWaterDetail.Contains("高差 -1"), $"低于行动单位 1 格应标注高差 -1：{deepWaterDetail}");
        _test.True(deepWaterDetail.Contains("不可通行"), $"陆行单位查看深水应标注不可通行：{deepWaterDetail}");

        string tileText = BattleHudBoardInfoProjector.BuildTileText(
            EnemyCoord,
            state.GetCell(EnemyCoord),
            enemy,
            state
        );
        _test.True(tileText.Contains("地格") && tileText.Contains("平地") && tileText.Contains("劫掠者"),
            $"BuildTileText 应保留地格/地形/占位信息：{tileText}");
    }

    private void TestMovementPathPreviewProjection(BattleState state, BattleUnitState ally)
    {
        Vector2I beforeCoord = ally.GetAnchorCoord();
        int beforeMovePoints = ally.GetCurrentMovePoints();

        // (2,3) -> (3,3) costs 2 (forest 1 + rime 1), reachable within 4 move points.
        var reachable = BattleHudBoardInfoProjector.BuildMovementPathPreview(
            state,
            ally,
            ForestCoord
        );
        _test.Eq(reachable.MoveCost, 2, "森林+寒霜格移动路径总消耗应为 2。");
        _test.Eq(reachable.RemainingMovePoints, 4, "应返回当前可用移动点 4。");
        _test.True(reachable.PathCoords.Count >= 2, "可达格应返回有效路径坐标。");
        _test.Eq(reachable.PathCoords[0], AllyCoord, "路径起点应为行动单位当前坐标。");
        _test.Eq(reachable.PathCoords[^1], ForestCoord, "路径终点应为悬停目标格。");

        // Multi-step path on flat land: (2,3) -> (2,2) -> (2,1) -> (2,0) = cost 3.
        Vector2I flatTarget = new(2, 0);
        var flatPath = BattleHudBoardInfoProjector.BuildMovementPathPreview(
            state,
            ally,
            flatTarget
        );
        _test.Eq(flatPath.MoveCost, 3, "三格平地路径总消耗应为 3。");
        _test.Eq(flatPath.RemainingMovePoints, 4, "剩余可用移动点应为 4。");
        _test.Eq(flatPath.PathCoords.Count, 4, "三步路径应包含起点在内的 4 个坐标。");

        // Unreachable: deep water, self tile, and occupied enemy tile.
        var deepWaterPath = BattleHudBoardInfoProjector.BuildMovementPathPreview(
            state,
            ally,
            DeepWaterCoord
        );
        _test.Eq(deepWaterPath.MoveCost, -1, "深水不可达时应返回 -1。");
        _test.Eq(deepWaterPath.PathCoords.Count, 0, "深水不可达时路径应为空。");

        var selfPath = BattleHudBoardInfoProjector.BuildMovementPathPreview(state, ally, AllyCoord);
        _test.Eq(selfPath.MoveCost, -1, "悬停自身所在格不应生成移动路径。");

        var occupiedPath = BattleHudBoardInfoProjector.BuildMovementPathPreview(
            state,
            ally,
            EnemyCoord
        );
        _test.Eq(occupiedPath.MoveCost, -1, "悬停敌方占位格不应生成移动路径。");

        // Pure read-only guarantee.
        _test.Eq(ally.GetAnchorCoord(), beforeCoord, "路径预览不得修改单位位置。");
        _test.Eq(ally.GetCurrentMovePoints(), beforeMovePoints, "路径预览不得消耗移动点。");
    }

    private void TestBoardSnapshotShieldProjection(
        BattleBoardRenderSnapshot snapshot,
        StringName allyId,
        StringName enemyId
    )
    {
        BattleBoardUnitSnapshot allySnap = snapshot.GetUnit(allyId);
        BattleBoardUnitSnapshot enemySnap = snapshot.GetUnit(enemyId);
        _test.True(allySnap != null, "棋盘快照应包含我方单位。");
        _test.Eq(allySnap.CurrentShield, 30, "棋盘单位快照应投影当前护盾值。");
        _test.Eq(allySnap.MaxShield, 40, "棋盘单位快照应投影最大护盾值。");
        _test.Eq(allySnap.ShieldRemainingTu, 60, "棋盘单位快照应投影护盾剩余 TU。");
        _test.True(enemySnap != null, "棋盘快照应包含敌方单位。");
        _test.Eq(enemySnap.CurrentShield, 0, "无护盾单位 CurrentShield 应为 0。");
    }

    private void TestBoardShieldSegmentRendering(
        BattleBoard2D board,
        StringName allyId,
        StringName enemyId
    )
    {
        Node2D allyToken = board.unit_layer?.GetNodeOrNull<Node2D>(allyId.ToString());
        Control allyBar = allyToken?.TokenHealthBar();
        _test.True(allyBar != null, "护盾单位应存在血条根节点。");
        ColorRect shieldFill = allyBar?.GetNodeOrNull<ColorRect>("HealthBarShieldFill");
        ColorRect shieldRim = allyBar?.GetNodeOrNull<ColorRect>("HealthBarShieldRim");
        Label hpText = allyToken?.TokenHealthText();
        _test.True(shieldFill != null && shieldFill.Size.X > 0.0f, "有护盾单位的血条应渲染天青护盾段。");
        _test.True(shieldRim != null && shieldRim.Size.X > 0.0f, "有护盾单位的血条应渲染护盾高光顶条。");
        _test.Eq(hpText?.Text, "80/100", "有护盾单位应保留原有 HP 文本契约。");

        Node2D enemyToken = board.unit_layer?.GetNodeOrNull<Node2D>(enemyId.ToString());
        Control enemyBar = enemyToken?.TokenHealthBar();
        _test.True(
            enemyBar?.GetNodeOrNull<ColorRect>("HealthBarShieldFill") == null,
            "无护盾单位不应渲染护盾段。"
        );
    }

    private void TestBoardHoverCursorPathAndThreatOverlays(
        BattleBoard2D board,
        BattleState state,
        BattleUnitState ally
    )
    {
        BattleTerrainPaintLayer frontCliffFace = board
            .GetChildren()
            .OfType<BattleTerrainPaintLayer>()
            .FirstOrDefault(layer =>
                layer.Name.ToString().StartsWith("PaintFaceR7", StringComparison.Ordinal)
            );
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
        Node2D allyToken = board.unit_layer?.GetNodeOrNull<Node2D>(ally.unit_id.ToString());

        _test.True(frontCliffFace != null && grid != null && tree != null && allyToken != null,
            "基础地形格线、树木、单位与前景岩壁必须就绪以便校验贴地深度。");
        if (frontCliffFace == null || grid == null || tree == null || allyToken == null)
            return;

        int gridZ = EffectiveZ(grid);
        int treeZ = EffectiveZ(tree);
        int frontCliffZ = EffectiveZ(frontCliffFace);

        // 1. Hover tile cursor on (3,3) (row R=6)
        board.SetHoverTileCoord(ForestCoord);
        var cursorFill = board.unit_layer.GetNodeOrNull<Polygon2D>("HoverTileCursorFill_3_3");
        var cursorOutline = board.unit_layer.GetNodeOrNull<Line2D>("HoverTileCursorOutline_3_3");
        _test.True(cursorFill != null && cursorOutline != null, "SetHoverTileCoord 应渲染悬停格填充与描边光标。");
        if (cursorOutline != null)
        {
            int cursorZ = EffectiveZ(cursorOutline);
            _test.True(cursorOutline.ZAsRelative, "悬停格光标应使用相对贴地深度。");
            _test.True(
                cursorZ > gridZ && cursorZ < treeZ && cursorZ < frontCliffZ,
                $"悬停格光标 Z({cursorZ}) 应高于格线({gridZ})且低于树木({treeZ})与前景岩壁({frontCliffZ})。"
            );
        }

        // 2. Movement path preview from (2,3) -> (2,2) -> (2,1) -> (2,0)
        var pathPreview = BattleHudBoardInfoProjector.BuildMovementPathPreview(
            state,
            ally,
            new Vector2I(2, 0)
        );
        board.SetMovementPathPreview(
            pathPreview.PathCoords,
            pathPreview.MoveCost,
            pathPreview.RemainingMovePoints
        );
        var pathSeg = board.unit_layer.GetNodeOrNull<Line2D>("MovePathSegment_0_0");
        var pathArrow = board.unit_layer.GetNodeOrNull<Line2D>("MovePathArrow_0");
        var pathDest = board.unit_layer.GetNodeOrNull<Line2D>("MovePathDestOutline_2_0");
        var costBadge = board.unit_layer.GetNodeOrNull<PanelContainer>("MovePathCostBadge");
        var costLabel = costBadge?.FindChild("MovePathCostLabel", recursive: true, owned: false) as Label;
        _test.True(pathSeg != null && pathArrow != null && pathDest != null, "应渲染虚线移动路径、方向箭头与终点框。");
        _test.True(pathSeg?.ZAsRelative == true, "移动路径线段应使用相对贴地深度。");
        _test.True(costBadge != null, "移动路径终点应渲染消耗徽标。");
        _test.False(costBadge?.ZAsRelative ?? true, "移动消耗徽标应使用高层绝对 Z。");
        _test.Eq(costLabel?.Text, "移动 3/4", "移动消耗徽标文本应为 '移动 3/4'。");

        // 3. Enemy threat range overlay covering ForestCoord (3,3) and (4,3)
        board.SetThreatRangeOverlay(new[] { ForestCoord, MudCoord });
        var threatFill = board.unit_layer.GetNodeOrNull<Polygon2D>("ThreatRangeFill_3_3");
        var threatOutline = board.unit_layer.GetNodeOrNull<Line2D>("ThreatRangeOutline_3_3");
        _test.True(threatFill != null && threatOutline != null, "SetThreatRangeOverlay 应渲染敌方威胁范围高亮。");
        if (threatFill != null)
        {
            int threatZ = EffectiveZ(threatFill);
            _test.True(threatFill.ZAsRelative, "威胁范围高亮应使用相对贴地深度。");
            _test.True(
                threatZ > gridZ && threatZ < treeZ && threatZ < frontCliffZ,
                $"威胁范围高亮 Z({threatZ}) 应高于格线({gridZ})且低于树木({treeZ})与前景岩壁({frontCliffZ})。"
            );
        }

        // 4. ClearHoverOverlays cleans all three while keeping unit tokens.
        board.ClearHoverOverlays();
        _test.True(board.unit_layer.GetNodeOrNull("HoverTileCursorOutline_3_3") == null, "ClearHoverOverlays 应清除悬停光标。");
        _test.True(board.unit_layer.GetNodeOrNull("MovePathCostBadge") == null, "ClearHoverOverlays 应清除移动路径预览。");
        _test.True(board.unit_layer.GetNodeOrNull("ThreatRangeFill_3_3") == null, "ClearHoverOverlays 应清除威胁范围高亮。");
        _test.True(board.unit_layer.GetNodeOrNull(ally.unit_id.ToString()) != null, "ClearHoverOverlays 不得误删单位节点。");
    }

    private void TestHoverOverlayCards(
        BattleHoverPreviewOverlay overlay,
        BattleState state,
        BattleUnitState ally,
        BattleUnitState enemy
    )
    {
        // 1. Unit hover card with shield, combat stats, resistances, threat range hint, and hit breakdown.
        var targetUnit = new BattleHoverTargetUnitSnapshot(
            UnitId: enemy.unit_id,
            Name: enemy.display_name,
            Glyph: "劫",
            PortraitKey: "",
            PrimaryColor: new Color(0.2f, 0.2f, 0.2f, 1.0f),
            EdgeColor: new Color(0.9f, 0.4f, 0.2f, 1.0f),
            HpCurrent: 75,
            HpMax: 75,
            MpCurrent: 0,
            MpMax: 1,
            MpVisible: false,
            StaminaCurrent: 30,
            StaminaMax: 40,
            AuraCurrent: 0,
            AuraMax: 1,
            AuraVisible: false,
            ApCurrent: 2,
            ApMax: 2,
            IsEnemy: true,
            IsSelf: false,
            ShieldCurrent: 25,
            ShieldMax: 40,
            ShieldRemainingTu: 60,
            ArmorClass: 15,
            CombatStatsText: "AC 15 · 攻击 +6 · 强韧 +4 / 反射 +3 / 意志 +2 · 长刀",
            ResistancesText: "抗性：火焰 · 弱点：寒冰",
            ThreatRangeCoords: new[] { ForestCoord, MudCoord }
        );
        var unitHover = new BattleHoverSnapshot(
            hoverCoord: EnemyCoord,
            hoverIsValidTarget: true,
            hasSelectedSkill: true,
            hitPreview: BattlePresentationPayload.Empty,
            hitStageRates: new[] { 78 },
            hitBadgeText: "命中 78%",
            fateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
            saveBranchPreview: BattlePresentationPayload.Empty,
            saveBranchPreviewText: "",
            damageMin: 12,
            damageMax: 18,
            damageText: "伤害 12-18",
            targetUnit: targetUnit,
            hitBreakdownText: "基础 +6 · 高地 +2 vs AC 15"
        );
        overlay.ApplyPreview(unitHover);
        _test.True(overlay.Visible, "单位技能悬停应显示悬停浮层。");
        string unitCardText = CollectVisibleLabelText(overlay);
        _test.True(unitCardText.Contains("护盾 25/40 (剩60 TU)"), $"悬停卡应显示护盾：{unitCardText}");
        _test.True(unitCardText.Contains("AC 15"), $"悬停卡应显示战斗属性：{unitCardText}");
        _test.True(unitCardText.Contains("抗性：火焰"), $"悬停卡应显示抗性/弱点：{unitCardText}");
        _test.True(unitCardText.Contains("已标出敌方威胁范围"), $"敌方悬停卡应显示威胁范围提示：{unitCardText}");
        _test.True(unitCardText.Contains("基础 +6 · 高地 +2 vs AC 15"), $"技能悬停卡应显示命中拆解：{unitCardText}");

        // 2. Empty reachable terrain tile hover card (no unit, no skill).
        string forestDetail = BattleHudBoardInfoProjector.BuildTileDetailText(
            state,
            state.GetCell(ForestCoord),
            ally,
            null
        );
        var pathPreview = BattleHudBoardInfoProjector.BuildMovementPathPreview(
            state,
            ally,
            ForestCoord
        );
        var emptyTileHover = new BattleHoverSnapshot(
            hoverCoord: ForestCoord,
            hoverIsValidTarget: false,
            hasSelectedSkill: false,
            hitPreview: BattlePresentationPayload.Empty,
            hitStageRates: Array.Empty<int>(),
            hitBadgeText: "",
            fateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
            saveBranchPreview: BattlePresentationPayload.Empty,
            saveBranchPreviewText: "",
            damageMin: 0,
            damageMax: 0,
            damageText: "",
            targetUnit: null,
            tileDetailText: forestDetail,
            movementPathCoords: pathPreview.PathCoords,
            movementPathCost: pathPreview.MoveCost,
            activeUnitMoveRemaining: pathPreview.RemainingMovePoints
        );
        overlay.ApplyPreview(emptyTileHover);
        _test.True(overlay.Visible, "空地形格含地形详情或移动消耗时不得隐藏悬停浮层。");
        _test.False(
            overlay.GetNode<Control>("HoverLayout/TargetHeader").Visible,
            "空地格悬停不应显示单位头部。"
        );
        string tileCardText = CollectVisibleLabelText(overlay);
        _test.True(tileCardText.Contains("森林") && tileCardText.Contains("高程 2"),
            $"空地格悬停卡应显示地形与高程：{tileCardText}");
        _test.True(tileCardText.Contains("移动消耗 2 / 剩 4"),
            $"可达空地格悬停卡应显示移动消耗：{tileCardText}");

        // 3. Invalid coord and null snapshot clear cleanly.
        overlay.ApplyPreview(
            new BattleHoverSnapshot(
                hoverCoord: new Vector2I(-1, -1),
                hoverIsValidTarget: false,
                hasSelectedSkill: false,
                hitPreview: BattlePresentationPayload.Empty,
                hitStageRates: Array.Empty<int>(),
                hitBadgeText: "",
                fateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
                saveBranchPreview: BattlePresentationPayload.Empty,
                saveBranchPreviewText: "",
                damageMin: 0,
                damageMax: 0,
                damageText: "",
                targetUnit: null
            )
        );
        _test.False(overlay.Visible, "无效坐标悬停必须隐藏浮层。");
        overlay.ApplyPreview(unitHover);
        _test.True(overlay.Visible, "再次悬停单位应重新显示。");
        overlay.ApplyPreview(null);
        _test.False(overlay.Visible, "null 悬停快照必须隐藏浮层。");
        _test.Eq(overlay.DisplayedUnitId, new StringName(""), "清空后 DisplayedUnitId 应归空。");
    }

    private void AssertClearedBoard(
        BattleBoard2D board,
        LifecycleAuditSnapshot baseline,
        string label
    )
    {
        _test.Eq(board.unit_layer?.GetChildCount() ?? -1, 0, $"{label}: unit_layer 必须为空。");
        _test.Eq(
            board.target_highlight_layer?.GetChildCount() ?? -1,
            0,
            $"{label}: target_highlight_layer 必须为空。"
        );
        AssertAuditBaseline(baseline, label);
    }

    private void AssertAuditBaseline(LifecycleAuditSnapshot baseline, string label)
    {
        LifecycleAuditSnapshot actual = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(actual.ActiveOwnerCount, baseline.ActiveOwnerCount, $"{label}: ActiveOwnerCount 应回到 baseline。");
        _test.Eq(actual.ActiveScopeCount, baseline.ActiveScopeCount, $"{label}: ActiveScopeCount 应回到 baseline。");
        _test.Eq(actual.ActiveLeaseCount, baseline.ActiveLeaseCount, $"{label}: ActiveLeaseCount 应回到 baseline。");
    }

    private static string CollectVisibleLabelText(Node node)
    {
        var parts = new List<string>();
        if (node is Label label && label.Visible)
            parts.Add(label.Text);
        foreach (Node child in node.GetChildren())
        {
            if (child is Control control && !control.Visible)
                continue;
            string childText = CollectVisibleLabelText(child);
            if (!string.IsNullOrEmpty(childText))
                parts.Add(childText);
        }
        return string.Join("\n", parts);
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
