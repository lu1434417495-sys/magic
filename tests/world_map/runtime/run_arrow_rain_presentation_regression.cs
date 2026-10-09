using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled native integration: production command -> delta -> panel -> arrow-rain player.
// Optional captures use the production renderer; this is not a production-main application E2E.
public partial class run_arrow_rain_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "archer_arrow_rain";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _target;
    private List<BattleUnitState> _units;
    private Vector2I _aim;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleArrowRainPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleArrowRainPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_arrow_rain_presentation/{Guid.NewGuid():N}";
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
            await _wait.FramesAsync(4);

            if (System.Environment.GetEnvironmentVariable("MAGIC_ARROW_RAIN_SAMPLE_ONLY") == "1")
            {
                await TestPlayback("hit", BattleFacing.East, fullCoverage: false, height: 4);
                await TestPlayback("full", BattleFacing.East, fullCoverage: true, height: 6);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("MAGIC_ARROW_RAIN_BRANCHES_ONLY") == "1")
            {
                foreach (string branch in new[] { "miss", "critical", "shield", "kill", "barrier" })
                    await TestPlayback(branch, BattleFacing.East, fullCoverage: branch == "barrier", height: 6);
                return;
            }

            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                await TestPlayback("hit", facing, fullCoverage: false, height: facing == BattleFacing.North ? 7 : 4);
            foreach (string branch in new[] { "full", "miss", "critical", "shield", "kill", "barrier" })
                await TestPlayback(branch, BattleFacing.East, fullCoverage: branch == "full" || branch == "barrier", height: 6);
            await TestLargeFrameContactOnce();
            await TestCancellation(afterContact: false);
            await TestCancellation(afterContact: true);
            TestPreviewSamples();
        }
        catch (Exception exception) { _test.Fail($"Arrow rain presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理独享测试存档。");
            RequestTestExit(_test.Finish("Arrow rain presentation regression"));
        }
    }

    private void Prepare(string branch, BattleFacing facing, bool fullCoverage, int height)
    {
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _aim = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        Vector2I direction = BattleFacingRules.Direction(facing);
        _actor = Unit("arrow_rain_actor", "player", _aim - direction * 3,
            "battle.unit.player.archer", 100);
        _actor.display_name = fullCoverage ? "箭雨·完整范围" : "箭雨·四格分布";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(-direction, BattleFacing.West));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, fullCoverage ? 6 : 1);
        _actor.attribute_snapshot.SetValue("stamina_max", 200);
        _actor.attribute_snapshot.SetValue("agility", 16);
        _actor.attribute_snapshot.SetValue("perception", 16);
        _actor.attribute_snapshot.SetValue("proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 20);
        _actor.UnlockCombatResource("stamina"); _actor.SetCurrentStamina(200);
        _actor.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "arrow_rain_capture_bow",
            weapon_profile_type_id = "shortbow", weapon_family = "bow",
            weapon_range_type = "ranged", weapon_attack_range = 8,
            weapon_current_grip = "two_handed", weapon_uses_two_hands = true,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
            weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
            weapon_physical_damage_tag = "physical_pierce",
        });
        // The center barrier lies between the west-side archer and east-side cells.
        // Keep the branch target north of the center to exercise a genuinely visible side cell.
        Vector2I targetCoord = branch == "barrier" ? _aim + Vector2I.Up : _aim;
        _target = Unit("arrow_rain_target", "enemy", targetCoord,
            "battle.unit.player.shield_warrior", branch == "kill" ? 1 : 100);
        _units = new() { _actor, _target,
            Unit("arrow_rain_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.warrior", 100) };
        if (fullCoverage)
        {
            _units.Add(Unit("arrow_rain_corner", "enemy", _aim + Vector2I.One,
                "battle.unit.player.warrior", 100));
            _units.Add(Unit("arrow_rain_opposite", "enemy", _aim - Vector2I.One,
                "battle.unit.player.archer", 100));
        }
        foreach (Vector2I coord in Enumerable.Range(-1, 3)
            .SelectMany(y => Enumerable.Range(-1, 3).Select(x => _aim + new Vector2I(x, y))))
            _state.GetCell(coord).SetBaseHeight(coord == targetCoord ? height : 4 + Math.Abs(coord.X - _aim.X));
        if (branch == "shield") _target.ReplaceShieldStateTyped(100, 100, 100,
            "arrow_rain_capture_shield", _target.unit_id, "test");
        if (branch == "barrier") AddBarrier(_aim);
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, new[] { _actor }, _units.Where(unit => unit != _actor).ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        BattleDamageResolver damage = branch switch
        {
            "miss" => new FixedMissOneDamageResolver(),
            "critical" => new FixedCriticalOneDamageResolver(),
            _ => new FixedHitMaxDamageResolver(),
        };
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), damage);
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), branch switch
        {
            "miss" => new FixedMissResolver(),
            "critical" => new FixedCriticalHitResolver(),
            _ => new FixedHitResolver(),
        });
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        BattlePresentationTestFraming.Fit(Board, _units.Where(unit => unit.unit_id != "arrow_rain_sentinel")
            .Select(unit => (Token(unit.unit_id), Vector2.Zero)).ToArray());
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command(bool fullCoverage)
    {
        BattleCommand command = new()
        {
            CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id,
            skill_id = SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
            skill_variant_id = fullCoverage ? "arrow_rain_full" : "arrow_rain_tl",
            target_coord = _aim,
        };
        command.AddTargetCoord(_aim);
        return command;
    }

    private BattleGroundImpactPresentation Issue(bool fullCoverage)
    {
        BattleCommand command = Command(fullCoverage);
        BattlePreview preview = _world._runtime_proxy.PreviewBattleCommand(command);
        _test.True(preview.allowed, "正式命令预览允许箭雨：" + string.Join(" | ", preview.log_lines));
        RuntimeCommandResult result = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(result.Ok && Panel.IsPresentationPlaying, "正式箭雨命令进入公共动作队列。");
        var facts = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleGroundImpactPresentation>();
        _test.Eq(facts.Count, 1, "一次箭雨只发布一份范围事实。");
        return facts.Single();
    }

    private async Task TestPlayback(string branch, BattleFacing facing, bool fullCoverage, int height)
    {
        Prepare(branch, facing, fullCoverage, height); await Render();
        var beforeHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
        BattleGroundImpactPresentation fact = Issue(fullCoverage);
        BattleArrowRainPresentationPlayer player = Player;
        _test.True(player != null, "ArrowRain 样式选择专用播放器。");
        if (player == null) throw new InvalidOperationException("Arrow rain player was not created.");
        _test.Eq(player.CastFacing, facing, "拉弓动作朝向真实落点。");
        _test.True(player.UsesAttackPoses, "弓箭手使用真实拉弓攻击姿势。");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "程序箭束逐格消费正式允许格，不补画被裁剪格。");
        _test.Eq(fact.RawCells.Count, fullCoverage ? 9 : 4, "低级四格与高级九格范围保持正式语义。");
        _test.True(fact.AllowedCells.Any(cell => cell.Coord == _target.GetAnchorCoord() && cell.Height == height),
            "箭落点使用正式棋盘高差。");
        BattleGroundImpactTarget targetFact = fact.Targets.SingleOrDefault(target => target.TargetBefore.UnitId == _target.unit_id);
        if (branch == "barrier")
        {
            _test.False(fact.AllowedCells.Any(cell => cell.Coord == _aim), "屏障格不生成落箭节点。");
            _test.True(fact.BlockedCells.Any(cell => cell.Coord == _aim), "事实保留实际屏障裁剪。");
        }
        else
        {
            _test.True(targetFact != null && targetFact.HasAttackRoll, "目标保留真实武器攻击检定。");
            _test.Eq(targetFact?.Hit ?? false, branch != "miss", branch + " 命中事实正确。");
            _test.Eq(targetFact?.Critical ?? false, branch == "critical", branch + " 暴击事实正确。");
            if (branch == "shield") _test.True(targetFact.ShieldAbsorbed > 0 && targetFact.Damage == 0,
                "护盾分支显示实际吸收而非生命伤害。");
            if (branch == "kill") _test.False(targetFact.TargetAtImpact.IsAlive, "致死分支保留实际死亡。");
        }
        var settledHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
        int stamina = _actor.GetCurrentStamina(), ap = _actor.GetCurrentAp(), tu = _state.timeline.current_tu;
        _test.False(_world._runtime_proxy.Advance(10), "动画期间暂停战斗时间。");
        bool sawImpact = false;
        bool captureSequence = branch == "hit" || branch == "full" && facing == BattleFacing.East;
        string stem = $"{branch}_{facing}_{(fullCoverage ? "full9" : "low4")}";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            bool impact = player.ImpactApplied;
            AssertHealth(fact, impact, beforeHp);
            if (impact)
            {
                sawImpact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "同一接触点应用全部真实单位结果且不重复计数。");
            }
            if (captureSequence) await SaveCapture($"{stem}_sequence_{frame:D3}");
            else if (frame is 0 or 18 or 36 or 54 or 68 or 82) await SaveCapture($"{stem}_{frame:D3}");
            Panel._Process(1.0 / 60.0); await _wait.NextFrameAsync();
        }
        _test.False(Panel.IsPresentationPlaying, "箭雨完成并释放动作门控。");
        _test.True(sawImpact, "箭雨到达统一接触点。");
        foreach (BattleUnitState unit in _units) _test.Eq(unit.GetCurrentHp(), settledHp[unit.unit_id],
            "播放不重复结算伤害：" + unit.unit_id);
        _test.Eq(_actor.GetCurrentStamina(), stamina, "播放不重复扣体力。");
        _test.Eq(_actor.GetCurrentAp(), ap, "播放不重复扣 AP。");
        _test.Eq(_state.timeline.current_tu, tu, "播放不推进 TU。");
        _test.Eq(TemporaryEffects(Board), 0, "完成后清理全部箭雨临时节点、飘字和音源。");
        _test.Eq(Token(_actor.unit_id).GetMeta("facing").AsInt32(),
            (int)fact.SourceAfter.Facing, "完成后恢复正式防御朝向。");
        if (Token(_actor.unit_id)?.TokenBody() is { Texture: BattleUnitSpriteTexture art } body)
            _test.True((body.Position + (art.GroundAnchor - art.GetSize() * .5f) * body.Scale)
                .IsEqualApprox(Board._controller.PresentationGroundBias), "完成后恢复正式脚锚。");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
            _test.Eq(Token(unit.unit_id)?.Modulate ?? Colors.White, Colors.White, "完成后恢复单位显示。");
        await SaveCapture(stem + "_finished");
        ConsoleProcessOutput.WriteStandard($"Arrow rain {stem}: {fact.AllowedCells.Count} cells / {fact.Targets.Count} targets");
    }

    private async Task TestLargeFrameContactOnce()
    {
        Prepare("hit", BattleFacing.South, fullCoverage: true, height: 6); await Render();
        BattleGroundImpactPresentation fact = Issue(fullCoverage: true);
        BattleArrowRainPresentationPlayer player = Player;
        var settledHp = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetCurrentHp());
        for (int frame = 0; !player.ImpactApplied && frame < 120; frame++)
            Panel._Process(player.DurationSeconds + 1.0);
        _test.True(player.ImpactApplied, "大帧跨越仍执行接触事件。");
        _test.Eq(player.AppliedUnitCount, fact.Targets.Count, "大帧跨越接触不会重复应用单位结果。");
        for (int frame = 0; player.IsPlaying && frame < 120; frame++)
            Panel._Process(player.DurationSeconds + 1.0);
        _test.Eq(player.AppliedUnitCount, fact.Targets.Count, "后续大帧不会重复接触计数。");
        foreach (BattleUnitState unit in _units) _test.Eq(unit.GetCurrentHp(), settledHp[unit.unit_id],
            "大帧播放不二次伤害。");
    }

    private async Task TestCancellation(bool afterContact)
    {
        Prepare("hit", BattleFacing.West, fullCoverage: true, height: 7); await Render();
        BattleGroundImpactPresentation fact = Issue(fullCoverage: true);
        BattleArrowRainPresentationPlayer player = Player;
        if (afterContact)
            for (int frame = 0; !player.ImpactApplied && frame < 120; frame++) Panel._Process(1.0 / 60.0);
        else Panel._Process(Math.Max(0.01, player.ContactTime * 0.35));
        Panel.CancelPresentationPlayback();
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationPlaying, "取消释放箭雨动作门控。");
        _test.Eq(TemporaryEffects(Board), 0, "取消清理全部箭雨临时资源。");
        foreach (BattleActionUnitSnapshot unit in fact.UnitsAtImpact)
        {
            Node2D token = Token(unit.UnitId);
            if (!unit.IsAlive && token == null) continue;
            _test.Eq(token?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text,
                $"{unit.Hp}/{unit.MaxHp}", "取消重投影真实最终生命。");
            _test.Eq(token?.Modulate ?? Colors.White, Colors.White, "取消恢复单位透明度。");
        }
    }

    private void TestPreviewSamples()
    {
        BattleGroundImpactPresentation low = BattleAnimationPreviewSample.Create(new(
            BattleAnimationPreviewKind.ArrowRain, BattleAnimationPreviewResult.Miss,
            "battle.unit.player.archer", BattleFacing.North, 4, 5, 4)).Action as BattleGroundImpactPresentation;
        BattleGroundImpactPresentation full = BattleAnimationPreviewSample.Create(new(
            BattleAnimationPreviewKind.ArrowRain, BattleAnimationPreviewResult.Critical,
            "battle.unit.player.archer", BattleFacing.South, 4, 6, 9, FullCoverage: true)).Action as BattleGroundImpactPresentation;
        _test.True(low is { Style: BattleGroundPresentationStyle.ArrowRain, SkillLevel: 1 },
            "制作工具的低级样例复用箭雨事实。");
        _test.Eq(low?.AllowedCells.Count ?? 0, 4, "低级预览显示四格分布。");
        _test.True(low?.Targets.All(target => target.HasAttackRoll && !target.Hit && !target.Critical) == true,
            "落空预览不虚构命中或暴击。");
        _test.True(full is { Style: BattleGroundPresentationStyle.ArrowRain, SkillLevel: 6 },
            "制作工具的高级样例复用完整范围事实。");
        _test.Eq(full?.AllowedCells.Count ?? 0, 9, "高级预览显示正式九格完整范围。");
        _test.True(full?.Targets.All(target => target.HasAttackRoll && target.Hit && target.Critical) == true,
            "暴击预览明确标记攻击检定、命中与暴击。");
    }

    private void AssertHealth(BattleGroundImpactPresentation fact, bool impact,
        IReadOnlyDictionary<StringName, int> beforeHp)
    {
        var expected = new Dictionary<StringName, int>(beforeHp);
        if (impact)
            foreach (BattleActionUnitSnapshot unit in fact.UnitsAtImpact)
                expected[unit.UnitId] = unit.Hp;
        foreach (BattleUnitState unit in _units)
        {
            Node2D token = Token(unit.unit_id);
            BattleActionUnitSnapshot impactState = fact.UnitsAtImpact
                .FirstOrDefault(snapshot => snapshot.UnitId == unit.unit_id);
            if (impact && impactState is { IsAlive: false } && token == null) continue;
            BattleActionUnitSnapshot before = fact.UnitsBefore
                .FirstOrDefault(snapshot => snapshot.UnitId == unit.unit_id);
            int maxHp = before?.MaxHp ?? beforeHp[unit.unit_id];
            _test.Eq(token?.GetNodeOrNull<Label>("HealthBarRoot/HealthBarTextLabel")?.Text,
                $"{expected[unit.unit_id]}/{maxHp}",
                "血条只在统一箭雨接触点更新：" + unit.unit_id);
        }
    }

    private void AddBarrier(Vector2I coord)
    {
        var barrier = new BattleBarrierInstanceState
        {
            BarrierInstanceId = "arrow_rain_native_barrier", ProfileId = "arrow_rain_native_barrier",
            DisplayName = "箭雨屏障", SourceUnitId = "other", AnchorCoord = coord,
            RadiusCells = 0, AreaPattern = "diamond", RemainingTu = 100,
            CatchAllProjectedEffects = true,
        };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active", DisplayName = "屏障" } });
        _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
    }

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());

    private static BattleUnitState Unit(string id, string faction, Vector2I coord, StringName sprite, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, hp);
        unit.display_name = id; unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        return unit;
    }

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("ArrowRain", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task SaveCapture(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_ARROW_RAIN_CAPTURE_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok,
            "保存原生箭雨画面。");
    }
}
