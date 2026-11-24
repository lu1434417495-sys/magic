using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_battle_p0_confirm_and_stages_regression : LifecycleTestSceneTree
{
    private static readonly StringName MultiUnitSkillId = "mage_arcane_missile";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _enemyA;
    private BattleUnitState _enemyB;

    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_battle_p0_confirm_and_stages/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat")
            );
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");

            _world = EngineAssetAccess
                .ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);

            Runtime.StartBattle(
                Runtime
                    .GetActiveWorldRuntimeData()
                    .EncounterAnchors.First(anchor => anchor.encounter_kind == "single")
            );
            await _wait.UntilAsync(
                () => Runtime.GetBattleState()?.IsEmpty() == false,
                600,
                "战斗生成"
            );
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();

            new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
            await _wait.FramesAsync(2);

            await TestMultiTargetConfirmDoesNotTriggerWait();
            await TestHotkeyRemovalAndMouseOnlyBehavior();
            TestChoosingBonusStepOverlayTargetCoords();
            await TestChoosingFacingOffscreenFallbackDock();
            await TestSpaceKeyCentersCameraAndEquipmentOverlayIsolatesInput();
        }
        catch (Exception ex)
        {
            _test.Fail($"未捕获异常：{ex}");
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null)
                await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
            {
                _test.Eq(
                    (Error)_session.ClearPersistedGame(),
                    Error.Ok,
                    "清理本次测试独享的存档目录。"
                );
            }
            RequestTestExit(_test.Finish("Battle P0 confirm and stages regression"));
        }
    }

    private void PrepareMultiTargetTurn(int ap = 2)
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4);
            cell.SetHeightOffset(0);
            cell.SetTerrain("land");
            cell.SetPassable(true);
            cell.ClearOccupant();
            cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear();
            cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(
            Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>()
        );
        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        _actor = BattleTestFixture.BuildUnit("p0_caster", "player", center + new Vector2I(-2, 0), 2, 120);
        _actor.display_name = "测试法师";
        _actor.battle_sprite_asset_id = "battle.unit.player.mage";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacing.East);
        _actor.SetKnownActiveSkillIds(new[] { MultiUnitSkillId });
        _actor.SetKnownSkillLevelTyped(MultiUnitSkillId, 1);
        _actor.attribute_snapshot.SetValue("mp_max", 300);
        _actor.attribute_snapshot.SetValue("stamina_max", 300);
        _actor.attribute_snapshot.SetValue("intelligence", 18);
        _actor.attribute_snapshot.SetValue("armor_class", 10);
        _actor.UnlockCombatResource("mp");
        _actor.UnlockCombatResource("stamina");
        _actor.SetCurrentMp(300);
        _actor.SetCurrentStamina(300);
        _actor.ResetTurnStateForTurnStartTyped();
        _actor.SetCurrentAp(ap);
        _actor.SetCurrentMovePoints(4);

        _enemyA = BattleTestFixture.BuildUnit("p0_enemy_a", "enemy", center, 2, 200);
        _enemyA.display_name = "靶标甲";
        _enemyA.battle_sprite_asset_id = "battle.unit.player.warrior";
        _enemyA.attribute_snapshot.SetValue("armor_class", 10);

        _enemyB = BattleTestFixture.BuildUnit("p0_enemy_b", "enemy", center + new Vector2I(0, 1), 2, 200);
        _enemyB.display_name = "靶标乙";
        _enemyB.battle_sprite_asset_id = "battle.unit.player.warrior";
        _enemyB.attribute_snapshot.SetValue("armor_class", 10);

        var sentinel = BattleTestFixture.BuildUnit("p0_sentinel", "enemy", Vector2I.Zero, 2, 200);
        sentinel.attribute_snapshot.SetValue("armor_class", 10);

        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _enemyA, _enemyB, sentinel });
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;

        BattleTestFixture.ConfigureDamageResolverForTests(
            Runtime.GetBattleRuntime(),
            new FixedHitMaxDamageResolver()
        );
        BattleTestFixture.ConfigureHitResolverForTests(
            Runtime.GetBattleRuntime(),
            new FixedHitResolver(20)
        );
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoardReadyAsync()
    {
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600,
            "棋盘显示完成"
        );
        await _wait.FramesAsync(2);
    }

    private int FindSkillSlotIndex(StringName skillId)
    {
        for (int index = 0; index < 12; index++)
        {
            RuntimeCommandResult result = Runtime.CommandBattleSelectSkillTyped(index);
            if (!result.Ok)
                continue;
            if (Runtime.GetSelectedBattleSkillId() == skillId)
                return index;
            Runtime.CommandBattleClearSkillTyped();
        }
        return -1;
    }

    private async Task TestMultiTargetConfirmDoesNotTriggerWait()
    {
        PrepareMultiTargetTurn(ap: 2);
        await RenderBoardReadyAsync();

        _test.True(Panel.variant_name_label != null, "#5 VariantNameLabel 节点应存在。");
        if (Panel.variant_name_label != null)
        {
            _test.Eq(
                Panel.variant_name_label.MouseFilter,
                Control.MouseFilterEnum.Pass,
                "#5 VariantNameLabel 必须设为 MouseFilter.Pass 以正常触发 Tooltip。"
            );
        }

        int slotIndex = FindSkillSlotIndex(MultiUnitSkillId);
        _test.True(slotIndex >= 0, "应能选中多目标技能 mage_arcane_missile。");
        if (slotIndex < 0)
            return;

        // 选择 1 个目标（达标 min=1，未满 max=3）
        RuntimeCommandResult pickResult = Runtime.CommandBattleMoveToTyped(_enemyA.GetAnchorCoord());
        _test.True(pickResult.Ok, $"点选首个目标应成功。message={pickResult.Message}");
        _test.Eq(
            Runtime.GetSelectedBattleSkillTargetUnitIds().Count,
            1,
            "点选首个目标后应排队 1 个目标单位。"
        );
        _test.True(
            Runtime._battle_session_facade.HasConfirmableMultiTargetSelection(),
            "多目标达标后 HasConfirmableMultiTargetSelection() 应为 true。"
        );

        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);

        _test.Eq(
            Panel.resolve_button?.Text,
            "确认施放 ⏎",
            "#1 多目标达标时顶栏结算按钮文案应同步为“确认施放 ⏎”。"
        );
        _test.True(
            Panel.confirm_multi_target_button?.Visible == true
                && !Panel.confirm_multi_target_button.Disabled,
            "#1 底栏独立“确认施放”按钮在多目标达标时应可见且启用。"
        );
        _test.True(
            Panel.confirm_multi_target_button?.Text.Contains("确认施放") == true
                && Panel.confirm_multi_target_button.Text.Contains("1/3"),
            $"#1 底栏确认按钮应展示已选计数，实际={Panel.confirm_multi_target_button?.Text}。"
        );

        int enemyAHpBefore = _enemyA.GetCurrentHp();
        int apBefore = _actor.GetCurrentAp();
        using (var enterKey = new InputEventKey { Keycode = Key.Enter, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(enterKey),
                "#1 多目标达标时按 Enter 应被 _handle_battle_input 受理。"
            );
        }
        await _wait.UntilAsync(() => !Panel.IsPresentationBusy, 600, "等待 Enter 确认多目标施法演出完成");
        await _wait.FramesAsync(2);
        _test.True(
            _enemyA.GetCurrentHp() < enemyAHpBefore,
            $"#1 按 Enter（经 ResolveActiveBattleTyped）必须真实施放技能造成伤害而非 Wait（HP {enemyAHpBefore} -> {_enemyA.GetCurrentHp()}）。"
        );
        _test.Eq(
            _state.PhaseKind,
            BattlePhaseKind.UnitActing,
            "#1 剩余 AP 时按 Enter 确认多目标施法后应继续处于 UnitActing，不能误触 Wait 进入 ChoosingFacing。"
        );
        _test.True(
            _actor.GetCurrentAp() < apBefore,
            "#1 按 Enter 确认多目标施法应消耗技能 AP。"
        );

        // 验证底栏独立确认按钮经 WorldMapSystem -> WorldMapRuntimeProxy -> CommandBattleConfirmMultiTarget 完整链路
        PrepareMultiTargetTurn(ap: 2);
        await RenderBoardReadyAsync();
        int secondSlot = FindSkillSlotIndex(MultiUnitSkillId);
        _test.True(secondSlot >= 0, "二次验证应能重新选中多目标技能。");
        if (secondSlot < 0)
            return;
        Runtime.CommandBattleMoveToTyped(_enemyB.GetAnchorCoord());
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);

        int enemyBHpBefore = _enemyB.GetCurrentHp();
        Panel.confirm_multi_target_button.EmitSignal(BaseButton.SignalName.Pressed);
        await _wait.UntilAsync(() => !Panel.IsPresentationBusy, 600, "等待多目标施法演出完成");
        await _wait.FramesAsync(2);

        _test.True(
            _enemyB.GetCurrentHp() < enemyBHpBefore,
            $"#1 点击底栏确认施放按钮应正式施法命中靶标乙（HP {enemyBHpBefore} -> {_enemyB.GetCurrentHp()}）。"
        );
        _test.Eq(
            Panel.resolve_button?.Text,
            "结算 ⏎",
            "#1 多目标施法完成且未处于达标态后，顶栏按钮文案应恢复为“结算 ⏎”。"
        );
    }

    private async Task TestHotkeyRemovalAndMouseOnlyBehavior()
    {
        PrepareMultiTargetTurn(ap: 2);
        await RenderBoardReadyAsync();

        _test.True(
            typeof(BattleSessionFacade).GetMethod("HandleBattleInput") == null,
            "#4 BattleSessionFacade.HandleBattleInput 冲突死代码必须已删除。"
        );

        Key[] digitKeys =
        {
            Key.Key1, Key.Key2, Key.Key3, Key.Key4, Key.Key5,
            Key.Key6, Key.Key7, Key.Key8, Key.Key9,
        };
        foreach (Key digitKey in digitKeys)
        {
            using var keyEvent = new InputEventKey { Keycode = digitKey, Pressed = true };
            _test.False(
                _world._handle_battle_input(keyEvent),
                $"#4 纯鼠标点击模式下数字键 {digitKey} 不应被战斗快捷键消费。"
            );
            _test.Eq(
                Runtime.GetSelectedBattleSkillId(),
                new StringName(""),
                $"#4 按下数字键 {digitKey} 后不得选中任何技能。"
            );
        }

        using (var cycleKey = new InputEventKey { Keycode = Key.E, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(cycleKey),
                "#4 切变体快捷键 E 仍应正常响应。"
            );
        }
        string statusText = Runtime.GetStatusText();
        _test.True(
            statusText.Contains("请先点击选择一个技能"),
            $"#4 未选技能按 E 应提示点击选择技能，实际={statusText}。"
        );
        _test.False(
            statusText.Contains("数字键"),
            $"#4 状态提示不得再宣称使用数字键选技能，实际={statusText}。"
        );
    }

    private void TestChoosingBonusStepOverlayTargetCoords()
    {
        using var bonusFixture = new BonusStepRuntimeFixture();
        bonusFixture.Hit();
        _test.Eq(
            bonusFixture.State.PhaseKind,
            BattlePhaseKind.ChoosingBonusStep,
            "#7 命中耗尽 AP 后应进入 ChoosingBonusStep 阶段。"
        );

        using var selection = new GameRuntimeBattleSelection();
        using var facade = new BattleSessionFacade(new FixedBattleSeedSource());
        var port = new BonusStepSessionPort(bonusFixture, selection);
        facade.Setup(port);

        _test.True(
            facade.GetManualActiveUnit() == null,
            "#7 ChoosingBonusStep 期间 GetManualActiveUnit() 为 null，验证覆层查询不依赖它。"
        );
        IReadOnlyList<Vector2I> overlayCoords = facade.GetBattleOverlayTargetCoords();
        _test.True(
            overlayCoords.Count > 0,
            "#7 ChoosingBonusStep 阶段 GetBattleOverlayTargetCoords() 必须返回非空合法撤步落点集合。"
        );

        int startDist = BattleBonusStepRules.Distance(
            new[] { bonusFixture.Actor.GetAnchorCoord() },
            bonusFixture.State.BonusStep.FrozenTargetCoords
        );
        foreach (Vector2I coord in overlayCoords)
        {
            int nextDist = BattleBonusStepRules.Distance(
                new[] { coord },
                bonusFixture.State.BonusStep.FrozenTargetCoords
            );
            _test.True(
                nextDist > startDist,
                $"#7 返回的撤步落点 {coord} 必须远离命中目标。"
            );
            BattlePreview preview = bonusFixture.Runtime.PreviewCommand(
                new BattleCommand
                {
                    CommandKind = BattleCommandKind.BonusStep,
                    unit_id = bonusFixture.Actor.unit_id,
                    target_coord = coord,
                }
            );
            try
            {
                _test.True(
                    preview?.allowed == true,
                    $"#7 返回的撤步落点 {coord} 必须通过正式命令合法性预览。"
                );
            }
            finally
            {
                BattleRuntimeModule.DisposeBattlePreview(preview);
            }
        }
    }

    private async Task TestChoosingFacingOffscreenFallbackDock()
    {
        PrepareMultiTargetTurn(ap: 2);
        await RenderBoardReadyAsync();

        // 先将镜头拖离当前单位，验证进入 ChoosingFacing 时自动触发平滑居中移镜
        Board.BeginViewportPan(Vector2.Zero);
        Board.EndViewportPan();
        Board.Position = new Vector2(-2000.0f, -2000.0f);
        Vector2 beforeEnterFacing = Board.Position;

        // 进入 ChoosingFacing
        RuntimeCommandResult enterFacing = _world._runtime_proxy.CommandBattleWaitOrResolve();
        _test.True(enterFacing.Ok, "#7 Enter/Wait 应进入 ChoosingFacing。");
        _test.Eq(
            _state.PhaseKind,
            BattlePhaseKind.ChoosingFacing,
            "#7 当前阶段应为 ChoosingFacing。"
        );
        await _wait.FramesAsync(4);
        _test.False(
            Board.Position.IsEqualApprox(beforeEnterFacing),
            "#7 进入 ChoosingFacing 时应自动向当前单位平滑居中移镜。"
        );

        Control facingChooser = Panel.FindChild("FacingChooser", true, false) as Control;
        Control facingDockBar = Panel.FindChild("FacingDockBar", true, false) as Control;
        _test.True(facingChooser != null, "#7 棋盘内 FacingChooser 节点应存在。");
        _test.True(
            facingDockBar?.IsVisibleInTree() == true,
            "#7 进入 ChoosingFacing 后底栏兜底 FacingDockBar 应可见。"
        );

        // 将镜头大幅拖离（先取消自动平滑居中），使当前单位完全移出视口
        Board.BeginViewportPan(Vector2.Zero);
        Board.EndViewportPan();
        Board.Position = new Vector2(-50000.0f, -50000.0f);
        await _wait.FramesAsync(2);

        _test.False(
            Board.TryGetFacingProjection(_actor.GetAnchorCoord(), out _, out _, out _),
            "#7 拖动镜头后单位应位于视口外。"
        );
        _test.False(
            facingChooser?.Visible == true,
            "#7 单位移出视口后棋盘内 FacingChooser 应隐藏。"
        );
        _test.True(
            facingDockBar?.IsVisibleInTree() == true,
            "#7 单位移出视口时底栏兜底 FacingDockBar 依然必须可见。"
        );

        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            Button dockBtn = facingDockBar?.FindChild($"DockFace{facing}", true, false) as Button;
            _test.True(
                dockBtn?.IsVisibleInTree() == true && !dockBtn.Disabled,
                $"#7 单位离屏时底栏朝向按钮 DockFace{facing} 必须可见且可点击。"
            );
        }
        Button dockCancel = facingDockBar?.FindChild("DockCancelFacing", true, false) as Button;
        _test.True(
            dockCancel?.IsVisibleInTree() == true && !dockCancel.Disabled,
            "#7 AP>0 且单位离屏时底栏“返回行动 Esc”按钮必须可见且可点击。"
        );

        // 通过底栏兜底取消返回行动
        dockCancel.EmitSignal(BaseButton.SignalName.Pressed);
        await _wait.FramesAsync(2);
        _test.Eq(
            _state.PhaseKind,
            BattlePhaseKind.UnitActing,
            "#7 点击底栏“返回行动 Esc”应成功退出 ChoosingFacing 返回 UnitActing。"
        );
        _test.False(
            facingDockBar?.Visible == true,
            "#7 退出 ChoosingFacing 后底栏兜底条应隐藏。"
        );

        // 再次进入 ChoosingFacing 并离屏，通过底栏朝向按钮提交最终朝向
        _world._runtime_proxy.CommandBattleWaitOrResolve();
        await _wait.FramesAsync(2);
        Board.BeginViewportPan(Vector2.Zero);
        Board.EndViewportPan();
        Board.Position = new Vector2(-50000.0f, -50000.0f);
        await _wait.FramesAsync(2);
        _test.False(facingChooser?.Visible == true, "#7 再次离屏时棋盘选择器隐藏。");
        _test.True(facingDockBar?.IsVisibleInTree() == true, "#7 再次离屏时底栏兜底条可见。");

        Button dockNorth = facingDockBar.FindChild("DockFaceNorth", true, false) as Button;
        dockNorth.EmitSignal(BaseButton.SignalName.Pressed);
        await _wait.FramesAsync(2);

        _test.Eq(
            _actor.Facing,
            BattleFacing.North,
            "#7 单位离屏时点击底栏 DockFaceNorth 应提交北向朝向。"
        );
        _test.Eq(
            _state.PhaseKind,
            BattlePhaseKind.TimelineRunning,
            "#7 点击底栏朝向按钮后应正常结束当前单位行动。"
        );
    }

    private async Task TestSpaceKeyCentersCameraAndEquipmentOverlayIsolatesInput()
    {
        PrepareMultiTargetTurn(ap: 2);
        await RenderBoardReadyAsync();

        // #3: 先设置手动缩放再偏离镜头，按 Space 触发逻辑聚焦 + 保留缩放的平滑移镜
        Board.ZoomViewport(2, new Vector2(640.0f, 360.0f));
        float manualZoom = Board.GetCameraZoom();
        Board.BeginViewportPan(Vector2.Zero);
        Board.EndViewportPan();
        Board.Position = new Vector2(-2000.0f, -2000.0f);
        Vector2 beforeSpace = Board.Position;
        using (var spaceKey = new InputEventKey { Keycode = Key.Space, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(spaceKey),
                "#3 战斗中按 Space 应被 _handle_battle_input 消费。"
            );
        }
        await _wait.FramesAsync(4);
        _test.False(
            Board.Position.IsEqualApprox(beforeSpace),
            "#3 按 Space 后镜头应向当前行动单位移动聚焦。"
        );
        _test.True(
            Mathf.IsEqualApprox(Board.GetCameraZoom(), manualZoom, 0.001f),
            $"#3 按 Space 居中应保留玩家当前缩放倍率（期望 {manualZoom}，实际 {Board.GetCameraZoom()}）。"
        );

        // #9: 战中背包打开时无条件验证拦截其他快捷键且 Esc 关闭背包而不穿透清空技能
        int selectedSlot = FindSkillSlotIndex(MultiUnitSkillId);
        _test.True(selectedSlot >= 0, "#9 打开背包前应能选中技能以验证 Esc 不穿透清空技能。");
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);

        Button equipButton = Panel.FindChild("BattleEquipmentButton", true, false) as Button;
        _test.True(equipButton != null, "#9 战中背包按钮 BattleEquipmentButton 应存在。");
        _test.False(equipButton?.Disabled == true, "#9 空闲行动回合中战中背包按钮应可用。");
        equipButton?.EmitSignal(BaseButton.SignalName.Pressed);
        await _wait.FramesAsync(2);
        _test.True(Panel.IsBattleEquipmentPanelOpen, "#9 点击战中背包按钮应打开背包模态框。");

        using (var enterKey = new InputEventKey { Keycode = Key.Enter, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(enterKey),
                "#9 战中背包打开时按 Enter 应被拦截消费。"
            );
        }
        _test.Eq(
            _state.PhaseKind,
            BattlePhaseKind.UnitActing,
            "#9 战中背包打开时按 Enter 不得穿透触发 Wait/ChoosingFacing。"
        );
        using (var escKey = new InputEventKey { Keycode = Key.Escape, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(escKey),
                "#9 战中背包打开时按 Esc 应被消费。"
            );
        }
        _test.False(
            Panel.IsBattleEquipmentPanelOpen,
            "#9 战中背包打开时按 Esc 应关闭战中背包。"
        );
        _test.Eq(
            Runtime.GetSelectedBattleSkillId(),
            MultiUnitSkillId,
            "#9 按 Esc 关闭战中背包时不得穿透清空当前已选技能。"
        );
    }

    private sealed class FixedBattleSeedSource : IBattleSeedSource
    {
        public int NextSeed(EncounterAnchorData encounterAnchor) => 1;
    }

    private sealed class BonusStepSessionPort : IGameRuntimeBattleSessionPort
    {
        private readonly BonusStepRuntimeFixture _fixture;
        private readonly IBattleSelectionSessionSurface _selection;
        private Vector2I _selectedCoord;
        private string _status = "";

        internal BonusStepSessionPort(
            BonusStepRuntimeFixture fixture,
            IBattleSelectionSessionSurface selection
        )
        {
            _fixture = fixture;
            _selection = selection;
            _selectedCoord = fixture.Actor.GetAnchorCoord();
        }

        public IBattleSelectionSessionSurface GetBattleSelection() => _selection;
        public StringName GetSelectedBattleSkillId() => "";
        public IReadOnlyList<Vector2I> GetBattleMovementReachableCoords(BattleUnitState unitState) =>
            Array.Empty<Vector2I>();
        public BattleState GetRuntimeBattleState() => _fixture.State;
        public BattleState GetPublishedBattleState() => _fixture.State;
        public BattleUnitState GetBattleUnitAtCoord(BattleState battleState, Vector2I coord)
        {
            if (battleState == null)
                return null;
            StringName occupantId = battleState.GetCell(coord)?.occupant_unit_id ?? "";
            return occupantId != "" && battleState.TryGetUnitTyped(occupantId, out BattleUnitState unit)
                ? unit
                : null;
        }
        public BattleEventBatch AdvanceBattle(int tickCount) => new();
        public BattlePreview PreviewBattleCommand(BattleCommand command) =>
            _fixture.Runtime.PreviewCommand(command);
        public BattleEventBatch IssueBattleCommand(BattleCommand command) =>
            _fixture.Runtime.IssueCommand(command);
        public IReadOnlyList<BattlePredeterminedRollOption> GetPredeterminedRollOptions() =>
            Array.Empty<BattlePredeterminedRollOption>();
        public IReadOnlyList<BattlePredeterminedRollAssignmentView> GetPredeterminedRollAssignments(
            StringName targetUnitId
        ) => Array.Empty<BattlePredeterminedRollAssignmentView>();
        public BattleResolutionResult GetBattleResolutionResult() => null;
        public BattleResolutionResult ConsumeBattleResolutionResult() => null;
        public void CaptureLastCommandBattlePresentationDelta(BattleEventBatch batch) { }
        public void PrepareBattleStart(EncounterAnchorData encounterAnchor) { }
        public StringName BeginBattleStart(
            EncounterAnchorData encounterAnchor,
            int seed,
            GDictionary context
        ) => "";
        public bool FinalizeBattleResolution(BattleResolutionResult battleResolutionResult) => false;
        public void RecordCommandBattleBatch(BattleEventBatch batch) { }
        public Vector2I GetBattleSelectedCoord() => _selectedCoord;
        public void SetPublishedBattleState(BattleState state) { }
        public void SetBattleSelectedCoord(Vector2I coord) => _selectedCoord = coord;
        public void SetActiveModalKind(RuntimeModalKind modalKind) { }
        public void ClearBattleSelectionTargets() { }
        public bool IsBattleActive() => true;
        public bool HasPendingPromotionPrompt() => false;
        public void SetPendingPromotionPrompt(GameRuntimePromotionPromptContext prompt) { }
        public string GetMemberDisplayName(StringName memberId) => memberId.ToString();
        public bool TryGetMemberHealthGrowthContext(
            StringName memberId,
            out CharacterHealthGrowthContext health
        )
        {
            health = default;
            return false;
        }
        public string GetSkillDisplayName(StringName skillId) => skillId.ToString();
        public bool TryGetProfessionDefinition(
            StringName professionId,
            out ProfessionDefinition professionDefinition
        )
        {
            professionDefinition = null;
            return false;
        }
        public Vector2I GetPlayerCoord() => Vector2I.Zero;
        public int GetWorldStep() => 0;
        public string GetStatusText() => _status;
        public RuntimeModalKind GetActiveModalKind() => RuntimeModalKind.None;
        public bool IsModalWindowOpen() => false;
        public void UpdateStatus(string message) => _status = message ?? "";
        public bool TryOpenCharacterInfoAtBattleCoord(Vector2I coord) => false;
    }
}
