using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Production command and controlled native renderer evidence for mage_burning_hands.
// Captures are formal battle rendering, never the animation-preview journey.
public partial class run_burning_hands_presentation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target;
    private List<BattleUnitState> _units;
    private readonly HashSet<BattleFacing> _recordedFacings = new();
    private Vector2I _center, _direction;
    private static readonly StringName SkillId = "mage_burning_hands";
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleFlameConePresentationPlayer Player => Board._controller.CurrentActionPlayer as BattleFlameConePresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_burning_hands_presentation/{Guid.NewGuid():N}";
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
            await Resolution(new(1280, 720));

            string resume = Environment.GetEnvironmentVariable("MAGIC_BURNING_HANDS_RESUME");
            if (string.IsNullOrEmpty(resume))
                foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("level7", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_BURNING_HANDS_CAPTURE_ONLY") != "1")
                foreach (string branch in new[] { "level0", "level5", "level7", "save", "failure", "friendly", "shield", "immune", "empty", "barrier_partial", "barrier_all", "large", "kill", "cancel_pre", "cancel_post", "stalled" }
                    .SkipWhile(value => !string.IsNullOrEmpty(resume) && value != resume))
                    await Playback(branch, Vector2I.Left);
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Burning hands presentation regression"));
        }
    }

    private async Task Resolution(Vector2I size)
    {
        new DisplaySettingsService().ApplySettings(new(size, false), Root);
        await _wait.FramesAsync(4);
        if (DisplayServer.GetName() != "headless") _test.Eq(Root.Size, size, "requested native resolution");
    }

    private void Prepare(string branch, Vector2I direction)
    {
        Panel.CancelPresentationPlayback();
        _direction = direction;
        // A centered fixture leaves the complete 3×3 cone inside the board in
        // every direction, so evidence framing is never pushed by map edges.
        _center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land"); cell.SetPassable(true);
            cell.ClearOccupant(); cell.prop_ids.Clear(); cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        int level = branch == "level0" ? 0 : branch == "level5" ? 5 : 7;
        _actor = Unit("burning_hands_actor", "player", _center, "mage");
        _actor.display_name = "焚掌喷流·施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, level, preserveZero: true);
        _actor.attribute_snapshot.SetValue("mp_max", 300);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource("mp"); _actor.SetCurrentMp(300);
        Vector2I normal = new(-direction.Y, direction.X);
        Vector2I origin = _center + direction;
        _target = Unit("burning_hands_target", "enemy", origin, "shield_warrior");
        _units = new() { _actor, _target, Unit("burning_hands_sentinel", "enemy", new(0, _state.map_size.Y - 1), "warrior") };
        if (branch is "level7" or "friendly" or "stalled")
        {
            _units.Add(Unit("burning_hands_left", "enemy", origin + direction + normal, "warrior"));
            _units.Add(Unit("burning_hands_right", "enemy", origin + direction - normal, "archer"));
            _units.Add(Unit("burning_hands_far", "enemy", origin + direction, "warrior"));
            _units.Add(Unit("burning_hands_ally", "player", origin + direction * 2 + normal * 2, "archer"));
        }
        if (branch == "empty") _target.SetAnchorCoord(_center - normal * 3);
        if (branch == "kill") _target.SetCurrentHp(1);
        if (branch == "shield") _target.ReplaceShieldStateTyped(100, 100, 100, "hands_shield", _target.unit_id, "test");
        if (branch == "immune") _target.SetDamageResistanceTyped("fire", "immune");
        if (branch == "large")
        {
            _target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            // 2×2 footprints expand from anchor toward +X/+Y. Put its forward
            // edge on the selected adjacent cell without occupying the caster.
            _target.SetAnchorCoord(_center + direction * 2);
            _state.GetCell(_center).SetBaseHeight(6);
            foreach (Vector2I coord in _target.GetOccupiedCoordsReadViewTyped()) _state.GetCell(coord).SetBaseHeight(5);
        }
        if (branch.StartsWith("barrier", StringComparison.Ordinal))
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "hands_barrier", ProfileId = "hands_barrier", DisplayName = "测试屏障",
                // A one-cell field at the source crosses every adjacent cone cell;
                // a one-cell field at the selected origin clips only that first cell.
                SourceUnitId = "other", AnchorCoord = branch == "barrier_all" ? _center : origin,
                RadiusCells = 0, AreaPattern = "radius", RemainingTu = 100,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "hands_layer", DisplayName = "屏障" } });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns(); _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, _units.Where(unit => unit.faction_id == "player").ToArray(),
            _units.Where(unit => unit.faction_id != "player").ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing; _state.active_unit_id = _actor.unit_id; _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(), new SaveResolver(branch == "save" ? 20 : 1));
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), new FixedHitResolver(10));
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped(); Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true); _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(), 600, "board visible");
        await _wait.FramesAsync(3);
        Vector2 viewport = Board._viewport_size;
        // The production board defaults to 2.0x. Compute controlled evidence
        // framing from actual bodies plus the full 3×3 ground cone instead.
        Rect2 bounds = default;
        bool hasBounds = false;
        foreach (BattleUnitState unit in _units.Where(unit => unit.unit_id != "burning_hands_sentinel"))
        {
            Node2D token = Token(unit.unit_id);
            Sprite2D body = token?.TokenBody();
            if (body == null) continue;
            Rect2 rect = body.GetRect(); Transform2D transform = token.Transform * body.Transform;
            foreach (Vector2 corner in new[] { rect.Position, rect.End,
                new Vector2(rect.Position.X, rect.End.Y), new Vector2(rect.End.X, rect.Position.Y) })
            {
                Vector2 point = transform * corner;
                bounds = hasBounds ? bounds.Expand(point) : new Rect2(point, Vector2.Zero);
                hasBounds = true;
            }
        }
        Vector2I origin = _actor.GetAnchorCoord() + _direction;
        Vector2I normal = new(-_direction.Y, _direction.X);
        Vector2 halfTile = Board._controller.PresentationTileSize * .5f;
        for (int step = 0; step <= 2; step++)
        for (int offset = -step; offset <= step; offset++)
        {
            Vector2I coord = origin + _direction * step + normal * offset;
            Vector2 point = Board._controller.PresentationGroundPosition(coord, _state.GetCell(coord)?.current_height ?? 4);
            bounds = hasBounds ? bounds.Expand(point - halfTile).Expand(point + halfTile)
                : new Rect2(point - halfTile, halfTile * 2);
            hasBounds = true;
        }
        Board.MinimumCameraZoom = .65f;
        Board.FrameViewportBounds(bounds.GrowIndividual(90, 300, 90, 180));
        if (Board.GetViewport() is SubViewport sub) sub.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await _wait.FramesAsync(2); Panel.SetProcess(false);
    }

    private async Task Playback(string branch, Vector2I direction)
    {
        Prepare(branch, direction); await RenderBoard();
        var positions = _units.ToDictionary(unit => unit.unit_id, unit => Token(unit.unit_id).Position);
        int hpBefore = _target.GetCurrentHp();
        int mpBefore = _actor.GetCurrentMp();
        var outcome = _world._runtime_proxy.IssueBattleCommand(Command());
        _test.True(outcome.Ok && Player != null, branch + " starts the typed production flame-cone player");
        if (Player == null) throw new InvalidOperationException(branch + ": no flame-cone player");
        BattleFlameConePresentationPlayer player = Player;
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta().Presentations<BattleGroundImpactPresentation>().Single();
        _test.Eq(fact.Style, BattleGroundPresentationStyle.FlameCone, "formal command publishes flame-cone fact");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East), "player consumes committed four-direction caster facing");
        _test.True(player.DurationSeconds >= player.ContactTime, "contact is inside the authored duration");
        _test.Eq(player.GroundEffectCount, fact.AllowedCells.Count, "visual cells use only committed allowed cells");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)), "visual cell coords equal detached formal fact");
        _test.Eq(_actor.GetCurrentAp(), 0, "formal cast pays 2 AP");
        _test.Eq(_actor.GetCurrentMp(), mpBefore - 70, "formal cast pays 70 MP");
        _test.Eq(_actor.GetCooldownTyped(SkillId), _actor.GetKnownSkillLevelTyped(SkillId) <= 4 ? 10 : 5, "formal cooldown follows authored level");
        int expectedCells = branch == "level0" ? 4 : 9;
        if (branch is "level0" or "level5" or "level7") _test.Eq(fact.RawCells.Count, expectedCells, "authored flame cone has exact level geometry");
        _test.Eq(fact.Targets.Select(target => target.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "multi-cell body has one target result only");
        if (branch == "empty") _test.Eq(fact.Targets.Count, 0, "empty adjacent anchor still emits the formal flame cone");
        if (branch == "friendly")
        {
            BattleUnitState ally = _units.Single(unit => unit.unit_id == "burning_hands_ally");
            _test.False(fact.Targets.Any(t => t.TargetBefore.UnitId == ally.unit_id), "enemy-only cone excludes allies from formal targets");
            _test.Eq(ally.GetCurrentHp(), 200, "excluded ally keeps its committed HP");
            _test.False(ally.HasStatusEffect("burning"), "excluded ally gains no burning status");
        }
        if (branch == "shield") { var target = fact.Targets.Single(); _test.True(target.ShieldAbsorbed > 0 && target.Damage == 0, "shield absorb is not reported as HP damage"); }
        if (branch == "immune") { var target = fact.Targets.Single(); _test.True(target.Immune && target.Damage == 0 && target.BurningApplied, "fire immunity keeps the failed-save burning result"); }
        if (branch == "save") { var target = fact.Targets.Single(); _test.True(target.DamageSaveSucceeded && target.Damage > 0 && !target.BurningApplied, "successful save is half damage without new burning"); }
        if (branch == "failure") { var target = fact.Targets.Single(); _test.True(!target.DamageSaveSucceeded && target.BurningApplied, "failed save applies the committed burning result"); }
        if (branch == "kill") _test.False(fact.Targets.Single().TargetAtImpact.IsAlive, "lethal flame result reaches the committed death state");
        if (branch.StartsWith("barrier", StringComparison.Ordinal))
        {
            _test.True(fact.BlockedCells.Count > 0 && fact.BarrierContacts.Count > 0, "barrier clipping reports blocked cells and contacts");
            _test.Eq(fact.AllowedCells.Count + fact.BlockedCells.Count, fact.RawCells.Count, "barrier clipping preserves raw cone partition");
            if (branch == "barrier_all") _test.Eq(fact.AllowedCells.Count, 0, "all barrier blocks every visual flame cell");
        }
        if (branch == "large") _test.True(fact.Targets.Single().TargetBefore.FootprintHeights.Contains(5), "large body preserves actual footprint heights");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");
        int tu = _state.timeline.current_tu;
        bool sawContact = false;
        var captures = new HashSet<string>();
        double elapsed = 0;
        bool recordFrames = Environment.GetEnvironmentVariable("MAGIC_BURNING_HANDS_RECORD_FRAMES") == "1"
            && branch == "level7" && _recordedFacings.Add(player.CastFacing);
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            double delta = branch == "stalled" ? 10 : .025;
            Panel._Process(delta);
            elapsed += Math.Clamp(delta, 0, .04);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied) _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200", "health remains pre-contact");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count, "one aggregate contact applies every captured result once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{_target.GetCurrentHp()}/200", "contact projects final committed health");
            }
            if (elapsed >= .18 && captures.Add("charge")) await Capture($"{branch}_{player.CastFacing}_charge");
            if (elapsed >= .45 && captures.Add("jet")) await Capture($"{branch}_{player.CastFacing}_jet");
            if (elapsed >= .68 && captures.Add("contact")) await Capture($"{branch}_{player.CastFacing}_contact");
            if (elapsed >= .85 && captures.Add("recovery")) await Capture($"{branch}_{player.CastFacing}_recovery");
            if (recordFrames) await RecordFrame(player.CastFacing, frame);
            if (branch == "cancel_pre" && frame == 1) Panel.CancelPresentationPlayback();
            if (branch == "cancel_post" && player.ImpactApplied) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "completion or cancellation ends presentation");
        _test.Eq(_state.timeline.current_tu, tu, "animation never advances battle TU");
        _test.Eq(TemporaryEffects(Board), 0, "completion/cancellation clears flame cone resources");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post") _test.True(sawContact, "released cone reaches one contact beat");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]), "flame cone does not move units");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/200", "terminal rendering uses final state");
        }
        await Capture($"{branch}_{player.CastFacing}_finished");
    }

    private BattleCommand Command() => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id, skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = _actor.GetAnchorCoord() + _direction,
    };

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());

    private static BattleUnitState Unit(string id, string faction, Vector2I coord, string sprite)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 200);
        unit.battle_sprite_asset_id = "battle.unit.player." + sprite;
        unit.attribute_snapshot.SetValue("constitution", 10); unit.attribute_snapshot.SetValue("action_points", 2);
        return unit;
    }

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("FlameCone", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_BURNING_HANDS_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "controlled formal native capture");
    }

    // 40 fps source for an external encoder; this is the production world-map renderer.
    private async Task RecordFrame(BattleFacing facing, int frame)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_BURNING_HANDS_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string facingDirectory = System.IO.Path.Combine(directory, facing.ToString());
        System.IO.Directory.CreateDirectory(facingDirectory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(facingDirectory, $"frame_{frame:D4}.png")), Error.Ok,
            "recorded 40fps formal flame-cone frame");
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
