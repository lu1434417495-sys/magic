using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled production-scene integration. The command and its repeat-stage facts
// remain production-owned; only hit and damage resolution are deterministic here.
public partial class run_saint_blade_combo_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SaintBladeSkillId = "saint_blade_combo";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target;
    private Vector2I _center;

    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleRepeatAttackPresentationPlayer RepeatPlayer =>
        Board._controller.CurrentActionPlayer as BattleRepeatAttackPresentationPlayer;
    private bool Native => DisplayServer.GetName() != "headless";

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            Root.Title = "圣剑连斩 · 正式棋盘演示";
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_saint_blade_combo/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "创建独享圣剑演示世界。");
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
            _center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
            new DisplaySettingsService().ApplySettings(new(new(1280, 720), false), Root);
            await _wait.FramesAsync(3);
            _test.Eq(BattleAnimationProfiles.Production.Resolve("saint_blade_combo",
                BattleAnimationTemplateKind.AuraRepeatAttack).Template,
                BattleAnimationTemplateKind.AuraRepeatAttack, "圣剑命名预设解析为斗气连斩模板。");

            bool record = Native && Environment.GetEnvironmentVariable("MAGIC_SAINT_COMBO_CAPTURE_FRAMES") == "1";
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckPlayback("primary", facing, record);
            await CheckNormalComboHasNoSaintProfile();
            await CheckAppearanceMatrix();
            foreach (string branch in new[] { "first_miss", "shield", "critical", "kill", "aura_empty" })
                await CheckPlayback(branch, BattleFacing.East, false);
            await CheckBarrierBlocked();
            await CheckLargeDeltaAdvance();
            await CheckCancellation();
        }
        catch (Exception exception) { _test.Fail($"Saint blade combo presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享圣剑测试存档。");
            RequestTestExit(_test.Finish("Saint blade combo presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing, StringName skillId = default,
        string appearance = "battle.unit.player.warrior")
    {
        if (skillId == default) skillId = SaintBladeSkillId;
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        Vector2I direction = BattleFacingRules.Direction(facing);
        _actor = ComboStrikePresentationFixture.Actor(_center - direction, stamina: 100, level: 5, skillId);
        _actor.battle_sprite_asset_id = appearance;
        _actor.display_name = "圣剑连斩演示";
        NativePresentationEquipmentFixture.EquipAuthoredWeapon(
            Runtime, _actor, "saint_blade_presentation_member", "steel_longsword");
        _actor.attribute_snapshot.SetValue("aura_max", 200);
        _actor.UnlockCombatResource("aura");
        _actor.SetCurrentAura(branch is "aura_empty" or "appearance" ? 1 : 100);
        _target = ComboStrikePresentationFixture.Unit("saint_blade_target", "enemy", _center,
            "battle.unit.player.shield_warrior", branch == "kill" ? 1 : 1000);
        _target.display_name = "高生命训练对手";
        _target.SetFacing(facing);
        if (branch == "shield")
            _target.ReplaceShieldStateTyped(5000, 5000, 999, "saint_test_shield", _target.unit_id, "test");
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, new[] { _target,
            ComboStrikePresentationFixture.Unit("saint_sentinel", "enemy", Vector2I.Zero,
                "battle.unit.player.archer") });
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        ComboStrikePresentationFixture.Configure(Runtime.GetBattleRuntime(),
            successfulStages: branch == "first_miss" ? 0 : 12,
            critical: branch == "critical", firstMissThenHit: branch == "first_miss");
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_actor), Vector2.Zero), (Token(_target), Vector2.Zero));
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command(StringName skillId = default) => ComboStrikePresentationFixture.Command(
        _actor, _target, skillId == default ? SaintBladeSkillId : skillId);

    private BattleRepeatAttackPresentation Issue(StringName skillId = default)
    {
        BattlePreview preview = _world._runtime_proxy.PreviewBattleCommand(Command(skillId));
        _test.True(preview.allowed, "正式圣剑命令允许：" + string.Join(" / ", preview.LogLinesTyped));
        BattleTestFixture.DisposeBattlePreview(preview);
        var result = _world._runtime_proxy.IssueBattleCommand(Command(skillId));
        _test.True(result.Ok && Panel.IsPresentationPlaying, "正式命令启动重复攻击播放。");
        BattleRepeatAttackPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .ActionPresentations.Single().As<BattleRepeatAttackPresentation>();
        _test.True(fact != null, "正式命令发布重复攻击事实。");
        return fact;
    }

    private async Task CheckPlayback(string branch, BattleFacing facing, bool record,
        string appearance = "battle.unit.player.warrior")
    {
        Prepare(branch, facing, appearance: appearance); await RenderBoard();
        int beforeHp = _target.GetCurrentHp();
        string appearanceName = appearance[(appearance.LastIndexOf('.') + 1)..];
        string captureKey = $"{branch}-{appearanceName}-{facing}";
        int recordedFrame = 0;
        if (record)
            for (int frame = 0; frame < 3; frame++)
                await Capture($"{captureKey}/frames/{recordedFrame++:D4}");
        BattleRepeatAttackPresentation fact = Issue();
        _test.Eq(fact.AnimationProfileId, "saint_blade_combo", "生产圣剑技能把命名动画预设冻结到事实。");
        _test.True(fact.Stages.Count > 0, "圣剑正式命令至少产生一段真实攻击。");
        _test.Eq(fact.Stages[0].AttackFacing, facing, "圣剑四向攻击使用真实目标方向。");
        if (branch == "first_miss") _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.Miss, "首击未命中真实停止。");
        if (branch == "aura_empty")
        {
            _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.InsufficientResource, "斗气耗尽真实停止。");
            _test.Eq(fact.CostResourceKind, CombatResourceKind.Aura, "斗气耗尽以正式斗气资源结算。");
        }
        if (branch == "critical") _test.True(fact.Stages[0].CriticalHit, "首段暴击来自正式冻结事实。");
        if (branch == "shield") _test.True(fact.Stages[0].ShieldAbsorbed > 0 && fact.Stages[0].HpDamage == 0,
            "首段护盾吸收来自正式结算。");
        if (branch == "kill") _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.TargetDown, "击倒真实停止。");
        if (branch == "appearance") _test.Eq(fact.Stages.Count, 1, "外观矩阵通过斗气不足自然收敛为一击。");
        int settledHp = _target.GetCurrentHp(), settledAura = _actor.GetCurrentAura(), tu = _state.timeline.current_tu;
        _test.Eq(HpText(), $"{fact.TargetBefore.Hp}/{fact.TargetBefore.MaxHp}", "首帧沿用接触前正式血量。");
        var seen = new HashSet<BattleActionPresentationStage>();
        bool sawAura = false, sawContact = false;
        bool windupCaptured = false, contactCaptured = false, recoveryCaptured = false;
        int applied = 0;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 720; frame++)
        {
            BattleActionPresentationStage stage = Board._controller.CurrentActionStage;
            seen.Add(stage);
            int nextApplied = RepeatPlayer?.AppliedRepeatStageCount ?? 0;
            _test.True(nextApplied >= applied, "重复段事实游标不倒退。"); applied = nextApplied;
            BattleActionUnitSnapshot expected = applied == 0 ? fact.TargetBefore : fact.Stages[applied - 1].TargetAtImpact;
            _test.Eq(HpText(), $"{expected.Hp}/{expected.MaxHp}", "HP 仅在对应正式接触段投影。");
            sawContact |= applied > 0;
            sawAura |= TemporaryAuraNodes(Board) > 0;
            double elapsed = frame * (record ? 1.0 / 60 : 0.01);
            if (!windupCaptured && stage == BattleActionPresentationStage.Anticipation
                && elapsed is >= 0.20 and <= 0.27 && TemporaryAuraNodes(Board) > 0)
            {
                windupCaptured = true;
                await Capture($"{captureKey}_windup");
            }
            if (!contactCaptured && applied > 0)
            {
                contactCaptured = true;
                await Capture($"{captureKey}_contact");
            }
            if (!recoveryCaptured && stage == BattleActionPresentationStage.Recovery)
            {
                recoveryCaptured = true;
                await Capture($"{captureKey}_recovery");
            }
            if (record && frame % 3 == 0) await Capture($"{captureKey}/frames/{recordedFrame++:D4}");
            Panel._Process(record ? 1.0 / 60 : 0.01);
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "圣剑收势释放公共播放门控。");
        _test.True(sawContact, "正式播放经过至少一次接触。");
        _test.True(seen.Contains(BattleActionPresentationStage.Anticipation)
            && seen.Contains(BattleActionPresentationStage.Strike)
            && seen.Contains(BattleActionPresentationStage.Recovery), "起手、连斩、收势都被实际播放。");
        _test.True(sawAura, "圣剑 profile 在播放中创建斗气特效节点。");
        _test.True(windupCaptured && contactCaptured && recoveryCaptured,
            "聚气、首次接触和实际收势均保留唯一关键帧。");
        _test.Eq(_target.GetCurrentHp(), settledHp, "播放器不重复结算目标HP。");
        _test.Eq(_actor.GetCurrentAura(), settledAura, "播放器不重复扣斗气。");
        _test.Eq(_state.timeline.current_tu, tu, "播放不推进正式TU。");
        if (branch == "first_miss" || branch == "shield") _test.Eq(settledHp, beforeHp, "未命中和全护盾不伪造HP伤害。");
        if (branch == "kill") _test.True(Token(_target) == null || !Token(_target).Visible, "击倒目标在收势后消失。");
        AssertStanding("播放完成");
        _test.Eq(TemporaryRepeatNodes(Board), 0, "收势清理连斩、斗气、飘字和音频临时节点。");
        await Capture($"{captureKey}_final");
        if (record)
            for (int frame = 0; frame < 3; frame++)
                await Capture($"{captureKey}/frames/{recordedFrame++:D4}");
    }

    private async Task CheckNormalComboHasNoSaintProfile()
    {
        Prepare("normal", BattleFacing.East, ComboStrikePresentationFixture.SkillId); await RenderBoard();
        bool record = Native && Environment.GetEnvironmentVariable("MAGIC_SAINT_COMBO_CAPTURE_FRAMES") == "1";
        int recordedFrame = 0;
        if (record) for (int i = 0; i < 3; i++) await Capture($"normal-warrior-East/frames/{recordedFrame++:D4}");
        BattleRepeatAttackPresentation fact = Issue(ComboStrikePresentationFixture.SkillId);
        _test.Eq(fact.AnimationProfileId, "", "普通连击不带圣剑斗气动画预设。");
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 720; frame++)
        {
            _test.Eq(TemporaryAuraNodes(Board), 0, "普通连击播放中不创建斗气 profile 节点。");
            if (record && frame % 3 == 0) await Capture($"normal-warrior-East/frames/{recordedFrame++:D4}");
            Panel._Process(record ? 1.0 / 60 : 0.03); await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "普通连击在有界时限内完成。");
        _test.Eq(TemporaryAuraNodes(Board), 0, "普通连击不创建斗气 profile 节点。");
        if (record) for (int i = 0; i < 3; i++) await Capture($"normal-warrior-East/frames/{recordedFrame++:D4}");
    }

    private async Task CheckAppearanceMatrix()
    {
        foreach (StringName appearance in BattleUnitFacingArt.Appearances)
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await CheckPlayback("appearance", facing, false, appearance.ToString());
    }

    private async Task CheckCancellation()
    {
        foreach (bool afterImpact in new[] { false, true })
        {
            Prepare("primary", BattleFacing.South); await RenderBoard();
            BattleRepeatAttackPresentation fact = Issue();
            if (!afterImpact)
            {
                Panel._Process(0.10);
                _test.False(Board._controller.PresentationImpactApplied, "0.10秒取消发生在首次接触前。");
            }
            else
            {
                for (int frame = 0; frame < 120 && !Board._controller.PresentationImpactApplied; frame++)
                    Panel._Process(0.01);
                _test.True(Board._controller.PresentationImpactApplied, "接触后取消等待真实ImpactApplied，不猜测时长。");
            }
            _test.True(Panel.IsPresentationPlaying, "取消前确实处于正式圣剑播放中。");
            Panel.CancelPresentationPlayback(); Panel.CancelPresentationPlayback();
            await _wait.FramesAsync(2);
            _test.False(Panel.IsPresentationPlaying, "取消幂等释放播放门控。");
            BattleActionUnitSnapshot targetAfter = fact.UnitsAfter.Single(unit => unit.UnitId == _target.unit_id);
            if (targetAfter.IsAlive)
                _test.Eq(HpText(), $"{targetAfter.Hp}/{targetAfter.MaxHp}", "取消回对齐正式最终HP。");
            else
                _test.True(Token(_target) == null || !Token(_target).Visible,
                    "取消回对齐正式击倒终态，已移除单位不残留血条。");
            AssertStanding(afterImpact ? "接触后取消" : "接触前取消");
            _test.Eq(TemporaryRepeatNodes(Board), 0, "取消清理斗气和连斩临时节点。");
        }
    }

    private async Task CheckBarrierBlocked()
    {
        Prepare("barrier", BattleFacing.East);
        var barrier = new BattleBarrierInstanceState
        {
            BarrierInstanceId = "saint_blade_barrier",
            ProfileId = "saint_blade_barrier",
            DisplayName = "圣剑测试屏障",
            SourceUnitId = _target.unit_id,
            AnchorCoord = _target.GetAnchorCoord(),
            RadiusCells = 0,
            AreaPattern = "diamond",
            RemainingTu = 100,
            CatchAllProjectedEffects = true,
        };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active", DisplayName = "屏障" } });
        _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        await RenderBoard();
        int beforeHp = _target.GetCurrentHp();
        BattleRepeatAttackPresentation fact = Issue();
        _test.Eq(fact.AnimationProfileId, "saint_blade_combo", "屏障分支保留正式圣剑动画预设。");
        _test.Eq(fact.Stages.Count, 0, "屏障在首段前阻挡时不伪造攻击段。");
        _test.Eq(fact.EndReason, BattleRepeatAttackPresentationEndReason.BarrierBlocked, "屏障阻挡使用正式结束原因。");
        _test.True(fact.BlockedCoord.HasValue, "屏障分支冻结实际拦截位置。");
        _test.Eq(_target.GetCurrentHp(), beforeHp, "屏障阻挡不改变目标正式HP。");
        var stages = new HashSet<BattleActionPresentationStage>();
        bool sawEffect = false;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 180; frame++)
        {
            stages.Add(Board._controller.CurrentActionStage);
            sawEffect |= TemporaryRepeatNodes(Board) > 0;
            _test.Eq(HpText(), $"{beforeHp}/{fact.TargetBefore.MaxHp}", "屏障播放期间不投影虚构伤害。");
            Panel._Process(0.01);
            await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "屏障起手、阻挡与收势在有界时限内完成。");
        _test.True(stages.Contains(BattleActionPresentationStage.Anticipation)
            && stages.Contains(BattleActionPresentationStage.Strike)
            && stages.Contains(BattleActionPresentationStage.Impact)
            && stages.Contains(BattleActionPresentationStage.Recovery), "屏障分支实际经过起手、阻挡接触与收势。");
        _test.True(sawEffect, "屏障分支创建可清理的正式临时特效。");
        _test.Eq(_target.GetCurrentHp(), beforeHp, "屏障播放不二次改变目标HP。");
        AssertStanding("屏障收势后");
        _test.Eq(TemporaryRepeatNodes(Board), 0, "屏障收势清理斗气、阻挡和音频节点。");
    }

    private async Task CheckLargeDeltaAdvance()
    {
        Prepare("primary", BattleFacing.West); await RenderBoard();
        BattleRepeatAttackPresentation fact = Issue();
        BattleRepeatAttackPresentationPlayer player = RepeatPlayer;
        _test.True(fact.Stages.Count > 1 && player != null, "大步进用正式圣剑多段事实启动播放器。");
        int settledHp = _target.GetCurrentHp(), settledAura = _actor.GetCurrentAura(), tu = _state.timeline.current_tu;
        Panel._Process(10);
        await _wait.NextFrameAsync();
        _test.False(Panel.IsPresentationPlaying, "单个大delta跨越圣剑全部段并完成收势。");
        _test.Eq(player?.AppliedRepeatStageCount ?? -1, fact.Stages.Count, "大delta按顺序消费每个正式接触段。");
        _test.Eq(_target.GetCurrentHp(), settledHp, "大delta播放不重复结算目标HP。");
        _test.Eq(_actor.GetCurrentAura(), settledAura, "大delta播放不重复支付斗气。");
        _test.Eq(_state.timeline.current_tu, tu, "大delta播放不推进正式TU。");
        AssertStanding("大delta收势后");
        _test.Eq(TemporaryRepeatNodes(Board), 0, "大delta终态清理斗气、连斩和音频节点。");
    }

    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());
    private string HpText() => Token(_target)?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text;
    private void AssertStanding(string context)
    {
        Node2D token = Token(_actor);
        Sprite2D body = token?.GetNodeOrNull<Sprite2D>("UnitSprite");
        _test.True(token != null && body != null && token.Visible, context + "：施术者恢复可见站姿。");
        _test.True(BattleUnitFacingArt.TryGetFrames(_actor.battle_sprite_asset_id, out StringName[] frames), context + "：外观提供站姿。");
        if (body != null && frames != null)
            _test.True(ReferenceEquals(body.Texture, EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(frames[(int)_actor.Facing])),
                context + "：施术者恢复正式防御朝向纹理。");
    }

    private static int TemporaryRepeatNodes(Node node)
    {
        string name = node.Name.ToString();
        int count = name.StartsWith("RepeatAttack", StringComparison.Ordinal)
            || name.StartsWith("SaintBlade", StringComparison.Ordinal)
            || name.Contains("AuraRepeatAttack", StringComparison.Ordinal)
            || node.GetType().Name == "BattleRepeatAttackAuraEffect" ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryRepeatNodes(child);
        return count;
    }

    private static int TemporaryAuraNodes(Node node)
    {
        int count = node.GetType().Name == "BattleRepeatAttackAuraEffect" || node.Name.ToString().Contains("Aura", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryAuraNodes(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_SAINT_COMBO_CAPTURE_DIR");
        if (!Native || string.IsNullOrEmpty(directory) || !System.IO.Path.IsPathRooted(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = System.IO.Path.Combine(directory, name + ".png");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.GetSize(), new Vector2I(1280, 720), "圣剑原生捕获为1280x720。");
        _test.Eq(image.SavePng(path), Error.Ok, "保存圣剑原生画面。");
    }
}
