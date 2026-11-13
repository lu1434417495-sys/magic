using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled fixture: formal content/commands and the production world battle renderer.
public partial class run_azure_dragon_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_azure_dragon_pierce";
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _ally;
    private BattleUnitState[] _targets;
    private Vector2I _end;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private Node2D Token(BattleUnitState unit) => Board.unit_layer.GetNodeOrNull<Node2D>(unit.unit_id.ToString());
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_azure_dragon/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session); _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "独享测试存档。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world); await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "生成测试战斗");
            _world.SetProcess(false); Runtime.CommandConfirmBattleStartTyped(); _state = Runtime.GetBattleState();
            bool large = System.Environment.GetEnvironmentVariable("MAGIC_AZURE_DRAGON_4K") == "1";
            new DisplaySettingsService().ApplySettings(new(large ? new(3840, 2160) : new(1280, 720), false), Root);
            await _wait.FramesAsync(3);
            if (System.Environment.GetEnvironmentVariable("MAGIC_AZURE_DRAGON_VISUAL_ONLY") == "1")
            {
                await CheckPlayback("hit", BattleFacing.East, 9);
                return;
            }
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>()) await CheckPlayback("hit", facing, 9);
            foreach (string branch in new[] { "shield", "immune", "kill", "empty", "locked" }) await CheckPlayback(branch, BattleFacing.East, 9);
            await CheckBarrier();
            await CheckPlayback("large_height", BattleFacing.West, 9);
            for (int level = 0; level <= 8; level++) await CheckPlayback("level", BattleFacing.West, level);
            await CheckCancellation(false); await CheckCancellation(true); await CheckRejected(); CheckPreview();
        }
        catch (Exception exception) { _test.Fail($"Azure dragon presentation: {exception}"); }
        finally
        {
            _world?.QueueFree(); if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed) _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享存档。");
            RequestTestExit(_test.Finish("Azure dragon presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing, int level)
    {
        Panel.CancelPresentationPlayback();
        foreach (var cell in _state.Cells())
        { cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land"); cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear(); cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear(); }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        int range = level >= 8 ? 8 : level >= 6 ? 7 : level >= 3 ? 6 : 5;
        Vector2I direction = BattleFacingRules.Direction(facing), center = _state.map_size / 2;
        Vector2I source = center - direction * (range / 2); _end = source + direction * range;
        _actor = BattleTestFixture.BuildUnit("dragon_actor", "player", source, 2, 200);
        _actor.display_name = "苍龙贯日"; _actor.battle_sprite_asset_id = "battle.unit.player.warrior";
        _actor.control_mode = "manual"; _actor.SetFacing(BattleFacing.West);
        _actor.SetKnownActiveSkillIds(new[] { SkillId }); _actor.SetKnownSkillLevelTyped(SkillId, level, preserveZero: true);
        _actor.attribute_snapshot.SetValue("aura_max", 240); _actor.UnlockCombatResource("aura"); _actor.SetCurrentAura(240);
        if (branch == "locked") _actor.SetStatusEffect(new() { status_id = "test_lock", duration = 100, stacks = 1, lock_facing = true });
        _ally = BattleTestFixture.BuildUnit("dragon_ally", "player", source + direction, 2, 200);
        _ally.display_name = "友军"; _ally.battle_sprite_asset_id = "battle.unit.player.spear_warrior";
        _targets = Enumerable.Range(0, 3).Select(i =>
        {
            // Reverse ids/insertion order make near-to-far ordering an observable runtime contract.
            var u = BattleTestFixture.BuildUnit($"dragon_target_{3 - i}", "enemy", source + direction * (i == 0 ? 2 : i == 1 ? range - 2 : range), 2, branch == "kill" && i == 0 ? 5 : 200);
            u.display_name = $"守卫{i + 1}"; u.battle_sprite_asset_id = "battle.unit.player.shield_warrior";
            if (branch == "empty") u.SetAnchorCoord(new Vector2I(0, i));
            if (branch == "shield" && i == 0) u.ReplaceShieldStateTyped(100, 100, 100, "test_shield", u.unit_id, "test");
            if (branch == "immune" && i == 0) u.SetDamageResistanceTyped("force", "immune");
            return u;
        }).ToArray();
        if (branch == "large_height")
        {
            _ally.SetAnchorCoord(source + new Vector2I(-direction.Y, direction.X));
            _targets[0].SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _state.GetCell(_targets[0].GetAnchorCoord() + Vector2I.One).SetBaseHeight(5);
            _state.GetCell(_end).SetBaseHeight(5);
            _state.GetCell(source + direction * 3 + Vector2I.Down).SetTerrain("forest");
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "dragon_barrier",
                ProfileId = "dragon_barrier",
                DisplayName = "力场屏障",
                SourceUnitId = "other_unit",
                AnchorCoord = source + direction * 4,
                RadiusCells = 0,
                AreaPattern = "diamond",
                RemainingTu = 100,
                CatchAllProjectedEffects = true
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "dragon_layer", DisplayName = "力场屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _actor, _ally }, _targets.Reverse().ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new FixedHitMaxDamageResolver());
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(source);
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘可见");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, (Token(_actor), Vector2.Zero), (Token(_targets[^1]), Vector2.Zero),
            (Token(_actor), new Vector2(0, 200)), (Token(_targets[^1]), new Vector2(0, 200)));
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = _actor.unit_id,
        skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
        target_coord = _end
    };

    private BattleDirectionalBeamPresentation Issue()
    {
        var preview = _world._runtime_proxy.PreviewBattleCommand(Command());
        _test.True(preview.allowed, "正式贯穿预览允许：" + string.Join(" / ", preview.LogLinesTyped));
        _test.True(_world._runtime_proxy.IssueBattleCommand(Command()).Ok, "正式贯穿执行成功。");
        var facts = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleDirectionalBeamPresentation>();
        _test.Eq(facts.Count, 1, "正式命令发布一次贯穿事实。");
        _test.True(Panel.IsPresentationPlaying, "世界地图自动进入贯穿动画。");
        return facts.Single();
    }

    private async Task CheckPlayback(string branch, BattleFacing facing, int level)
    {
        Prepare(branch, facing, level); await Render();
        var fact = Issue();
        _test.Eq(fact.AnimationProfileId, "azure_dragon", "预设进入事实。");
        _test.Eq(fact.AttackFacing, facing, "四向使用正式目标方向。");
        _test.Eq(_actor.GetCurrentAura(), 120, "扣除已确认120斗气。"); _test.Eq(_actor.GetCurrentAp(), 0, "扣除2AP。");
        _test.Eq(fact.Path.Count, level >= 8 ? 8 : level >= 6 ? 7 : level >= 3 ? 6 : 5, "等级射程与正式路径一致。");
        _test.Eq(_ally.GetCurrentHp(), 200, "友方不挡住射线也不受伤。");
        _test.Eq(fact.Contacts.Count, branch == "empty" ? 0 : 3, "沿线每个有效敌人一次接触。");
        if (branch != "empty")
        {
            _test.Eq(fact.Contacts[^1].Damage, new[] { 19, 21, 25, 27, 31, 33, 37, 39, 43, 45 }[level], "每级正式最大骰伤害与确认数据一致。");
            _test.Eq(string.Join(",", fact.Contacts.Select(c => c.Before.UnitId)), string.Join(",", _targets.Take(fact.Contacts.Count).Select(u => u.unit_id)), "实际伤害顺序从近到远，与插入顺序无关。");
            if (branch == "shield") _test.True(fact.Contacts[0].ShieldAbsorbed > 0 && fact.Contacts[0].Damage == 0, "真实护盾吸收。");
            if (branch == "immune") _test.True(fact.Contacts[0].Immune && fact.Contacts[1].Damage > 0, "免疫不阻断后方伤害。");
            if (branch == "kill") _test.True(!fact.Contacts[0].After.IsAlive && fact.Contacts[1].Damage > 0, "前方击倒不阻断后方伤害。");
            if (branch == "large_height") _test.Eq(fact.Contacts[0].PathIndex, 0, "大体型按首个覆盖格接触且仅结算一次。");
        }
        int[] hp = _targets.Select(u => u.GetCurrentHp()).ToArray(); int tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "动画期间暂停时间。");
        Vector2 position = Token(_actor).Position; var textures = new HashSet<Texture2D>();
        var camera = Board.GetViewport().CanvasTransform;
        bool releaseChecked = false;
        var phases = new HashSet<BattleActionPresentationStage>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 160; frame++)
        {
            var player = Board._controller.CurrentActionPlayer as BattleDirectionalBeamPresentationPlayer;
            if (player == null) break;
            phases.Add(player.Stage);
            if (Token(_actor).TokenBody()?.Texture is { } texture) textures.Add(texture);
            _test.Eq(Token(_actor).Position, position, "人物不移动地格。");
            if (player.Stage == BattleActionPresentationStage.Strike && !releaseChecked)
            {
                releaseChecked = true;
                var body = Token(_actor).TokenBody(); var art = (BattleUnitSpriteTexture)body.Texture;
                Vector2 socket = Token(_actor).Transform * (body.Transform * (art.BladeBasePoint.Lerp(art.BladeTipPoint, .78f) - art.GetSize() * .5f));
                _test.True(player.ReleasePoint.IsEqualApprox(socket), "苍龙从实际攻击帧刃口发出。");
            }
            for (int i = 0; i < fact.Contacts.Count; i++)
            {
                var c = fact.Contacts[i]; var token = Board.unit_layer.GetNodeOrNull<Node2D>(c.Before.UnitId.ToString());
                int expected = i < player.AppliedContactCount ? c.After.Hp : c.Before.Hp;
                _test.Eq(token.TokenHealthText().Text, $"{expected}/{c.Before.MaxHp}", "龙首接触时才投影对应目标生命。");
            }
            bool sequence = branch == "hit" && facing == BattleFacing.East
                && System.Environment.GetEnvironmentVariable("MAGIC_AZURE_DRAGON_CAPTURE_SEQUENCE") == "1";
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "hit" && frame is 12 or 26 or 35 or 43 or 52 or 62 or 72 or 86)
                await Capture($"{facing}_{frame:D3}");
            if (branch is "shield" or "immune" or "kill" or "barrier" or "large_height" && frame == 50) await Capture($"{branch}_{frame:D3}");
            Panel._Process(.02); await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, "完成播放与最终投影。");
        _test.True(textures.Count >= 5, "真实四向攻击动作帧。");
        _test.True(phases.Contains(BattleActionPresentationStage.Strike) && phases.Contains(BattleActionPresentationStage.Recovery), "包含贯穿和收势阶段。");
        _test.Eq(_state.timeline.current_tu, tu, "展示不推进战斗TU。");
        _test.Eq(Board.GetViewport().CanvasTransform, camera, "冲击后恢复相机。");
        _test.Eq(Token(_actor).GetMeta("facing").AsInt32(), (int)fact.SourceAfter.Facing, "恢复正式面向，包括锁向分支。");
        _test.True(hp.SequenceEqual(_targets.Select(u => u.GetCurrentHp())), "展示不再次扣血。");
        _test.False(Board.unit_layer.GetChildren().Any(n => n.Name.ToString().StartsWith("DirectionalBeam")), "特效/飘字/音源已释放。");
    }

    private async Task CheckBarrier()
    {
        Prepare("barrier", BattleFacing.East, 9); await Render();
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "已有屏障由正式视线预检拒绝。");
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.Eq(_actor.GetCurrentAura(), 240, "屏障预检拒绝不扣费。");
        _test.False(Panel.IsPresentationPlaying, "拒绝不播放穿墙动画。");
        await _wait.FramesAsync(2);

        // A committed clip is a separate owner-level fixture, not a legal cast through a known wall.
        var runtime = Runtime.GetBattleRuntime(); var skill = runtime.GetSkillDefinitionTyped(SkillId);
        var effects = runtime.CollectGroundUnitEffectDefinitionsTyped(skill, null, _actor);
        var raw = Enumerable.Range(1, 8).Select(i => _actor.GetAnchorCoord() + Vector2I.Right * i).ToArray();
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch, () =>
        {
            using var capture = BattleGroundImpactPresentationCapture.Begin(_state, _actor, skill, new[] { _end }, batch);
            var clipped = runtime._layered_barrier_service.ResolveGroundEffectBarrierClipResult(_actor, skill, effects,
                Array.Empty<CombatEffectDefinition>(), raw, batch);
            var clip = BattleGroundEffectClipRules.BuildGroundEffectBarrierClipContext(effects, Array.Empty<CombatEffectDefinition>(), raw, clipped);
            capture.Released(new[] { _end }, clip);
            runtime.ApplyGroundUnitEffectsResultTyped(_actor, skill, null, effects, clip.UnitEffectCoords, batch, new[] { _end },
                clip.VisibleEffectCoords, capture);
        });
        var fact = batch.Presentations<BattleDirectionalBeamPresentation>().Single();
        _test.Eq(fact.Contacts.Count, 1, "提交后的屏障裁剪只留下前方目标。");
        _test.True(fact.BarrierContacts.Count > 0 && fact.AllowedCells.Count < fact.Path.Count, "冻结真实交界点与有效格。");
        _test.True(_targets.Skip(1).All(u => u.GetCurrentHp() == 200), "屏障后方没有伤害。");
        _test.True(fact.BarrierInteractions.Count > 0
            && fact.BarrierInteractions.All(contact => batch.ActionPresentations.Any(action => ReferenceEquals(action, contact))),
            "原始事件批保留攻击已嵌入的屏障接触引用，交由正式投影去重。");
        var delta = BattlePresentationDeltaFactory.Create(batch);
        _test.Eq(delta.ActionPresentations.Count, 1, "正式投影只排入一次贯穿动作，屏障接触随动作播放。");
        _test.True(delta.ActionPresentations.Any(action => ReferenceEquals(action, fact))
            && !delta.ActionPresentations.OfType<BattleBarrierPresentation>().Any(),
            "正式队列保留原始贯穿事实并移除已嵌入的独立屏障接触。");
        _test.True(Panel.PlayPresentation(delta.ActionPresentations), "提交后的屏障事实通过正式面板播放。");
        var player = (BattleDirectionalBeamPresentationPlayer)Board._controller.CurrentActionPlayer;
        var barrier = fact.BarrierContacts.OrderBy(c => c.ContactCoord.DistanceSquaredTo(_actor.GetAnchorCoord())).First();
        Vector2 displacement = Board._controller.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
            - Board._controller.PresentationGroundPosition(fact.SourceBefore.Anchor, fact.SourceBefore.Height);
        _test.True((player.EndPoint - player.ReleasePoint).IsEqualApprox(displacement),
            "龙首停在冻结的屏障交界点。");
        const double stepSeconds = .02;
        int maximumFrames = (int)Math.Ceiling((player.DurationSeconds + .1) / stepSeconds);
        int frame = 0;
        for (; Board._controller.IsPresentationPlaying && frame < maximumFrames; frame++)
        {
            if (frame == 50) await Capture("barrier_050");
            Panel._Process(stepSeconds); await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Board._controller.IsPresentationPlaying, $"屏障分支完成。duration={player.DurationSeconds:F3}; elapsed={frame * stepSeconds:F3}; "
            + $"initial={player.GetType().Name}; current={Board._controller.CurrentActionPlayer?.GetType().Name}; stage={Board._controller.CurrentActionStage}");
        _test.False(Board.unit_layer.GetChildren().Any(n => n.Name.ToString().StartsWith("DirectionalBeam")), "屏障分支释放资源。");
    }

    private async Task CheckCancellation(bool afterContact)
    {
        Prepare("hit", BattleFacing.South, 9); await Render(); var fact = Issue();
        if (afterContact) for (int i = 0; i < 100 && !Board._controller.PresentationImpactApplied; i++) Panel._Process(.02);
        Panel.CancelPresentationPlayback(); await _wait.FramesAsync(2);
        foreach (var c in fact.Contacts)
            _test.Eq(Board.unit_layer.GetNode<Node2D>(c.Before.UnitId.ToString()).TokenHealthText().Text, $"{c.After.Hp}/{c.After.MaxHp}", "取消仍同步正式最终状态。");
        _test.False(Board.unit_layer.GetChildren().Any(n => n.Name.ToString().StartsWith("DirectionalBeam")), "取消释放临时资源。");
    }

    private async Task CheckRejected()
    {
        Prepare("hit", BattleFacing.East, 9); _actor.SetCurrentAura(119); await Render();
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "不足120斗气不能释放。");
        // The facade acknowledges command routing; rejection is observed in state and presentation.
        _world._runtime_proxy.IssueBattleCommand(Command());
        _test.Eq(_actor.GetCurrentAura(), 119, "拒绝保留资源。"); _test.False(Panel.IsPresentationPlaying, "拒绝无动画。");
        _actor.SetCurrentAura(240); _end += Vector2I.Down;
        _test.False(_world._runtime_proxy.PreviewBattleCommand(Command()).allowed, "斜向终点拒绝。");
    }

    private void CheckPreview()
    {
        var profiles = BattleAnimationProfiles.Production;
        _test.Eq(profiles.Resolve("azure_dragon", BattleAnimationTemplateKind.DirectionalBeam).Template,
            BattleAnimationTemplateKind.DirectionalBeam, "苍龙预设通过严格解析。");
        foreach (var result in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle })
        {
            var sample = BattleAnimationPreviewSample.Create(new(BattleAnimationPreviewKind.AzureDragon, result,
                "battle.unit.player.warrior", BattleFacing.North, 8, 1, 3));
            _test.True(sample.Action is BattleDirectionalBeamPresentation, "制作工具共用正式贯穿播放器。");
            using var playback = new BattleAnimationPreviewPlayback(Board);
            playback.Load(sample, profiles, true); playback.Seek(.35); playback.Seek(.12); playback.Seek(playback.Duration);
            _test.True(playback.Finished, "预览回拖、定位与结束正常。");
            _test.False(Board.unit_layer.GetChildren().Any(n => n.Name.ToString().StartsWith("DirectionalBeam")), "预览清理临时节点。");
        }
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_AZURE_DRAGON_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        Vector2I expected = System.Environment.GetEnvironmentVariable("MAGIC_AZURE_DRAGON_4K") == "1" ? new(3840, 2160) : new(1280, 720);
        _test.Eq(image.GetSize(), expected, "原生输出图像尺寸符合验收要求。");
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生苍龙动画。");
    }
}
