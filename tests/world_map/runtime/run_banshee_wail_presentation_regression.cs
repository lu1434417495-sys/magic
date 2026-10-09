using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Real world-map command and rendering path in an isolated, deterministic battle fixture.
public partial class run_banshee_wail_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target;
    private List<BattleUnitState> _units;
    private Vector2I _center;
    private static readonly StringName SkillId = "mage_banshee_wail";
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleRadialWavePresentationPlayer Player => Board._controller.CurrentActionPlayer as BattleRadialWavePresentationPlayer;
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator").CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_banshee_wail_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session); _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "Isolated world");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world); await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "Battle starts");
            _world.SetProcess(false); Runtime.CommandConfirmBattleStartTyped(); _state = Runtime.GetBattleState();
            _center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
            await Resolution(new(1280, 720));
            string resume = System.Environment.GetEnvironmentVariable("MAGIC_BANSHEE_WAIL_RESUME");
            if (string.IsNullOrEmpty(resume))
                foreach (var offset in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down }) await Playback("group", offset);
            if (System.Environment.GetEnvironmentVariable("MAGIC_BANSHEE_WAIL_CAPTURE_ONLY") != "1")
                foreach (string branch in new[] { "single", "empty", "save", "shield", "immune", "kill", "large_height", "barrier_center", "barrier_all", "fumble", "cancel", "stalled" }
                    .SkipWhile(branch => !string.IsNullOrEmpty(resume) && branch != resume))
                    await Playback(branch, Vector2I.Left);
            await Resolution(new(3840, 2160));
            await Playback("group", Vector2I.Left);
            await Playback("large_height", Vector2I.Left);
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally
        {
            _world?.QueueFree(); if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed) _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Clean isolated save");
            RequestTestExit(_test.Finish("Banshee wail presentation regression"));
        }
    }
    private async Task Resolution(Vector2I size)
    {
        bool native = DisplayServer.GetName() != "headless";
        bool fullscreen = native && size.X == 3840 && DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen()) == size;
        new DisplaySettingsService().ApplySettings(new(size, fullscreen), Root); await _wait.FramesAsync(4);
        if (native) _test.Eq(Root.Size, size, "Requested native resolution");
    }
    private void Prepare(string branch, Vector2I offset)
    {
        Panel.CancelPresentationPlayback();
        foreach (var cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land"); cell.SetPassable(true);
            cell.ClearOccupant(); cell.prop_ids.Clear(); cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _actor = Unit("wail_actor", "player", _center, "mage");
        _actor.SetFacing(BattleFacingRules.FaceVector(offset, BattleFacing.East));
        _actor.display_name = "女妖哀嚎 · 施法者"; _actor.control_mode = "manual";
        _actor.SetKnownActiveSkillIds(new[] { SkillId }); _actor.SetKnownSkillLevelTyped(SkillId, branch == "single" ? 0 : 7, preserveZero: true);
        _actor.attribute_snapshot.SetValue("mp_max", 300); _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16); _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0); _actor.UnlockCombatResource("mp"); _actor.SetCurrentMp(300);
        _target = Unit("wail_target", "enemy", _center + Vector2I.Left, "shield_warrior"); _target.display_name = "哀嚎目标";
        _units = new() { _actor, _target, Unit("wail_sentinel", "enemy", new(0, _state.map_size.Y - 1), "warrior") };
        if (branch is "group" or "stalled")
        {
            _units.Add(Unit("wail_north", "enemy", _center + Vector2I.Up, "warrior"));
            _units.Add(Unit("wail_corner", "enemy", _center + Vector2I.One, "archer"));
            _units.Add(Unit("wail_behind", "enemy", _center + Vector2I.Down, "warrior"));
            _units.Add(Unit("wail_ally", "player", _center + Vector2I.Right, "archer"));
        }
        if (branch == "empty") _target.SetAnchorCoord(_center + Vector2I.Right * 3);
        if (branch == "kill") _target.SetCurrentHp(1);
        if (branch == "shield") _target.ReplaceShieldStateTyped(100, 100, 100, "wail_shield", _target.unit_id, "test");
        if (branch == "immune") _target.SetDamageResistanceTyped("negative_energy", "immune");
        if (branch == "large_height")
        {
            _target.SetAnchorCoord(_center + Vector2I.Left * 2);
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _state.GetCell(_center).SetBaseHeight(6);
            _state.GetCell(_center + Vector2I.Left * 2).SetBaseHeight(5);
            _state.GetCell(_center + Vector2I.Up).SetBaseHeight(6);
            _units.Add(Unit("wail_high", "enemy", _center + Vector2I.Up, "archer"));
        }
        if (branch.StartsWith("barrier", StringComparison.Ordinal))
        {
            _units.Add(Unit("wail_outer", "enemy", _center + Vector2I.Up, "warrior"));
            var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "wail_barrier", ProfileId = "wail_barrier", DisplayName = "测试屏障",
                SourceUnitId = "other", AnchorCoord = _center, RadiusCells = branch == "barrier_all" ? 2 : 0,
                AreaPattern = "radius", RemainingTu = 100, CatchAllProjectedEffects = true };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "wail_layer", DisplayName = "屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, _units.Where(u => u.faction_id == "player").ToArray(), _units.Where(u => u.faction_id != "player").ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new SaveResolver(branch == "save" ? 20 : 1));
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), new FixedHitResolver(branch == "fumble" ? 1 : 10));
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }
    private async Task RenderBoard()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "Board visible"); await _wait.FramesAsync(3);
        Vector2 viewport = Board._viewport_size;
        Board.MinimumCameraZoom = .6f; // Evidence frames the complete authored area; player camera defaults stay intact.
        float zoom = Mathf.Clamp(viewport.Y / 1100f, .6f, 2f);
        Board.ZoomViewport(Mathf.RoundToInt((zoom - Board.GetCameraZoom()) / .2f), viewport * .5f);
        Vector2 center = Board._controller.PresentationGroundPosition(_center, _state.GetCell(_center).current_height);
        Vector2 midpoint = center.Lerp(Token(_actor.unit_id).Position, .23f);
        Vector2 current = Board.Position + midpoint * Board.GetCameraZoom();
        Board.BeginViewportPan(Vector2.Zero); Board.HandleViewportMouseMotion(new Vector2(viewport.X * .5f, viewport.Y * .70f) - current, (int)MouseButtonMask.Middle); Board.EndViewportPan();
        if (Board.GetViewport() is SubViewport sub) sub.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }
    private async Task Playback(string branch, Vector2I offset)
    {
        Prepare(branch, offset); await RenderBoard();
        var positions = _units.ToDictionary(u => u.unit_id, u => Token(u.unit_id).Position);
        Transform2D canvas = Board.GetViewport().CanvasTransform;
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id, skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = _center };
        var outcome = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(outcome.Ok && Player != null, branch + " starts the typed production player");
        if (Player == null) throw new InvalidOperationException(branch + $": no radial player; command={outcome.Ok}, reason={outcome.Message}, player={Board._controller.CurrentActionPlayer?.GetType().Name}");
        var player = Player;
        var fact = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleGroundImpactPresentation>().Single();
        _test.Eq(fact.Style, BattleGroundPresentationStyle.RadialWave, "Typed fact");
        _test.True(player.UsesCastPoses, "Actual mage cast frames");
        _test.Eq(_actor.GetCurrentAp(), 0, "One AP spent");
        _test.False(_world._runtime_proxy.Advance(10), "Presentation pauses combat time");
        int tu = _state.timeline.current_tu;
        _test.True(_units.All(u => Token(u.unit_id).GetNodeOrNull("FearWisps") == null), "No fear wisps before impact");
        if (branch == "empty") _test.Eq(fact.Targets.Count, 0, "Empty cast still has ground optics");
        _test.Eq(player.GroundEffectCount, fact.AllowedCells.Count, "One clipped ground fragment per real cell");
        _test.Eq(fact.TargetCoord, _actor.GetAnchorCoord(), "Wave is source-centered");
        _test.True(player.ApparitionBottomOffset + Token(_actor.unit_id).Position.Y
            < Board._controller.PresentationCaptionAnchor(Token(_actor.unit_id)).Y - Board._controller.PresentationTileWidth * .1f,
            "Entire apparition floats above the caster and its health bar");
        _test.Eq(fact.Targets.Select(t => t.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count, "A large target is hit once");
        if (branch == "group") _test.Eq(fact.Targets.Count, 4, "Enemies on all sides participate; ally excluded");
        bool sawImpact = false;
        string name = $"{branch}_{player.CastFacing}_{Root.Size.X}";
        var captures = new HashSet<string>();
        bool sequence = System.Environment.GetEnvironmentVariable("MAGIC_BANSHEE_WAIL_SEQUENCE") == "1" && branch == "group" && offset == Vector2I.Left && Root.Size.X == 1280;
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "stalled" ? 10 : .025); await _wait.NextFrameAsync();
            if (player.ImpactApplied && !sawImpact)
            {
                sawImpact = true;
                foreach (var target in fact.Targets)
                {
                    var token = Token(target.TargetBefore.UnitId);
                    bool frightened = target.TargetAtImpact.IsAlive && target.TargetAtImpact.StatusVisuals?.Any(s => s.StatusId == "frightened") == true;
                    _test.Eq(token?.GetNodeOrNull("FearWisps") != null, frightened, "Fear wisps follow committed status at contact");
                    _test.True(target.SaveResults.Count <= 1, "One WILL save in each target fact");
                }
            }
            string stage = frame < 8 ? "charge" : frame < 15 ? "apparition" : frame < 21 ? "wail" : frame < 32 ? "impact" : "recovery";
            if (captures.Add(stage)) await Capture(name + "_" + stage);
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "cancel" && frame == 12) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "Playback completes or cancels");
        _test.Eq(_state.timeline.current_tu, tu, "No combat TU invented by animation");
        _test.Eq(Board.GetViewport().CanvasTransform, canvas, "Shake restores canvas");
        _test.Eq(TemporaryEffects(Board), 0, "Temporary optics and audio cleaned");
        if (fact.Released && branch != "cancel") _test.True(sawImpact, "Released action reaches impact");
        foreach (var unit in _units.Where(u => u.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]), "Collapse never displaces units");
            _test.Eq(Token(unit.unit_id).GetNodeOrNull("FearWisps") != null, unit.HasStatusEffect("frightened"), "Final fear wisps equal live status");
        }
        await Capture(name + "_finished");
        _target.EraseStatusEffect("frightened");
        Runtime.RefreshBattleRuntimeState(); await RenderBoard();
        _test.True(Token(_target.unit_id)?.GetNodeOrNull("FearWisps") == null, "Removing fear clears the persistent wisps");
        ConsoleProcessOutput.WriteStandard("Banshee wail scene case completed: " + name);
    }
    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());
    private static BattleUnitState Unit(string id, string faction, Vector2I coord, string sprite)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, coord, 1, 200);
        unit.battle_sprite_asset_id = "battle.unit.player." + sprite;
        unit.attribute_snapshot.SetValue("constitution", 10); unit.attribute_snapshot.SetValue("action_points", 1);
        return unit;
    }
    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("RadialWave", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child); return count;
    }
    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_BANSHEE_WAIL_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "Native capture");
    }
    private sealed partial class SaveResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal SaveResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
            => base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { _roll }));
    }
}
