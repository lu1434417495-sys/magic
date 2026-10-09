using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Production world-map command plus native renderer coverage for mage_cone_of_cold.
public partial class run_cone_of_cold_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target;
    private List<BattleUnitState> _units;
    private Vector2I _center, _direction;
    private static readonly StringName SkillId = "mage_cone_of_cold";
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleFrostConePresentationPlayer Player => Board._controller.CurrentActionPlayer as BattleFrostConePresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_cone_of_cold_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "isolated world");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors.First(a => a.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "battle starts");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            _center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
            await Resolution(new(1280, 720));

            string resume = Environment.GetEnvironmentVariable("MAGIC_CONE_OF_COLD_RESUME");
            if (string.IsNullOrEmpty(resume))
                foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("group", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_CONE_OF_COLD_CAPTURE_ONLY") != "1")
                foreach (string branch in new[] { "level0", "empty", "save", "shield", "kill", "barrier_partial", "barrier_all", "low_roll", "cancel_pre", "cancel_post", "stalled", "large_height" }
                    .SkipWhile(value => !string.IsNullOrEmpty(resume) && value != resume))
                    await Playback(branch, Vector2I.Left);
            await Resolution(new(3840, 2160));
            await Playback("large_height", Vector2I.Left);
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Cone of cold presentation regression"));
        }
    }

    private async Task Resolution(Vector2I size)
    {
        bool native = DisplayServer.GetName() != "headless";
        bool fullscreen = native && size.X == 3840 && DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen()) == size;
        new DisplaySettingsService().ApplySettings(new(size, fullscreen), Root);
        await _wait.FramesAsync(4);
        if (native) _test.Eq(Root.Size, size, "requested native resolution");
    }

    private void Prepare(string branch, Vector2I direction)
    {
        Panel.CancelPresentationPlayback();
        _center = new(direction.X > 0 ? 2 : direction.X < 0 ? _state.map_size.X - 3 : _state.map_size.X / 2,
            direction.Y > 0 ? 2 : direction.Y < 0 ? _state.map_size.Y - 3 : _state.map_size.Y / 2);
        _direction = direction;
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land"); cell.SetPassable(true);
            cell.ClearOccupant(); cell.prop_ids.Clear(); cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _actor = Unit("cone_actor", "player", _center, "mage");
        _actor.display_name = "寒冰锥 · 施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch == "level0" ? 0 : 7, preserveZero: true);
        _actor.attribute_snapshot.SetValue("mp_max", 300);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource("mp"); _actor.SetCurrentMp(300);
        Vector2I normal = new(-direction.Y, direction.X);
        Vector2I targetOrigin = _center + direction;
        _target = Unit("cone_target", "enemy", targetOrigin + normal, "shield_warrior");
        _target.display_name = "锥流近端目标";
        _units = new() { _actor, _target, Unit("cone_sentinel", "enemy", new(0, _state.map_size.Y - 1), "warrior") };
        if (branch is "group" or "stalled")
        {
            _units.Add(Unit("cone_near_other_side", "enemy", targetOrigin - normal, "warrior"));
            _units.Add(Unit("cone_near_axis", "enemy", targetOrigin, "archer"));
            _units.Add(Unit("cone_far", "enemy", targetOrigin + direction * 4, "warrior"));
            _units.Add(Unit("cone_ally", "player", _center - direction, "archer"));
        }
        if (branch == "empty") _target.SetAnchorCoord(_center + normal * 3);
        if (branch == "kill") _target.SetCurrentHp(1);
        if (branch == "shield") _target.ReplaceShieldStateTyped(100, 100, 100, "cone_shield", _target.unit_id, "test");
        if (branch == "large_height")
        {
            _target.SetAnchorCoord(targetOrigin + direction * 2);
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _state.GetCell(_center).SetBaseHeight(6);
            foreach (Vector2I coord in _target.GetOccupiedCoordsReadViewTyped())
                _state.GetCell(coord).SetBaseHeight(5);
            _state.GetCell(targetOrigin + direction * 4).SetBaseHeight(7);
        }
        if (branch.StartsWith("barrier", StringComparison.Ordinal))
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "cone_barrier", ProfileId = "cone_barrier", DisplayName = "测试屏障",
                SourceUnitId = "other", AnchorCoord = branch == "barrier_all" ? _center : targetOrigin,
                RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "cone_layer", DisplayName = "屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, _units.Where(unit => unit.faction_id == "player").ToArray(),
            _units.Where(unit => unit.faction_id != "player").ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new SaveResolver(branch == "save" ? 20 : 1));
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), new FixedHitResolver(branch == "low_roll" ? 1 : 10));
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "board visible");
        await _wait.FramesAsync(3);
        Vector2 viewport = Board._viewport_size;
        Board.MinimumCameraZoom = .6f;
        float zoom = Mathf.Clamp(viewport.Y / 1000f, .6f, 2f);
        Board.ZoomViewport(Mathf.RoundToInt((zoom - Board.GetCameraZoom()) / .2f), viewport * .5f);
        Vector2 coneMidpoint = Board._controller.PresentationGroundPosition(_actor.GetAnchorCoord(), 4)
            .Lerp(Board._controller.PresentationGroundPosition(_actor.GetAnchorCoord() + _direction * 7, 4), .5f);
        Vector2 current = Board.Position + coneMidpoint * Board.GetCameraZoom();
        Board.BeginViewportPan(Vector2.Zero);
        Board.HandleViewportMouseMotion(new Vector2(viewport.X * .5f, viewport.Y * .57f) - current, (int)MouseButtonMask.Middle);
        Board.EndViewportPan();
        if (Board.GetViewport() is SubViewport sub) sub.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private async Task Playback(string branch, Vector2I direction)
    {
        Prepare(branch, direction); await RenderBoard();
        var positions = _units.ToDictionary(unit => unit.unit_id, unit => Token(unit.unit_id).Position);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id, skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = _actor.GetAnchorCoord() + direction,
        };
        int hpBefore = _target.GetCurrentHp();
        var outcome = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(outcome.Ok && Player != null, branch + " starts the typed production player");
        if (Player == null) throw new InvalidOperationException(branch + $": no frost-cone player; command={outcome.Ok}, reason={outcome.Message}");
        BattleFrostConePresentationPlayer player = Player;
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        _test.Eq(fact.Style, BattleGroundPresentationStyle.FrostCone, "formal command publishes frost-cone fact");
        _test.True(player.UsesCastPoses, "mage uses actual cast poses");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East), "player reads committed caster facing");
        _test.True(player.DurationSeconds >= player.ContactTime, "typed contact is inside animation duration");
        _test.Eq(player.GroundEffectCount, fact.Released ? fact.AllowedCells.Count : 0, "visual tiles consume allowed cells only");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)), "visual tile set is the captured allowed set");
        _test.Eq(fact.OriginalTargetCoord, _actor.GetAnchorCoord() + direction, "narrow cone begins at the selected one-cell origin");
        _test.Eq(_actor.GetCurrentAp(), 0, "one AP spent by formal command");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");
        int tu = _state.timeline.current_tu;
        Vector2I origin = _actor.GetAnchorCoord() + direction;
        Vector2I normal = new(-direction.Y, direction.X);
        if (fact.Released)
            _test.True(fact.RawCells.Any(cell => cell.Coord == origin + normal)
                && fact.RawCells.Any(cell => cell.Coord == origin - normal), "near cone row widens to both sides");
        _test.False(fact.RawCells.Any(cell => cell.Coord == origin + direction * 2 + normal), "far cone row contracts to its axis");
        if (branch == "level0") _test.True(fact.RawCells.Any(cell => cell.Coord == origin + direction * 5), "level 0 reaches the authored five-cell endpoint");
        if (branch == "group") _test.True(fact.RawCells.Any(cell => cell.Coord == origin + direction * 6), "level 7 reaches the authored six-cell endpoint");
        if (branch.StartsWith("barrier", StringComparison.Ordinal))
            _test.True(fact.AllowedCells.Count < fact.RawCells.Count && fact.BlockedCells.Count > 0,
                "barrier clipping is captured instead of drawn through");
        if (branch == "empty") _test.Eq(fact.Targets.Count, 0, "empty formal cast still publishes ground fact");
        if (branch == "barrier_all") _test.Eq(fact.AllowedCells.Count, 0, "source enclosure blocks every outgoing cone cell");
        if (branch == "low_roll") _test.True(fact.Released && !fact.ProtectedFumble && !fact.BacklashTriggered,
            "ordinary hit roll never creates unconfigured spell-fate behavior");
        _test.Eq(fact.Targets.Select(target => target.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "each unit has one direct ground-impact result, including large footprints");
        foreach (BattleGroundImpactTarget target in fact.Targets)
        {
            _test.False(target.AppliedStatusIds.Contains(new StringName("frozen")), "cold cone never fabricates frozen status");
        }

        bool sawContact = false;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_CONE_OF_COLD_SEQUENCE") == "1"
            && branch == "group" && direction == Vector2I.Left && Root.Size.X == 1280;
        string name = $"{branch}_{player.CastFacing}_{Root.Size.X}";
        var captures = new HashSet<string>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "stalled" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200", "health display stays before-impact until contact");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count, "contact applies each captured target once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{_target.GetCurrentHp()}/200", "contact synchronizes the committed health result");
                _test.False(Token(_target.unit_id).GetNodeOrNull("FrostShell") != null, "slow feedback is not a frozen shell");
                if (fact.BarrierContacts.Count > 0)
                {
                    var captions = Board.FindChildren("FrostConeBarrier*", recursive: true, owned: false);
                    _test.Eq(captions.OfType<BattleDamageCaption>().Count(),
                        fact.BarrierContacts.Select(contact => contact.BarrierId).Distinct().Count(),
                        "one barrier displays one block caption across all clipped cells");
                }
                foreach (var target in fact.Targets)
                {
                    var caption = Board.FindChild("FrostConeResult" + target.TargetBefore.UnitId, true, false) as BattleDamageCaption;
                    bool slow = target.AppliedStatusIds.Contains((StringName)"slow") && target.TargetAtImpact.IsAlive
                        && target.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "slow") == true;
                    _test.Eq(caption?.GetNodeOrNull<Label>("Details")?.Text.Contains("减速") == true, slow,
                        "slow caption requires a committed, surviving slow result");
                }
            }
            string stage = !player.ImpactApplied ? "charge" : frame < 48 ? "contact" : "recovery";
            if (captures.Add(stage)) await Capture(name + "_" + stage);
            if (frame is 12 or 24 or 38 or 50)
                await Capture(name + "_t" + (frame * .025).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "cancel_pre" && frame == 1) Panel.CancelPresentationPlayback();
            if (branch == "cancel_post" && player.ImpactApplied) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "playback completes or cancellation ends it");
        _test.Eq(_state.timeline.current_tu, tu, "animation never advances combat TU");
        _test.Eq(TemporaryEffects(Board), 0, "temporary cone optics and audio are cleared");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post") _test.True(sawContact, "released cone reaches contact");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]), "cone does not displace units");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/200",
                "completion and cancellation restore final committed health");
        }
        await Capture(name + "_finished");
        ConsoleProcessOutput.WriteStandard("Cone of cold scene case completed: " + name);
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
        int count = node.Name.ToString().StartsWith("FrostCone", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_CONE_OF_COLD_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "native capture");
    }

    private sealed partial class SaveResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal SaveResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
            => base.ResolveEffects(source, target, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { _roll }));
    }
}
