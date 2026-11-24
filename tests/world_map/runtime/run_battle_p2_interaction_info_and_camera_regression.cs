using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_p2_interaction_info_and_camera_regression : LifecycleTestSceneTree
{
    private static readonly StringName BasicAttackSkillId = "basic_attack";
    private static readonly StringName ExpensiveSingleTargetSpellId = "mage_ice_lance";
    private static readonly StringName ArcaneMissileSkillId = "mage_arcane_missile";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _allyB;
    private BattleUnitState _enemyA;
    private BattleUnitState _hiddenEnemy;

    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private RuntimeLogDock LogDock => _world.runtime_log_dock;
    private CharacterInfoWindow InfoWindow => _world.character_info_window;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory =
                $"user://test_battle_p2_interaction_info_camera/{Guid.NewGuid():N}";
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

            await StartActiveBattleAsync();
            new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
            await _wait.FramesAsync(2);

            await TestResponsiveLogLayoutNoOverlapAt1280And1600();
            await TestUnselectedEnemyClickBasicAttackOnly();
            await TestUnifiedRightClickSubStageCancelAndIdleInspect();
            await TestCharacterInfoHotkeyIFullSkillsAndObservedUnitSwitcher();
            await TestHeldWasdSmoothPanDragPanAndPresentationBusyBuffer();
        }
        catch (Exception ex)
        {
            _test.Fail($"未捕获异常：{ex}");
        }
        finally
        {
            BattleAnimationTemplate.PlaybackSpeedMultiplier = 1.0f;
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
            RequestTestExit(_test.Finish("Battle P2 interaction, character info, and camera regression"));
        }
    }

    private async Task StartActiveBattleAsync()
    {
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
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600,
            "棋盘显示完成"
        );
        await _wait.FramesAsync(2);
    }

    private void PrepareControlledBattle(
        IReadOnlyList<StringName> actorSkillIds,
        int enemyOffsetX = 1,
        bool includeHiddenEnemy = false
    )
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
        _state.ClearBonusStep();

        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        Vector2I actorCoord = center + new Vector2I(-1, 0);
        Vector2I allyBCoord = center + new Vector2I(-2, 1);
        Vector2I enemyACoord = actorCoord + new Vector2I(enemyOffsetX, 0);
        Vector2I hiddenCoord = new(
            Mathf.Clamp(_state.map_size.X - 1, 0, _state.map_size.X - 1),
            Mathf.Clamp(_state.map_size.Y - 1, 0, _state.map_size.Y - 1)
        );
        if (hiddenCoord == actorCoord || hiddenCoord == allyBCoord || hiddenCoord == enemyACoord)
            hiddenCoord = Vector2I.Zero;

        _actor = BattleTestFixture.BuildUnit("p2_actor", "player", actorCoord, 3, 180);
        _actor.display_name = "测试主角";
        _actor.battle_sprite_asset_id = "battle.unit.player.warrior";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacing.East);
        _actor.SetKnownActiveSkillIds(actorSkillIds);
        foreach (StringName skillId in actorSkillIds)
            _actor.SetKnownSkillLevelTyped(skillId, 1);
        _actor.attribute_snapshot.SetValue("mp_max", 300);
        _actor.attribute_snapshot.SetValue("stamina_max", 300);
        _actor.attribute_snapshot.SetValue("intelligence", 18);
        _actor.attribute_snapshot.SetValue("strength", 18);
        _actor.attribute_snapshot.SetValue("armor_class", 10);
        _actor.UnlockCombatResource("mp");
        _actor.UnlockCombatResource("stamina");
        _actor.SetCurrentMp(300);
        _actor.SetCurrentStamina(300);
        _actor.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "p2_test_sword",
                weapon_range_type = "melee",
                weapon_family = "sword",
                weapon_current_grip = "one_handed",
                weapon_uses_two_hands = false,
                weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice
                {
                    dice_count = 1,
                    dice_sides = 8,
                    flat_bonus = 2,
                },
                weapon_physical_damage_tag = "physical_slash",
            }
        );
        _actor.ResetTurnStateForTurnStartTyped();
        _actor.SetCurrentAp(3);
        _actor.SetCurrentMovePoints(4);

        _allyB = BattleTestFixture.BuildUnit("p2_ally_b", "player", allyBCoord, 2, 160);
        _allyB.display_name = "测试同伴";
        _allyB.battle_sprite_asset_id = "battle.unit.player.mage";
        _allyB.control_mode = "manual";
        _allyB.attribute_snapshot.SetValue("armor_class", 10);

        _enemyA = BattleTestFixture.BuildUnit("p2_enemy_a", "enemy", enemyACoord, 2, 240);
        _enemyA.display_name = "可见敌人";
        _enemyA.battle_sprite_asset_id = "battle.unit.player.warrior";
        _enemyA.attribute_snapshot.SetValue("armor_class", 10);

        var enemies = new List<BattleUnitState> { _enemyA };
        _hiddenEnemy = null;
        if (includeHiddenEnemy)
        {
            _hiddenEnemy = BattleTestFixture.BuildUnit("p2_enemy_hidden", "enemy", hiddenCoord, 2, 240);
            _hiddenEnemy.display_name = "潜行暗敌";
            _hiddenEnemy.battle_sprite_asset_id = "battle.unit.player.warrior";
            _hiddenEnemy.attribute_snapshot.SetValue("armor_class", 10);
            enemies.Add(_hiddenEnemy);
        }

        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _actor, _allyB }, enemies);
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.ModalStateKind = BattleModalStateKind.None;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;

        if (_hiddenEnemy != null)
        {
            new BattleConcealmentService(
                _state,
                Runtime.GetBattleRuntime().GetGridService(),
                () => 20
            ).GrantInvisibility(_hiddenEnemy, "p2_hidden_enemy_cloak", 120);
        }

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
        for (int index = 0; index < 16; index++)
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

    private async Task TestResponsiveLogLayoutNoOverlapAt1280And1600()
    {
        PrepareControlledBattle(new[] { BasicAttackSkillId, ArcaneMissileSkillId });
        await RenderBoardReadyAsync();

        _state.AppendLogEntry("[TU 10] 测试主角 移动了 2 格。");
        _state.AppendLogEntry("[TU 15] 测试主角 对 可见敌人 造成 18 点伤害（暴击）。");
        _state.AppendLogEntry("[TU 20] 测试同伴 获得状态 护盾术，恢复 12 点生命。");
        LogDock.ShowBattleLogs(_state);
        await _wait.FramesAsync(2);

        if (LogDock.IsCollapsed())
        {
            LogDock.collapse_button.EmitSignal(BaseButton.SignalName.Pressed);
            await _wait.FramesAsync(2);
        }
        _test.False(LogDock.IsCollapsed(), "#17 验证前 RuntimeLogDock 应处于展开态。");

        // 1280x720
        new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
        await _wait.FramesAsync(2);
        _world._update_responsive_log_layout();
        await _wait.FramesAsync(2);
        await CaptureNativeFrameAsync("p2_live_1280x720_log_expanded.png");

        _test.True(
            LogDock.Size.X <= 370.0f && LogDock.Size.X >= 260.0f,
            $"#17 1280x720 战斗展开态日志栏宽度应受视口比例限幅（<=370），实际={LogDock.Size.X:F1}。"
        );
        Rect2 logRect1280 = LogDock.GetGlobalRect();
        Rect2 bottomRect1280 = Panel.bottom_panel.GetGlobalRect();
        _test.False(
            logRect1280.Intersects(bottomRect1280),
            $"#17 1280x720 展开日志栏不应与底栏重叠：log={logRect1280} bottom={bottomRect1280}。"
        );
        if (Panel.hint_label != null && Panel.hint_label.IsVisibleInTree())
        {
            Rect2 hintRect1280 = Panel.hint_label.GetGlobalRect();
            _test.False(
                logRect1280.Intersects(hintRect1280),
                $"#17 1280x720 展开日志栏不应与提示条重叠：log={logRect1280} hint={hintRect1280}。"
            );
        }

        // 1600x900
        new DisplaySettingsService().ApplySettings(new(new Vector2I(1600, 900), false), Root);
        await _wait.FramesAsync(2);
        _world._update_responsive_log_layout();
        await _wait.FramesAsync(2);
        await CaptureNativeFrameAsync("p2_live_1600x900_log_expanded.png");

        _test.True(
            LogDock.Size.X <= 413.0f && LogDock.Size.X >= 260.0f,
            $"#17 1600x900 战斗展开态日志栏宽度应处于响应式范围内，实际={LogDock.Size.X:F1}。"
        );
        Rect2 logRect1600 = LogDock.GetGlobalRect();
        Rect2 bottomRect1600 = Panel.bottom_panel.GetGlobalRect();
        _test.False(
            logRect1600.Intersects(bottomRect1600),
            $"#17 1600x900 展开日志栏不应与底栏重叠：log={logRect1600} bottom={bottomRect1600}。"
        );
        if (Panel.hint_label != null && Panel.hint_label.IsVisibleInTree())
        {
            Rect2 hintRect1600 = Panel.hint_label.GetGlobalRect();
            _test.False(
                logRect1600.Intersects(hintRect1600),
                $"#17 1600x900 展开日志栏不应与提示条重叠：log={logRect1600} hint={hintRect1600}。"
            );
        }

        // 切回 1280x720 并采集折叠日志 + 迷你战报条态
        new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
        await _wait.FramesAsync(2);
        _world._update_responsive_log_layout();
        await _wait.FramesAsync(1);
        if (!LogDock.IsCollapsed())
        {
            LogDock.collapse_button.EmitSignal(BaseButton.SignalName.Pressed);
            await _wait.FramesAsync(2);
            _world.RenderFromRuntime(false);
            await _wait.FramesAsync(2);
            await CaptureNativeFrameAsync("p2_live_1280x720_log_collapsed_mini_feed.png");
        }
    }

    private async Task TestUnselectedEnemyClickBasicAttackOnly()
    {
        // A) 仅持有耗蓝/带冷却的单目标法术 mage_ice_lance（无 basic_attack）：未选技能点敌人不得误施放该法术
        PrepareControlledBattle(new[] { ExpensiveSingleTargetSpellId }, enemyOffsetX: 1);
        await RenderBoardReadyAsync();

        int hpBeforeSpellOnly = _enemyA.GetCurrentHp();
        int mpBeforeSpellOnly = _actor.GetCurrentMp();
        int apBeforeSpellOnly = _actor.GetCurrentAp();
        Runtime.CommandBattleMoveToTyped(_enemyA.GetAnchorCoord());
        _test.Eq(
            _enemyA.GetCurrentHp(),
            hpBeforeSpellOnly,
            "#20 未选技能点击敌人时，不得盲目施放高耗蓝单目标法术 mage_ice_lance。"
        );
        _test.Eq(_actor.GetCurrentMp(), mpBeforeSpellOnly, "#20 未选技能点击敌人不得消耗法力。");
        _test.Eq(_actor.GetCurrentAp(), apBeforeSpellOnly, "#20 未选技能点击敌人不得消耗 AP。");
        _test.True(
            Runtime.GetStatusText().Contains("请先选择技能或靠近目标进行普通攻击"),
            $"#20 无合法普攻时应给出清晰状态提示，实际={Runtime.GetStatusText()}。"
        );

        // B) 同时拥有高耗蓝单目标法术（排在槽位 0）与 basic_attack（排在槽位 1），且敌人在普攻射程内：未选技能点敌人只执行普攻
        PrepareControlledBattle(new[] { ExpensiveSingleTargetSpellId, BasicAttackSkillId }, enemyOffsetX: 1);
        await RenderBoardReadyAsync();

        int hpBeforeBasic = _enemyA.GetCurrentHp();
        int mpBeforeBasic = _actor.GetCurrentMp();
        int apBeforeBasic = _actor.GetCurrentAp();
        RuntimeCommandResult basicResult = Runtime.CommandBattleMoveToTyped(_enemyA.GetAnchorCoord());
        _test.True(basicResult.Ok, $"#20 拥有射程内普通攻击时，未选技能点击敌人应执行普通攻击，message={basicResult.Message}");
        _test.True(
            _enemyA.GetCurrentHp() < hpBeforeBasic,
            $"#20 射程内未选技能点敌人应触发普通攻击命中（HP {hpBeforeBasic} -> {_enemyA.GetCurrentHp()}）。"
        );
        _test.Eq(
            _actor.GetCurrentMp(),
            mpBeforeBasic,
            "#20 射程内未选技能点敌人只应触发普通攻击，不得消耗法力施放排在前面的法术。"
        );
        _test.True(_actor.GetCurrentAp() < apBeforeBasic, "#20 普通攻击应正常消耗 AP。");

        // C) 同时拥有远程法术 mage_ice_lance（射程 5）与近战 basic_attack，但敌人在普攻射程外（距离 3）：不误放远程法术，仅聚焦该目标格
        PrepareControlledBattle(new[] { ExpensiveSingleTargetSpellId, BasicAttackSkillId }, enemyOffsetX: 3);
        await RenderBoardReadyAsync();

        int hpBeforeOutOfRange = _enemyA.GetCurrentHp();
        int mpBeforeOutOfRange = _actor.GetCurrentMp();
        Runtime.CommandBattleMoveToTyped(_enemyA.GetAnchorCoord());
        _test.Eq(
            _enemyA.GetCurrentHp(),
            hpBeforeOutOfRange,
            "#20 敌人超出普攻射程时，未选技能点击敌人不得自动代发远程单目标法术 mage_ice_lance。"
        );
        _test.Eq(_actor.GetCurrentMp(), mpBeforeOutOfRange, "#20 普攻射程外点敌人不得消耗法力。");
        _test.Eq(
            Runtime.GetBattleSelectedCoord(),
            _enemyA.GetAnchorCoord(),
            "#20 普攻射程外点敌人应聚焦选中目标格。"
        );
        _test.True(
            Runtime.GetStatusText().Contains("请先选择技能或靠近目标进行普通攻击"),
            $"#20 普攻射程外点敌人应提示先选技能或靠近，实际={Runtime.GetStatusText()}。"
        );
    }

    private async Task TestUnifiedRightClickSubStageCancelAndIdleInspect()
    {
        PrepareControlledBattle(new[] { BasicAttackSkillId, ArcaneMissileSkillId }, enemyOffsetX: 1);
        await RenderBoardReadyAsync();

        // 1) 已选技能 -> 右键先取消技能选择，不打开人物信息窗
        int missileSlot = FindSkillSlotIndex(ArcaneMissileSkillId);
        _test.True(missileSlot >= 0, "#20 应能选中技能以验证右键取消。");
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(1);
        _world._on_battle_cell_right_clicked(_enemyA.GetAnchorCoord());
        await _wait.FramesAsync(1);
        _test.Eq(
            Runtime.GetSelectedBattleSkillId(),
            new StringName(""),
            "#20 已选技能时右键棋盘应先取消技能选择。"
        );
        _test.False(InfoWindow.Visible, "#20 右键取消技能时不得同时弹出 CharacterInfoWindow。");

        // 2) ChoosingFacing -> 右键先取消面向回到行动，不打开人物信息窗
        RuntimeCommandResult enterFacing = _world._runtime_proxy.CommandBattleWaitOrResolve();
        _test.True(enterFacing.Ok, "#20 应能进入 ChoosingFacing。");
        _test.Eq(_state.PhaseKind, BattlePhaseKind.ChoosingFacing, "#20 当前阶段应为 ChoosingFacing。");
        _world._on_battle_cell_right_clicked(_enemyA.GetAnchorCoord());
        await _wait.FramesAsync(1);
        _test.Eq(
            _state.PhaseKind,
            BattlePhaseKind.UnitActing,
            "#20 ChoosingFacing 下右键应取消面向返回 UnitActing。"
        );
        _test.False(InfoWindow.Visible, "#20 ChoosingFacing 下右键取消不得弹出 CharacterInfoWindow。");

        // 3) ChoosingBonusStep -> 右键先跳过/取消撤步子阶段，不打开人物信息窗
        _state.PhaseKind = BattlePhaseKind.ChoosingBonusStep;
        _world._on_battle_cell_right_clicked(_enemyA.GetAnchorCoord());
        await _wait.FramesAsync(1);
        _test.False(
            _state.PhaseKind == BattlePhaseKind.ChoosingBonusStep,
            $"#20 ChoosingBonusStep 下右键应退出撤步子阶段，实际={_state.PhaseKind}。"
        );
        _test.False(InfoWindow.Visible, "#20 ChoosingBonusStep 下右键取消不得弹出 CharacterInfoWindow。");

        // 恢复 UnitActing 以验证登船步子阶段
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _actor.SetCurrentAp(3);
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(1);

        // 4) PreparedMovement -> 右键先取消登船步选择，不打开人物信息窗
        bool enteredPrepared = _world._runtime_proxy.TogglePreparedMovementSelection(
            _actor.unit_id,
            dockEnabled: true,
            presentationBusy: false
        );
        _test.True(enteredPrepared && _world._runtime_proxy.IsChoosingPreparedMovement(), "#20 应成功进入登船步子阶段。");
        _world._on_battle_cell_right_clicked(_enemyA.GetAnchorCoord());
        await _wait.FramesAsync(1);
        _test.False(
            _world._runtime_proxy.IsChoosingPreparedMovement(),
            "#20 登船步子阶段下右键应取消登船步选择。"
        );
        _test.False(InfoWindow.Visible, "#20 右键取消登船步不得弹出 CharacterInfoWindow。");

        // 5) 空闲基础态 -> 右键单位打开 CharacterInfoWindow
        _world._on_battle_cell_right_clicked(_enemyA.GetAnchorCoord());
        await _wait.FramesAsync(1);
        _test.True(InfoWindow.Visible, "#20 无活动子阶段时右键单位应正常打开 CharacterInfoWindow。");
        _test.Eq(InfoWindow.title_label.Text, _enemyA.display_name, "#20 右键敌人应显示对应敌方单位信息。");

        _world._runtime_proxy.CommandCloseActiveModal();
        await _wait.FramesAsync(1);
        _test.False(InfoWindow.Visible, "#20 关闭人物信息窗后应隐藏。");
    }

    private async Task TestCharacterInfoHotkeyIFullSkillsAndObservedUnitSwitcher()
    {
        List<StringName> eightActiveSkills = _session
            .GetContentCatalogTyped()
            .GetSkillDefinitionsTyped()
            .Values
            .Where(def => def != null && def.SkillTypeKind == SkillTypeKind.Active && def.CanUseInCombat())
            .Select(def => def.SkillId)
            .Distinct()
            .Take(8)
            .ToList();
        _test.True(
            eightActiveSkills.Count == 8,
            $"#20 内容目录应至少包含 8 个主动战斗技能，实际={eightActiveSkills.Count}。"
        );

        PrepareControlledBattle(eightActiveSkills, enemyOffsetX: 2, includeHiddenEnemy: true);
        await RenderBoardReadyAsync();

        _test.True(
            BattleObservationRules.IsKnownToPlayer(_state, _enemyA),
            "#20 可见敌人应满足 IsKnownToPlayer == true。"
        );
        _test.False(
            BattleObservationRules.IsKnownToPlayer(_state, _hiddenEnemy),
            "#20 潜行隐身远端敌人应满足 IsKnownToPlayer == false。"
        );

        // 按 I 快捷键打开当前聚焦/行动单位人物信息窗
        using (var keyI = new InputEventKey { Keycode = Key.I, Pressed = true })
        {
            _test.True(
                _world._handle_battle_input(keyI),
                "#20 战斗中按 I 键应被 _handle_battle_input 受理。"
            );
        }
        await _wait.FramesAsync(1);
        _test.True(InfoWindow.Visible, "#20 按 I 键应打开 CharacterInfoWindow。");
        _test.Eq(InfoWindow.title_label.Text, _actor.display_name, "#20 按 I 键默认应展示当前聚焦/行动单位。");

        // 验证移除 6 技能截断上限
        GameRuntimeCharacterInfoContext context = _world._runtime_proxy.GetCharacterInfoContextTyped();
        GameRuntimeCharacterInfoSection skillSection = context?.Sections.FirstOrDefault(
            section => section.Title == "技能摘要"
        );
        _test.True(skillSection != null, "#20 人物信息应包含“技能摘要”分区。");
        _test.Eq(
            skillSection?.Entries.Count ?? 0,
            8,
            $"#20 移除 6 技能上限后应完整展示全部 8 个技能，实际={skillSection?.Entries.Count ?? 0}。"
        );

        // 验证窗内单位切换器（仅包含可见我方/敌方，绝不泄露隐身未观测敌人）
        Control switcherBar = InfoWindow.FindChild("UnitSwitcherBar", true, false) as Control;
        Button prevButton = InfoWindow.FindChild("PrevUnitButton", true, false) as Button;
        Button nextButton = InfoWindow.FindChild("NextUnitButton", true, false) as Button;
        Label badgeLabel = InfoWindow.FindChild("UnitSwitcherBadge", true, false) as Label;

        _test.True(switcherBar?.Visible == true, "#20 战斗中存在多个可观测单位时，UnitSwitcherBar 应可见。");
        _test.True(
            prevButton != null && nextButton != null && badgeLabel != null,
            "#20 单位切换器应包含 Prev/Next 按钮与状态徽章。"
        );
        _test.True(
            badgeLabel.Text.Contains("我方") && badgeLabel.Text.Contains("共 3 单位"),
            $"#20 切换器应只统计 3 个已观测单位（排除潜行暗敌），实际徽章={badgeLabel.Text}。"
        );
        await CaptureNativeFrameAsync("p2_live_1280x720_character_info_switcher.png");

        var visitedUnitIds = new List<StringName>();
        var visitedTitles = new List<string>();
        for (int step = 0; step < 4; step++)
        {
            GameRuntimeCharacterInfoContext currentCtx = _world._runtime_proxy.GetCharacterInfoContextTyped();
            visitedUnitIds.Add(currentCtx?.UnitId ?? new StringName(""));
            visitedTitles.Add(InfoWindow.title_label.Text);
            nextButton.EmitSignal(BaseButton.SignalName.Pressed);
            await _wait.FramesAsync(1);
        }

        _test.True(
            visitedUnitIds.Contains(_actor.unit_id)
                && visitedUnitIds.Contains(_allyB.unit_id)
                && visitedUnitIds.Contains(_enemyA.unit_id),
            $"#20 单位切换器应覆盖全部可观测我方与敌方单位，实际={string.Join(",", visitedUnitIds)}。"
        );
        _test.False(
            visitedUnitIds.Contains(_hiddenEnemy.unit_id)
                || visitedTitles.Contains(_hiddenEnemy.display_name),
            "#20 单位切换器严禁泄露未观测/隐身敌方单位。"
        );

        // 验证键盘 ] / [ 快捷键切换
        StringName beforeBracket = _world._runtime_proxy.GetCharacterInfoContextTyped()?.UnitId ?? new StringName("");
        using (var bracketRight = new InputEventKey { Keycode = Key.Bracketright, Pressed = true })
        {
            InfoWindow._UnhandledInput(bracketRight);
        }
        await _wait.FramesAsync(1);
        StringName afterBracketRight = _world._runtime_proxy.GetCharacterInfoContextTyped()?.UnitId ?? new StringName("");
        _test.False(
            afterBracketRight == beforeBracket,
            "#20 CharacterInfoWindow 打开时按 ] 键应切换到下一个单位。"
        );
        using (var bracketLeft = new InputEventKey { Keycode = Key.Bracketleft, Pressed = true })
        {
            InfoWindow._UnhandledInput(bracketLeft);
        }
        await _wait.FramesAsync(1);
        StringName afterBracketLeft = _world._runtime_proxy.GetCharacterInfoContextTyped()?.UnitId ?? new StringName("");
        _test.Eq(
            afterBracketLeft,
            beforeBracket,
            "#20 CharacterInfoWindow 打开时按 [ 键应切回上一个单位。"
        );

        _world._runtime_proxy.CommandCloseActiveModal();
        await _wait.FramesAsync(1);
        _test.False(InfoWindow.Visible, "#20 测试结束后关闭人物信息窗。");
    }

    private async Task TestHeldWasdSmoothPanDragPanAndPresentationBusyBuffer()
    {
        PrepareControlledBattle(new[] { BasicAttackSkillId, ArcaneMissileSkillId }, enemyOffsetX: 2);
        await RenderBoardReadyAsync();

        // 1) 持续按住 WASD 在 _Process(delta) 中平滑移镜 + 松开即停 + 打开弹窗清空按键
        Board.ZoomViewport(3, new Vector2(640.0f, 360.0f));
        Board.CenterOnCoord(_actor.GetAnchorCoord(), preserveZoom: true, instant: true);
        await _wait.FramesAsync(1);

        Vector2 posBeforeHold = Board.Position;
        using (var holdD = new InputEventKey { Keycode = Key.D, Pressed = true })
        {
            _world._UnhandledInput(holdD);
        }
        _world._Process(0.05);
        Vector2 posAfterStep1 = Board.Position;
        _world._Process(0.05);
        Vector2 posAfterStep2 = Board.Position;

        _test.True(
            posAfterStep1.X < posBeforeHold.X && posAfterStep2.X < posAfterStep1.X,
            $"#23 按住 D 键在连续 _Process 帧应持续平滑右移镜头：{posBeforeHold.X:F1} -> {posAfterStep1.X:F1} -> {posAfterStep2.X:F1}。"
        );

        using (var releaseD = new InputEventKey { Keycode = Key.D, Pressed = false })
        {
            _world._UnhandledInput(releaseD);
        }
        _world._Process(0.05);
        _test.True(
            Board.Position.IsEqualApprox(posAfterStep2),
            "#23 松开 D 键后 _Process 不应继续移动镜头。"
        );

        // 按住 S 键同时打开弹窗 -> 清空持续按住状态
        using (var holdS = new InputEventKey { Keycode = Key.S, Pressed = true })
        {
            _world._UnhandledInput(holdS);
        }
        _world._on_battle_cell_right_clicked(_actor.GetAnchorCoord());
        await _wait.FramesAsync(1);
        _test.True(InfoWindow.Visible, "#23 验证弹窗清空 WASD 状态前人物信息窗应已打开。");
        Vector2 posWhenModalOpen = Board.Position;
        _world._Process(0.05);
        _test.True(
            Board.Position.IsEqualApprox(posWhenModalOpen),
            "#23 弹窗打开期间不得继续执行战斗镜头平移。"
        );
        _world._runtime_proxy.CommandCloseActiveModal();
        await _wait.FramesAsync(1);
        _world._Process(0.05);
        _test.True(
            Board.Position.IsEqualApprox(posWhenModalOpen),
            "#23 关闭弹窗后残留按住状态必须已清空，不能继续卡键移镜。"
        );

        // 2) BattleBoard2D.HandleViewportMouseButtonEvent：右键拖拽/短按、空地左键拖拽/短按、演出期中键/右键拖拽
        Board.CenterOnCoord(_actor.GetAnchorCoord(), preserveZoom: true, instant: true);
        await _wait.FramesAsync(1);

        int leftClicks = 0;
        int rightClicks = 0;
        void OnBoardLeftClick(Vector2I _) => leftClicks++;
        void OnBoardRightClick(Vector2I _) => rightClicks++;
        Board.battle_cell_clicked += OnBoardLeftClick;
        Board.battle_cell_right_clicked += OnBoardRightClick;
        try
        {
            // 右键拖拽 > 6px -> 移镜且不发射右键点击
            Vector2 posBeforeRightDrag = Board.Position;
            Vector2 dragStart = new(640.0f, 360.0f);
            Vector2 dragEnd = new(580.0f, 320.0f);
            Board.HandleViewportMouseButtonEvent(dragStart, MouseButton.Right, true, presentation_busy: false);
            Board.HandleViewportMouseMotion(dragEnd, (int)MouseButtonMask.Right);
            Board.HandleViewportMouseButtonEvent(dragEnd, MouseButton.Right, false, presentation_busy: false);
            _test.False(
                Board.Position.IsEqualApprox(posBeforeRightDrag),
                "#23 右键拖拽超过 6px 应平移战斗镜头。"
            );
            _test.Eq(rightClicks, 0, "#23 右键拖拽平移释放后不得误发射 battle_cell_right_clicked。");

            // 短按右键 <= 6px -> 发射右键点击
            Vector2 actorPos = Board.CoordToViewportPosition(_actor.GetAnchorCoord());
            Board.HandleViewportMouseButtonEvent(actorPos, MouseButton.Right, true, presentation_busy: false);
            Board.HandleViewportMouseMotion(actorPos + new Vector2(2.0f, 1.0f), (int)MouseButtonMask.Right);
            Board.HandleViewportMouseButtonEvent(actorPos + new Vector2(2.0f, 1.0f), MouseButton.Right, false, presentation_busy: false);
            _test.Eq(rightClicks, 1, "#23 短按右键（<=6px）释放时应正常发射 battle_cell_right_clicked。");
            _world._runtime_proxy.CommandCloseActiveModal();
            await _wait.FramesAsync(1);

            // 查找一个可见空地格用于测试空地左键拖拽与短按
            Vector2I emptyCoord = FindEmptyCellNear(_actor.GetAnchorCoord());
            _test.True(emptyCoord.X >= 0, "#23 应存在可用于测试空地拖拽的空战斗格。");
            Vector2 emptyPos = Board.CoordToViewportPosition(emptyCoord);
            Vector2 posBeforeLeftDrag = Board.Position;
            Board.HandleViewportMouseButtonEvent(emptyPos, MouseButton.Left, true, presentation_busy: false);
            Board.HandleViewportMouseMotion(emptyPos + new Vector2(-42.0f, -20.0f), (int)MouseButtonMask.Left);
            Board.HandleViewportMouseButtonEvent(emptyPos + new Vector2(-42.0f, -20.0f), MouseButton.Left, false, presentation_busy: false);
            _test.False(
                Board.Position.IsEqualApprox(posBeforeLeftDrag),
                "#23 空地左键拖拽超过 6px 应平移镜头。"
            );
            _test.Eq(leftClicks, 0, "#23 空地左键拖拽释放后不得误发射 battle_cell_clicked。");

            // 空地短按左键 <= 6px -> 发射左键点击
            Vector2 emptyPosAfterPan = Board.CoordToViewportPosition(emptyCoord);
            Board.HandleViewportMouseButtonEvent(emptyPosAfterPan, MouseButton.Left, true, presentation_busy: false);
            Board.HandleViewportMouseMotion(emptyPosAfterPan + new Vector2(1.0f, 1.0f), (int)MouseButtonMask.Left);
            Board.HandleViewportMouseButtonEvent(emptyPosAfterPan + new Vector2(1.0f, 1.0f), MouseButton.Left, false, presentation_busy: false);
            _test.Eq(leftClicks, 1, "#23 空地左键短按（<=6px）释放时应正常发射 battle_cell_clicked。");

            // 演出期（presentation_busy = true）：中键拖拽与右键拖拽仍可平移镜头，短按右键不发信号
            Vector2 posBeforeBusyMiddle = Board.Position;
            Board.HandleViewportMouseButtonEvent(dragStart, MouseButton.Middle, true, presentation_busy: true);
            Board.HandleViewportMouseMotion(dragStart + new Vector2(36.0f, 20.0f), (int)MouseButtonMask.Middle);
            Board.HandleViewportMouseButtonEvent(dragStart + new Vector2(36.0f, 20.0f), MouseButton.Middle, false, presentation_busy: true);
            _test.False(
                Board.Position.IsEqualApprox(posBeforeBusyMiddle),
                "#23 presentation_busy=true 时中键拖拽仍应正常平移镜头。"
            );

            Vector2 posBeforeBusyRight = Board.Position;
            int rightClicksBeforeBusy = rightClicks;
            Board.HandleViewportMouseButtonEvent(dragStart, MouseButton.Right, true, presentation_busy: true);
            Board.HandleViewportMouseMotion(dragStart + new Vector2(-36.0f, -18.0f), (int)MouseButtonMask.Right);
            Board.HandleViewportMouseButtonEvent(dragStart + new Vector2(-36.0f, -18.0f), MouseButton.Right, false, presentation_busy: true);
            _test.False(
                Board.Position.IsEqualApprox(posBeforeBusyRight),
                "#23 presentation_busy=true 时右键拖拽超过 6px 仍应正常平移镜头。"
            );
            _test.Eq(rightClicks, rightClicksBeforeBusy, "#23 演出期右键拖拽不得发射右键点击信号。");

            Board.HandleViewportMouseButtonEvent(actorPos, MouseButton.Right, true, presentation_busy: true);
            Board.HandleViewportMouseButtonEvent(actorPos, MouseButton.Right, false, presentation_busy: true);
            _test.Eq(rightClicks, rightClicksBeforeBusy, "#23 演出期短按右键不得发射右键点击信号。");
        }
        finally
        {
            Board.battle_cell_clicked -= OnBoardLeftClick;
            Board.battle_cell_right_clicked -= OnBoardRightClick;
        }

        // 3) 演出忙碌态视觉反馈 + 1 步轻量输入缓冲
        if (Panel.IsPresentationBusy)
        {
            Panel.SkipCurrentPresentation();
            await _wait.FramesAsync(2);
        }
        PrepareControlledBattle(new[] { BasicAttackSkillId, ArcaneMissileSkillId }, enemyOffsetX: 2);
        await RenderBoardReadyAsync();
        int missileSlot = FindSkillSlotIndex(ArcaneMissileSkillId);
        _test.True(missileSlot >= 0, "#23 应能找到用于缓冲测试的技能槽位。");
        Runtime.CommandBattleClearSkillTyped();
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
        _test.Eq(Runtime.GetSelectedBattleSkillId(), new StringName(""), "#23 启动演出前已选技能应为空。");

        Vector2I origin = _actor.GetAnchorCoord();
        Vector2I stepCell = FindEmptyCellNear(origin);
        var movementFact = new BattleMovementPresentation(
            _actor.unit_id,
            new[] { origin, stepCell },
            new[] { BattleFacing.East, BattleFacing.East },
            new[] { false, false }
        );

        bool started = Panel.PlayMovements(new[] { movementFact });
        _test.True(started && Panel.IsPresentationBusy, "#23 PlayMovements 应进入 IsPresentationBusy 状态。");

        _world._on_battle_skill_slot_selected(missileSlot);
        await _wait.FramesAsync(1);
        _test.Eq(
            Runtime.GetSelectedBattleSkillId(),
            new StringName(""),
            "#23 演出中点击技能槽不应立即提交，而是进入 1 步输入缓冲。"
        );
        _test.True(
            Panel.resolve_button != null && Panel.resolve_button.Modulate.A < 0.95f,
            $"#23 演出忙碌态下结算按钮应呈现忙碌压暗视觉反馈，实际 alpha={Panel.resolve_button?.Modulate.A:F2}。"
        );
        _test.True(
            Panel.hint_label != null && Panel.hint_label.Text.Contains("已预选技能"),
            $"#23 演出中缓冲技能后提示条应展示预约反馈，实际={Panel.hint_label?.Text}。"
        );

        // 跳过演出并完成最终快照同步 -> 自动消费 1 步缓冲并清除忙碌态
        Panel.SkipCurrentPresentation();
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "#23 演出结束并同步最终快照后 IsPresentationBusy 应恢复为 false。");
        _test.Eq(
            Runtime.GetSelectedBattleSkillId(),
            ArcaneMissileSkillId,
            "#23 演出结束并同步快照后，1 步缓冲的技能选择应自动生效。"
        );
        _test.True(
            Panel.resolve_button != null && Panel.resolve_button.Modulate.IsEqualApprox(Colors.White),
            "#23 演出结束后按钮忙碌视觉压暗应恢复为默认高亮。"
        );
    }

    private Vector2I FindEmptyCellNear(Vector2I origin)
    {
        Vector2I[] offsets =
        {
            new(0, -1),
            new(0, 1),
            new(-1, 0),
            new(1, 0),
            new(1, -1),
            new(-1, -1),
        };
        foreach (Vector2I offset in offsets)
        {
            Vector2I candidate = origin + offset;
            if (!_state.ContainsCell(candidate))
                continue;
            BattleCellState cell = _state.GetCell(candidate);
            if (cell != null && cell.passable && cell.occupant_unit_id == "")
                return candidate;
        }
        return new Vector2I(-1, -1);
    }

    private async Task CaptureNativeFrameAsync(string fileName)
    {
        string captureDirectory = OS.GetEnvironment("MAGIC_BATTLE_P2_CAPTURE_DIR");
        if (string.IsNullOrEmpty(captureDirectory) || DisplayServer.GetName() == "headless")
            return;
        await _wait.FramesAsync(4);
        System.IO.Directory.CreateDirectory(captureDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(
            capture.SavePng(System.IO.Path.Combine(captureDirectory, fileName)),
            Error.Ok,
            $"实机截图保存应成功：{fileName}"
        );
    }
}
