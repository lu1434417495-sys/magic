using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Controlled native fixture: production cast/attack commands and the authoritative
// barrier service feed the real world/panel/board path. No visual counts are invented.
public partial class run_prismatic_sphere_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private E2eWait _wait;
    private WorldMapSystem _world;
    private GameSession _session;
    private BattleState _state;
    private BattleUnitState _mage, _enemy, _ally;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleBarrierService Service => Runtime.GetBattleRuntime()._layered_barrier_service;
    private BattleBarrierVisual Visual => Board._controller.BarrierVisuals.FirstOrDefault();
    private IReadOnlyDictionary<StringName, SkillDefinition> Skills => GameSessionTestFactory.GetProcessSnapshot().Skills;
    private BattleBarrierInstanceState Barrier => _state.TryGetLayeredBarrierField(_state.LayeredBarrierStore.SortedKeys()[0], out var value) ? value : null;

    public override void _Initialize() => RunAfterProcessStartup(Run);
    private async void Run()
    {
        try
        {
            _wait = new(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator").CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_prismatic_visual/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session); _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "独立测试存档。");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world); await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(anchor => anchor.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "战斗生成");
            _world.SetProcess(false); Runtime.CommandConfirmBattleStartTyped(); _state = Runtime.GetBattleState();
            bool high = System.Environment.GetEnvironmentVariable("MAGIC_PRISMATIC_4K") == "1";
            new DisplaySettingsService().ApplySettings(new(high ? new(3840, 2160) : new(1920, 1080), false), Root);
            await _wait.FramesAsync(3);
            Prepare(); await Render();
            await Cast();
            await CheckNativeBlockedAttack("mage_chain_lightning");
            await CheckNativeBlockedAttack("mage_fireball");
            await CheckAllLayers();
            _test.Eq(Board._controller.BarrierVisuals.Count, 0, "全破后没有有阻挡含义的亮壳。");
            await Capture("layers_0");
            await CheckExpiryAndCancellation();
            await CheckCrossings();
            CheckDetachedSnapshot();
            await CheckReadability();
        }
        catch (Exception exception) { _test.Fail($"Prismatic native presentation: {exception}"); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed) _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "清理测试存档。");
            RequestTestExit(_test.Finish("Prismatic sphere presentation regression"));
        }
    }

    private void Prepare()
    {
        foreach (var cell in _state.Cells())
        {
            cell.SetBaseHeight(3); cell.SetHeightOffset(0); cell.SetTerrain("land"); cell.SetPassable(true);
            cell.ClearOccupant(); cell.prop_ids.Clear(); cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        var center = new Vector2I(_state.map_size.X / 2, _state.map_size.Y / 2);
        _mage = Unit("prism_mage", "虹光法师", "player", center, "battle.unit.player.mage");
        _enemy = Unit("prism_enemy", "来袭法师", "enemy", center + new Vector2I(3, 0), "battle.unit.player.mage");
        _ally = Unit("prism_ally", "球内友军", "player", center + Vector2I.Down, "battle.unit.player.warrior");
        _mage.SetFacing(BattleFacing.East); _enemy.SetFacing(BattleFacing.West);
        var sentinel = Unit("prism_sentinel", "远处敌人", "enemy", Vector2I.Zero, "battle.unit.player.archer");
        BattleTestFixture.InstallUnits(_state, new[] { _mage, _ally }, new[] { _enemy, sentinel });
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), new FixedHitResolver());
        Activate(_mage);
    }

    private BattleUnitState Unit(string id, string name, string faction, Vector2I coord, string sprite)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, coord, 4, 1000);
        unit.display_name = name; unit.battle_sprite_asset_id = sprite; unit.control_mode = "manual";
        unit.attribute_snapshot.SetValue("action_points", 4); unit.attribute_snapshot.SetValue("mp_max", 5000);
        unit.attribute_snapshot.SetValue("stamina_max", 5000); unit.attribute_snapshot.SetValue("intelligence", 20);
        // Crossing scenarios explicitly grant ten MP; reconciliation honors capacity.
        unit.attribute_snapshot.SetValue(AttributeContentRules.MovePointCapacityBonus, 8);
        unit.UnlockCombatResource("mp"); unit.UnlockCombatResource("stamina");
        unit.SetCurrentMp(5000); unit.SetCurrentStamina(5000);
        StringName[] known = { "mage_prismatic_sphere", "mage_arcane_missile", "mage_chain_lightning", "mage_fireball" };
        unit.SetKnownActiveSkillIds(known);
        foreach (var skill in known) unit.SetKnownSkillLevelTyped(skill, 7);
        return unit;
    }

    private void Activate(BattleUnitState unit)
    {
        unit.ResetTurnStateForTurnStartTyped(); unit.SetCurrentAp(4);
        unit.SetCurrentMp(5000); unit.SetCurrentStamina(5000);
        foreach (var skill in unit.GetKnownActiveSkillIdsTyped()) unit.SetCooldownTyped(skill, 0);
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = unit.unit_id; _state.timeline.frozen = false;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(unit.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task Render()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "棋盘显示");
        await _wait.FramesAsync(3);
        var anchor = _state.LayeredBarrierStore.Count > 0 ? Barrier.AnchorCoord : _mage.GetAnchorCoord();
        Vector2 center = Board._controller.PresentationGroundPosition(anchor, 3);
        float tile = Board._controller.PresentationTileWidth;
        Board.MinimumCameraZoom = .45f;
        Board.FrameViewportBounds(new Rect2(center - new Vector2(tile * 3.2f, tile * 3.7f), new Vector2(tile * 6.4f, tile * 5.8f)));
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private BattleCommand Command(BattleUnitState source, string skill)
    {
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = source.unit_id,
            skill_id = skill, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill),
            target_coord = _mage.GetAnchorCoord(), target_unit_id = skill == "mage_fireball" ? "" : _mage.unit_id };
        if (skill != "mage_fireball") command.AddTargetUnitId(_mage.unit_id);
        return command;
    }

    private void Issue(BattleCommand command)
    {
        var preview = _world._runtime_proxy.PreviewBattleCommand(command);
        _test.True(preview.allowed, $"命令合法：{command.CommandKind} {command.unit_id} → {command.target_coord}；{string.Join(" | ", preview.LogLinesTyped)}");
        var result = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(result.Ok, "真实技能命令成功。");
        _test.True(Panel.IsPresentationPlaying, $"自动进入正式公共播放队列：{command.CommandKind} {command.unit_id} → {command.target_coord}；"
            + $"facts={string.Join(",", Runtime.GetLastCommandBattlePresentationDelta().ActionPresentations.Select(fact => fact.GetType().Name))}");
    }

    private async Task Cast()
    {
        Activate(_mage); Issue(Command(_mage, "mage_prismatic_sphere"));
        _test.Eq(Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleBarrierPresentation>()
            .Count(fact => fact.Kind == BattleBarrierPresentationKind.Created), 1, "一次真实建立事实。");
        await Finish("cast", true);
        _test.Eq(Visual.RemainingLayers, 7, "完整七层常驻。");
        _test.Eq(Visual.Snapshot.Cells.Count, 25, "正式正方形屏障覆盖完整 5×5 格。");
        var cells = Visual.Snapshot.Cells.Select(cell => cell.Coord).ToHashSet();
        foreach (var corner in new[] { new Vector2I(-2, -2), new Vector2I(-2, 2), new Vector2I(2, -2), new Vector2I(2, 2) })
            _test.True(cells.Contains(Visual.Snapshot.Anchor + corner), "画面包括正方形四角，不沿用旧菱形边界。");
    }

    private async Task Finish(string label, bool capture = false)
    {
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 180; frame++)
        {
            Panel._Process(.025);
            if (capture && frame % 3 == 0) await Capture($"motion_{label}_{frame:D3}");
            if (capture && frame is 6 or 18 or 30) await Capture($"{label}_{frame:D2}");
            await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.False(Panel.IsPresentationBusy, $"{label} 结束后同步完整棋盘并解除门控。");
    }

    private async Task CheckNativeBlockedAttack(string skill)
    {
        Activate(_enemy); await Render();
        int hp = _mage.GetCurrentHp();
        Issue(Command(_enemy, skill));
        var delta = Runtime.GetLastCommandBattlePresentationDelta();
        var embedded = delta.ActionPresentations.SelectMany(action => action.BarrierInteractions).ToArray();
        _test.True(embedded.Length > 0, $"{skill} 真实攻击携带屏障交互子事实：{string.Join(",", delta.ActionPresentations.Select(action => action.GetType().Name))}。");
        _test.False(delta.ActionPresentations.OfType<BattleBarrierPresentation>().Any(), $"{skill} 嵌入攻击的接触不重复排队。");
        bool contactSeen = false;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 180; frame++)
        {
            Panel._Process(.025);
            if (Visual?.ContactCount > 0) contactSeen = true;
            if (frame % 4 == 0) await Capture($"motion_{skill}_{frame:D3}");
            await _wait.NextFrameAsync();
        }
        await _wait.FramesAsync(2);
        _test.True(contactSeen, "来袭动作接触时实际驱动膜面反馈。");
        _test.Eq(_mage.GetCurrentHp(), hp, "被拦截的本次攻击没有穿过屏障。");
        _test.Eq(Visual.RemainingLayers, 7, "普通阻挡不减少晶片。");
    }

    private async Task CheckAllLayers()
    {
        for (int remaining = 7; remaining >= 1; remaining--)
        {
            var barrier = Barrier;
            var layer = barrier.Layers.First(layer => !layer.Broken);
            _test.Eq(Visual.RemainingLayers, remaining, $"{remaining} 层状态存在。");
            _test.Eq(Visual.OuterLayerId, layer.LayerId, "最外层颜色由运行事实决定。");
            _test.Eq(Visual.Snapshot.Layers.Count(layer => layer.Broken), 7 - remaining, "已破层保留对应暗槽。");
            for (int frame = 0; frame < 12; frame++) { Panel._Process(.025); await _wait.NextFrameAsync(); }
            await Capture($"layers_{remaining}");
            if (remaining == 7)
            {
                using var wrong = new BattleEventBatch();
                var result = Service.ResolveSkillBarrierInteractionResult(_enemy, _mage, Skills["mage_dispel_magic"],
                    Skills["mage_dispel_magic"].CombatProfile.EffectDefinitions, wrong);
                _test.True(result.Blocked && !result.WouldBreakLayer, "错误顺序不能破内层。");
                _test.True(Panel.PlayPresentation(BattlePresentationDeltaFactory.Create(wrong).ActionPresentations), "错误破解仅播放拦截。");
                await Finish("wrong-order");
                _test.Eq(Visual.RemainingLayers, 7, "错误破解保留七枚亮晶片。");
            }
            using var batch = new BattleEventBatch();
            var skill = Skills[layer.BreakerSkillIds[0]];
            var interaction = Service.ResolveSkillBarrierInteractionResult(_enemy, _mage, skill, skill.CombatProfile.EffectDefinitions, batch);
            _test.True(interaction.Blocked && interaction.WouldBreakLayer, "正式屏障服务执行唯一合法外层破解。");
            _test.Eq(interaction.Contact.Before.ActiveLayerCount, remaining, "破层事实冻结旧层数。");
            _test.Eq(interaction.Contact.After.ActiveLayerCount, remaining - 1, "破层事实冻结新层数。");
            _test.True(Panel.PlayPresentation(BattlePresentationDeltaFactory.Create(batch).ActionPresentations), "真实破层进入棋盘队列。");
            _test.Eq(Visual.RemainingLayers, remaining, "接触开始保留旧层，随后剥落。");
            await Finish($"break-{remaining}", true);
        }
    }

    private async Task CheckExpiryAndCancellation()
    {
        await Render(); await Cast();
        using (var batch = new BattleEventBatch())
        {
            Service.AdvanceBarrierDurations(1000, batch);
            _test.True(Panel.PlayPresentation(BattlePresentationDeltaFactory.Create(batch).ActionPresentations), "到期事实播放淡出。");
            await Finish("expiry", true);
            _test.Eq(Board._controller.BarrierVisuals.Count, 0, "到期释放所有壳体和晶片。");
        }
        Activate(_mage); await Render(); Issue(Command(_mage, "mage_prismatic_sphere"));
        Panel._Process(.025); Panel.CancelPresentationPlayback(); await _wait.FramesAsync(3);
        _test.False(Panel.IsPresentationBusy, "取消建立也同步最终棋盘。");
        _test.Eq(Visual.RemainingLayers, 7, "取消动画不撤销已提交的屏障。");
        _test.Eq(Visual.Reveal, 1f, "取消后完整显示已提交场。");
    }

    private void CheckDetachedSnapshot()
    {
        var builder = new BattleBoardSnapshotBuilder();
        var before = builder.Build(_state);
        var barrier = Barrier;
        barrier.Layers[0].Broken = true; _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        _test.Eq(before.Barriers.Single().ActiveLayerCount, 7, "快照不借用可变层状态。");
        var updated = before.ApplyUnitUpdate(builder.BuildUnitUpdate(_state, new[] { _mage.unit_id }));
        _test.Eq(updated.Barriers.Single().ActiveLayerCount, 6, "增量单位刷新同样带上完整屏障状态。");
    }

    private async Task CheckCrossings()
    {
        Vector2I center = Barrier.AnchorCoord;
        Activate(_mage); _mage.SetCurrentMovePoints(10); await Render();
        int hp = _mage.GetCurrentHp();
        Issue(new BattleCommand { CommandKind = BattleCommandKind.Move, unit_id = _mage.unit_id,
            target_coord = center + new Vector2I(-3, 0) });
        var movement = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleMovementPresentation>().Single();
        _test.Eq(movement.BarrierInteractions.Count, 1, "创建者跨界事实嵌入正式逐格移动。");
        _test.Eq(movement.BarrierInteractions[0].Kind, BattleBarrierPresentationKind.CreatorPassage, "创建者只播放让位。");
        await Finish("creator-passage", true);
        _test.Eq(_mage.GetCurrentHp(), hp, "创建者通行不虚构伤害。");
        _test.Eq(Visual.Snapshot.Anchor, center, "法球仍固定于原始锚点。");

        var barrier = Barrier;
        var layers = barrier.GetLayersTyped();
        foreach (var layer in layers)
        { layer.HasSaveRollOverride = true; layer.SaveRollOverride = layer.LayerId == (StringName)"blue" ? 1 : 20; }
        barrier.SetLayers(layers); _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        Activate(_enemy); _enemy.SetCurrentMovePoints(10); await Render();
        Vector2I start = _enemy.GetAnchorCoord();
        Issue(new BattleCommand { CommandKind = BattleCommandKind.Move, unit_id = _enemy.unit_id,
            target_coord = center + new Vector2I(2, 0) });
        movement = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleMovementPresentation>().Single();
        _test.Eq(movement.BarrierInteractions.Count, 5, "实际石化停止在第五层，不凭空播靛紫两层。");
        _test.True(movement.BarrierInteractions[^1].PassageStopped, "停止结果是规则事实。");
        _test.Eq(_enemy.GetAnchorCoord(), start, "被停止的目标没有穿过边界。");
        _test.True(_enemy.HasStatusEffect("petrified"), "蓝层真实石化。");
        await Finish("stopped-passage", true);
        _test.Eq(Visual.RemainingLayers, 7, "穿越不是破解，不熄灭晶片。");
        await Capture("passage_stopped");
    }

    private async Task CheckReadability()
    {
        Prepare();
        var center = _mage.GetAnchorCoord();
        _state.GetCell(center + new Vector2I(2, 0)).SetBaseHeight(6);
        _state.GetCell(center + new Vector2I(2, 1)).SetBaseHeight(6);
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        await Render(); await Cast();
        _test.True(Visual.Snapshot.Cells.Any(cell => cell.Height == 6), "原生边界保留真实高差。");
        foreach (var facing in new[] { BattleFacing.North, BattleFacing.East, BattleFacing.South, BattleFacing.West })
        {
            _mage.SetFacing(facing); await Render();
            await Capture($"height_{facing}");
        }
        Vector2 origin = Board._controller.PresentationGroundPosition(center, 3);
        float tile = Board._controller.PresentationTileWidth;
        float nearZoom = Board.GetCameraZoom();
        Board.FrameViewportBounds(new Rect2(origin - new Vector2(tile * 5, tile * 4), new Vector2(tile * 10, tile * 7)));
        _test.True(Board.GetCameraZoom() < nearZoom, "远景确实缩小相机比例。");
        await _wait.FramesAsync(3); await Capture("distant_7");

        Activate(_enemy); await Render();
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = _enemy.unit_id,
            skill_id = "mage_prismatic_sphere", skill_entry_id = BattleSkillEntryIds.KnownSkill("mage_prismatic_sphere"),
            target_coord = _enemy.GetAnchorCoord(), target_unit_id = _enemy.unit_id };
        command.AddTargetUnitId(_enemy.unit_id); Issue(command); await Finish("overlap");
        _test.Eq(Board._controller.BarrierVisuals.Count, 2, "两个真实实例同时常驻。");
        Vector2 other = Board._controller.PresentationGroundPosition(_enemy.GetAnchorCoord(), 3);
        var bounds = new Rect2(origin, Vector2.One).Expand(other);
        Board.FrameViewportBounds(bounds.GrowIndividual(tile * 3.2f, tile * 3.7f, tile * 3.2f, tile * 2.2f));
        await Capture("two_spheres");
    }

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_PRISMATIC_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        if (name.StartsWith("motion_") && System.Environment.GetEnvironmentVariable("MAGIC_PRISMATIC_MOTION") != "1") return;
        if (System.Environment.GetEnvironmentVariable("MAGIC_PRISMATIC_4K") == "1" && name.StartsWith("motion_")) return;
        // The battle viewport draws on demand; camera-only changes must request a frame too.
        Panel._Process(0);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using var image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "保存原生帧。");
    }
}
