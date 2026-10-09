using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled production-rendering fixture. It exercises a real rabbit jump command and
// the real 25-skill HUD page, but it is not a natural player journey.
public partial class run_rabbit_jump_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "racial_rabbit_leap";
    private static readonly StringName[] FillerSkills =
    {
        "archer_aimed_shot", "archer_armor_piercer", "archer_arrow_rain", "archer_backstep_shot",
        "archer_breach_barrage", "archer_disrupting_arrow", "archer_double_nock", "archer_evasive_roll",
        "archer_execution_arrow", "archer_fan_volley", "archer_far_horizon", "archer_fearsignal_shot",
        "archer_flash_whistle", "archer_grapple_redeploy", "archer_harrier_mark", "archer_heartseeker",
        "archer_highground_claim", "archer_hunter_feint", "archer_hunter_mark", "archer_hunting_grid",
        "archer_killing_field", "archer_long_draw", "archer_multishot", "archer_pinning_shot",
    };

    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private Vector2I _destination;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private Node2D Token => Board.unit_layer.GetNodeOrNull<Node2D>(_actor.unit_id.ToString());
    private BattleJumpPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleJumpPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_rabbit_jump_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享测试世界。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors
                .First(anchor => anchor.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();

            new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
            Prepare();
            await RenderBoard();
            await CheckSecondSkillPage();
            await CheckRealCommandArc();
            CheckArcHeightProjection();
            CheckFailedRelocationAndCancellation();
        }
        catch (Exception exception) { _test.Fail("Rabbit jump presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Rabbit jump presentation regression"));
        }
    }

    private void Prepare()
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
        }
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        Vector2I origin = new(_state.map_size.X / 2 - 2, _state.map_size.Y / 2);
        _destination = origin + Vector2I.Right * 4;
        _actor = BattleTestFixture.BuildUnit("rabbit_jump_actor", "player", origin, 4, 100);
        _actor.display_name = "兔裔跳跃者";
        _actor.battle_sprite_asset_id = "battle.unit.player.mage";
        _actor.control_mode = "manual";
        _actor.attribute_snapshot.SetValue("strength", 16);
        _actor.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        _actor.SetCurrentStamina(100);
        var skills = FillerSkills.Concat(new[] { SkillId }).ToArray();
        _actor.SetKnownActiveSkillIds(skills);
        foreach (StringName skill in skills) _actor.SetKnownSkillLevelTyped(skill, 1);
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        if (!content.IdentityCatalog.SubraceDefs.TryGetValue(
                "rabbit_half_orc",
                out SubraceDefinition rabbitSubrace
            ))
        {
            throw new InvalidOperationException("Production rabbit_half_orc subrace is missing.");
        }
        RaceTraitResolver.ApplyToUnit(
            _actor,
            new PassiveSourceContext { subrace_def = rabbitSubrace }
        );
        _actor.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = BattleInnateTraitRules.JumpDistanceStatusId, power = 2, stacks = 1,
        });
        _actor.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = BattleInnateTraitRules.JumpArcHeightStatusId, power = 1, stacks = 1,
        });
        var sentinel = BattleTestFixture.BuildUnit("rabbit_jump_sentinel", "enemy", Vector2I.Zero, 2, 100);
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { sentinel });
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600, "棋盘显示");
        await _wait.FramesAsync(4);
        BattleActionUnitSnapshot before = BattleActionUnitSnapshotCapture.Snapshot(_state, _actor);
        BattleActionUnitSnapshot after = before with { Anchor = _destination };
        Vector2 offset = Board._controller.PresentationPosition(after)
            - Board._controller.PresentationPosition(before);
        BattlePresentationTestFraming.Fit(Board, (Token, Vector2.Zero), (Token, offset));
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private async Task CheckSecondSkillPage()
    {
        Node layout = Panel.skill_grid.GetParent().GetParent();
        var pager = layout.GetNode<HBoxContainer>("SkillPageControls");
        var next = pager.GetNode<Button>("NextSkillPage");
        var label = pager.GetNode<Label>("SkillPageLabel");
        _test.True(pager.Visible && Panel.skill_grid.GetChildCount() == 20,
            "25项正式技能应显示第一页20项和分页控件。");
        next.EmitSignal(BaseButton.SignalName.Pressed);
        _test.Eq(label.Text, "技能 2 / 2", "第二页应显示真实页码。");
        _test.Eq(Panel.skill_grid.GetChildCount(), 5, "第二页应显示末尾5项技能。");
        using var hud = new BattleHudAdapter();
        hud.SetupRuntimeContext(Runtime);
        BattleHudSnapshot snapshot = hud.BuildSnapshot(_state, _actor.GetAnchorCoord(), "", "", "",
            Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "", null);
        BattleHudSkillSlotSnapshot rabbit = snapshot.SkillSlots.Single(slot => slot.SkillId == SkillId.ToString());
        _test.Eq(rabbit.Index, 24, "兔裔蹬地跃应位于25项场景的第二页末位。");
        await Capture("skills_page_2");
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = _actor.unit_id,
        skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
        target_coord = _destination,
    };

    private async Task CheckRealCommandArc()
    {
        Vector2 origin = Token.Position;
        _test.True(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed,
            "正式规则应允许兔裔选择四格外落点。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        BattleJumpPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleJumpPresentation>().Single();
        _test.True(fact.Relocated && Player != null, "正式命令应自动进入身体跳跃player。");
        _test.True(Token.Position.IsEqualApprox(origin), "起始帧仍应站在真实起点。");
        Vector2 standingScale = Token.TokenBody().Scale;

        Panel._Process(0.10);
        _test.True(Token.Position.IsEqualApprox(origin), "蓄腿阶段不应提前平移。");
        _test.True(Token.TokenBody().Scale.Y < standingScale.Y, "蓄腿阶段应有可读的身体压缩。");
        await Capture("jump_prepare");

        Panel._Process(0.31);
        BattleJumpPresentationPlayer player = Player;
        Vector2 expected = player.OriginScreenPosition.Lerp(player.DestinationScreenPosition, .5f)
            + player.LayerScreenVector * player.CurrentArcLiftLayers;
        _test.True(Token.Position.DistanceTo(expected) < 1.5f,
            "空中中点应沿真实地面投影插值并按正式弧高抬升。");
        _test.True(Mathf.IsEqualApprox(player.CurrentArcLiftLayers, fact.ArcHeight),
            "同高端点的中点抬升应正好达到正式ArcHeight。");
        await Capture("jump_airborne");

        Panel._Process(0.24);
        _test.True(Player?.ImpactApplied == true, "落地阶段应应用landing参与者事实。");
        _test.True(Token.Position.IsEqualApprox(Board._controller.PresentationPosition(fact.SourceAfter)),
            "落地应使用冻结后的真实坐标和高度。");
        _test.True(Board.unit_layer.FindChild("JumpLandingDust", true, false) != null,
            "身体落地应产生少量程序尘土。");
        await Capture("jump_landing");
        Panel._Process(1);
        _test.False(Panel.IsPresentationBusy, "跳跃恢复后应结束并交还外层重投影。");
        CheckClean();
        await RecordMotion(fact);
    }

    private void CheckArcHeightProjection()
    {
        BattleActionUnitSnapshot before = BattleActionUnitSnapshotCapture.Snapshot(_state, _actor);
        BattleActionUnitSnapshot after = before with { Anchor = before.Anchor + Vector2I.Right };
        float low = MidArcLift(new BattleJumpPresentation(before, after, 1, true));
        float high = MidArcLift(new BattleJumpPresentation(before, after, 4, true));
        _test.True(high > low + 2.9f, "不同正式ArcHeight应产生对应的可读弧高差。");
    }

    private float MidArcLift(BattleJumpPresentation fact)
    {
        _test.True(Board._controller.PlayPresentation(new BattleActionPresentation[] { fact }),
            "合成弧高事实应进入同一正式player。");
        Board._controller.AdvancePresentation((BattleJumpPresentationPlayer.TakeoffAt
            + BattleJumpPresentationPlayer.LandingAt) * .5);
        float lift = Player.CurrentArcLiftLayers;
        Board._controller.CancelPresentation();
        CheckClean();
        return lift;
    }

    private void CheckFailedRelocationAndCancellation()
    {
        BattleActionUnitSnapshot before = BattleActionUnitSnapshotCapture.Snapshot(_state, _actor);
        BattleActionUnitSnapshot after = before with { Hp = 83 };
        var failed = new BattleJumpPresentation(before, after, 5, false);
        Vector2 origin = Board._controller.PresentationPosition(before);
        _test.True(Board._controller.PlayPresentation(new BattleActionPresentation[] { failed }),
            "未完成落位的冻结事实仍可表现边界反应。");
        Board._controller.AdvancePresentation(.25);
        _test.True(Token.Position.IsEqualApprox(origin), "未完成落位不得飞向目标或制造空中位移。");
        _test.False(Player.ImpactApplied, "未完成落位不得伪造Landing检查点。");
        Board._controller.AdvancePresentation(1);
        _test.Eq(Token.TokenHealthText().Text, "83/100", "终态应保留真实边界反应结果。");
        CheckClean();

        BattleActionUnitSnapshot landing = before with { Anchor = before.Anchor + Vector2I.Down };
        var cancel = new BattleJumpPresentation(before, landing, 3, true);
        Board._controller.PlayPresentation(new BattleActionPresentation[] { cancel });
        Board._controller.AdvancePresentation(.38);
        Board._controller.CancelPresentation();
        _test.True(Token.Position.IsEqualApprox(Board._controller.PresentationPosition(landing)),
            "中途取消应清理临时姿态并投影冻结终态。");
        CheckClean();
    }

    private void CheckClean()
    {
        _test.False(Board.unit_layer.GetChildren().Any(node =>
                node.Name.ToString().StartsWith("Jump", StringComparison.Ordinal)),
            "完成或取消后应清理所有跳跃尘土节点。");
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_RABBIT_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok,
            "保存兔裔跳跃受控原生画面。");
    }

    // Optional 30 fps controlled replay through the production board/player. This is native
    // rendering evidence from the frozen formal-command fact, not a natural player-journey E2E.
    private async Task RecordMotion(BattleJumpPresentation fact)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_RABBIT_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;

        string motionDirectory = System.IO.Path.Combine(directory, "motion");
        System.IO.Directory.CreateDirectory(motionDirectory);
        bool replaying = Board._controller.PlayPresentation(new BattleActionPresentation[] { fact });
        _test.True(
            replaying,
            "正式命令的冻结Jump事实应能通过同一production player受控回放。"
        );
        _test.True(Player != null, "受控录帧应继续使用正式BattleJumpPresentationPlayer。");
        if (!replaying || Player == null)
        {
            Board._controller.CancelPresentation();
            CheckClean();
            return;
        }

        const double frameDelta = 1.0 / 30.0;
        const int lastFrame = 27; // Inclusive: frame 000 at 0.0 s through frame 027 at 0.9 s.
        for (int frame = 0; frame <= lastFrame; frame++)
        {
            if (frame > 0) Board._controller.AdvancePresentation(frameDelta);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using Image image = Root.GetTexture().GetImage();
            _test.Eq(
                image.SavePng(System.IO.Path.Combine(motionDirectory, $"frame_{frame:D3}.png")),
                Error.Ok,
                "保存兔裔跳跃30fps受控原生动画帧。"
            );
        }
        Board._controller.CancelPresentation();
        CheckClean();
    }
}
