using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> detached ground fact -> board -> meteor player.
// Captures use the production renderer; this is not a production-main application E2E.
public partial class run_comet_drop_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_comet_drop";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target;
    private List<BattleUnitState> _units;
    private Vector2I _aim, _direction;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleMeteorFallPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleMeteorFallPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_comet_drop_presentation/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "create isolated world");
            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors
                .First(anchor => anchor.encounter_kind == "single"));
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "battle starts");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
            await _wait.FramesAsync(4);

            if (Environment.GetEnvironmentVariable("MAGIC_COMET_DROP_BRANCHES_ONLY") != "1")
                foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_COMET_DROP_DIRECTIONS_ONLY") != "1")
                foreach (string branch in new[] { "near", "far", "level7", "height", "save", "shield",
                    "kill", "barrier", "fumble", "cancel_pre", "cancel_post", "stalled" })
                    await Playback(branch, Vector2I.Right);
        }
        catch (Exception exception) { _test.Fail("Comet drop presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Comet drop presentation regression"));
        }
    }

    private void Prepare(string branch, Vector2I direction)
    {
        Panel.CancelPresentationPlayback();
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4); cell.SetHeightOffset(0); cell.SetTerrain("land");
            cell.SetPassable(true); cell.ClearOccupant(); cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear(); cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _direction = direction;
        _aim = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        int distance = branch == "near" ? 2 : branch == "far" ? 6 : 4;
        _actor = Unit("comet_actor", "player", _aim - direction * distance,
            "battle.unit.player.mage", 300);
        _actor.display_name = "焰星坠 · 施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch == "level7" ? 7 : 3);
        _actor.attribute_snapshot.SetValue("mp_max", 400);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 18);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.attribute_snapshot.SetValue("action_points", 3);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.SetCurrentMp(400);
        _actor.ResetTurnStateForTurnStartTyped();
        _actor.SetCurrentAp(3);

        _target = Unit("comet_target", "enemy", _aim,
            "battle.unit.player.shield_warrior", 300);
        _target.display_name = "焰星坠 · 中心目标";
        _target.attribute_snapshot.SetValue("agility", 10);
        _target.attribute_snapshot.SetValue("willpower", 10);
        if (branch == "kill") _target.SetCurrentHp(1);
        if (branch == "shield")
            _target.ReplaceShieldStateTyped(200, 200, 100, "comet_capture_shield", _target.unit_id, "test");
        Vector2I normal = new(-direction.Y, direction.X);
        _units = new()
        {
            _actor, _target,
            Unit("comet_outer", "enemy", _aim + normal * 2, "battle.unit.player.warrior", 300),
            Unit("comet_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 300),
        };
        if (branch == "height")
        {
            _state.GetCell(_aim).SetBaseHeight(8);
            _state.GetCell(_aim + normal * 2).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "comet_barrier", ProfileId = "comet_barrier",
                DisplayName = "焰星坠测试屏障", SourceUnitId = "other",
                AnchorCoord = _aim, RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "comet_layer", DisplayName = "屏障" },
            });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state, _units.Where(unit => unit.faction_id == "player").ToArray(),
            _units.Where(unit => unit.faction_id != "player").ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(),
            new SaveResolver(branch == "save" ? 20 : 1));
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(),
            new FixedHitResolver(branch == "fumble" ? 1 : 10));
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
    }

    private async Task RenderBoard()
    {
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle(),
            600, "board visible");
        await _wait.FramesAsync(3);
        var framing = _units
            .Where(unit => unit.unit_id != "comet_sentinel")
            .Select(unit => (Token(unit.unit_id), Vector2.Zero)).ToList();
        // Include an upper-air proxy point so the diagonal comet remains inside
        // native captures from ignition through ground contact.
        framing.Add((Token(_target.unit_id), new Vector2(0, -220)));
        BattlePresentationTestFraming.Fit(Board, framing.ToArray());
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private async Task Playback(string branch, Vector2I direction)
    {
        Prepare(branch, direction);
        await RenderBoard();
        var positions = _units.ToDictionary(unit => unit.unit_id, unit => Token(unit.unit_id).Position);
        int hpBefore = _target.GetCurrentHp();
        int tu = _state.timeline.current_tu;
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = _actor.unit_id,
            skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
            target_coord = _aim,
        };
        RuntimeCommandResult result = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(result.Ok && Player != null, branch + " starts typed comet-drop playback");
        if (Player == null)
            throw new InvalidOperationException(branch + $": no meteor player; command={result.Ok}, reason={result.Message}");
        BattleMeteorFallPresentationPlayer player = Player;
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        // The contact captions are anchored from this frozen ground-impact fact. Reframe
        // after the canonical command has published it so the whole authored impact area,
        // its targets, and its caption headroom share one camera contract.
        BattlePresentationTestFraming.FitGround(Board, fact, overhead: 300.0f);
        await _wait.FramesAsync(1);
        _test.Eq(fact.Style, BattleGroundPresentationStyle.MeteorFall,
            "formal command publishes typed meteor-fall facts");
        _test.Eq(fact.OriginalTargetCoord, _aim, "meteor is centered on the selected target origin");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East),
            "four-direction cast pose faces the actual target");
        _test.True(player.UsesCastPoses, "mage uses authored four-direction cast poses");
        _test.True(player.DurationSeconds >= player.ContactTime, "contact lies inside playback duration");
        _test.Eq(player.MeteorCount, 1, "one released action creates exactly one falling comet");
        _test.Eq(player.GroundEffectCount, fact.AllowedCells.Count,
            "residual fire is created only for committed allowed cells");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "visual fire cells preserve the captured allowed-cell order");
        _test.False(player.VisualCellCoords.Any(coord => fact.BlockedCells.Any(cell => cell.Coord == coord)),
            "blocked cells never receive false hit fire");
        _test.Eq(fact.Targets.Select(target => target.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "one area settlement never repeats the same target");
        foreach (BattleGroundImpactTarget target in fact.Targets)
        {
            _test.False(target.BurningApplied, "comet drop never fabricates burning");
            _test.False(target.AppliedStatusIds.Contains((StringName)"burning"),
                "comet drop status facts never substitute burning for marked");
        }
        if (branch == "near")
            _test.Eq((fact.TargetCoord - fact.SourceBefore.Anchor).Length(), 2f,
                "near cast uses the selected two-cell origin");
        if (branch == "far")
            _test.Eq((fact.TargetCoord - fact.SourceBefore.Anchor).Length(), 6f,
                "far cast uses the level-three six-cell range");
        int authoredRadius = branch == "level7" ? 3 : 2;
        _test.True(fact.RawCells.Any(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
            Math.Abs(cell.Coord.Y - _aim.Y)) == authoredRadius),
            "formal raw cells retain the authored radius " + authoredRadius);
        if (branch == "height")
            _test.True(fact.AllowedCells.Any(cell => cell.Height == 8)
                && fact.AllowedCells.Any(cell => cell.Height == 2),
                "allowed-cell facts retain the actual high and low terrain");
        if (branch == "barrier")
            _test.True(fact.BarrierContacts.Count > 0 && fact.BlockedCells.Count > 0
                && fact.AllowedCells.Count < fact.RawCells.Count,
                "actual barrier facts clip impact cells");
        if (branch == "fumble")
            _test.True(fact.Released && !fact.ProtectedFumble && !fact.BacklashTriggered,
                "unconfigured low spell-control roll does not invent a protected failure or backlash");
        _test.Eq(_actor.GetCurrentAp(), 0, "formal command spends the actual three AP");
        _test.Eq(_actor.GetCurrentMp(), 300, "formal command spends the actual 100 MP from 400");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");

        bool sawContact = false;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_COMET_DROP_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        string stem = $"{branch}_{player.CastFacing}";
        var capturedStages = new HashSet<string>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 260; frame++)
        {
            Panel._Process(branch == "stalled" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/300",
                    "health remains at the pre-contact value while the comet falls");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "the unique contact applies each committed target once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text,
                    $"{_target.GetCurrentHp()}/300", "contact synchronizes committed health");
                foreach (BattleGroundImpactTarget target in fact.Targets)
                {
                    var caption = Board.FindChild("MeteorFallResult" + target.TargetBefore.UnitId,
                        true, false) as BattleDamageCaption;
                    bool marked = target.AppliedStatusIds.Contains((StringName)"marked")
                        && target.TargetAtImpact.IsAlive
                        && target.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
                    string details = caption?.GetNodeOrNull<Label>("Details")?.Text ?? "";
                    _test.Eq(details.Contains("标记", StringComparison.Ordinal), marked,
                        "marked caption requires a committed surviving marked state");
                    _test.False(details.Contains("灼烧", StringComparison.Ordinal),
                        "fire color never masquerades as burning status");
                }
                if (fact.BarrierContacts.Count > 0)
                    _test.Eq(Board.FindChildren("MeteorFallBarrier*", recursive: true, owned: false)
                        .OfType<BattleDamageCaption>().Count(),
                        fact.BarrierContacts.Select(contact => contact.BarrierId).Distinct().Count(),
                        "each barrier displays one block caption");
                CheckContactCaptionBounds(fact);
            }
            string stage = player.Stage switch
            {
                BattleActionPresentationStage.Anticipation => "start",
                BattleActionPresentationStage.Strike => "fall",
                BattleActionPresentationStage.Impact => "contact",
                BattleActionPresentationStage.Recovery => "recovery",
                _ => "other",
            };
            if (capturedStages.Add(stage)) await Capture(stem + "_" + stage);
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "cancel_pre" && frame == 1) Panel.CancelPresentationPlayback();
            if (branch == "cancel_post" && player.ImpactApplied) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "playback completes or cancellation ends it");
        _test.Eq(_state.timeline.current_tu, tu, "animation never advances battle TU");
        _test.Eq(TemporaryEffects(Board), 0, "temporary comet, fire, captions, and audio are cleared");
        if (branch is not "cancel_pre" and not "cancel_post")
            _test.True(sawContact, "every released branch reaches its unique contact");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]),
                "meteor presentation never displaces units");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/300",
                "completion and cancellation restore final committed health");
        }
        await Capture(stem + "_finished");
        ConsoleProcessOutput.WriteStandard("Comet drop scene case completed: " + stem);
    }

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());

    private void CheckContactCaptionBounds(BattleGroundImpactPresentation fact)
    {
        var captions = fact.Targets
            .Select(target => Board.FindChild("MeteorFallResult" + target.TargetBefore.UnitId,
                true, false) as BattleDamageCaption)
            .Where(caption => caption != null)
            .Cast<BattleDamageCaption>()
            .ToArray();
        _test.Eq(captions.Length, fact.Targets.Count,
            "each committed comet target keeps its contact caption for the controlled framing check");

        float topHudBoundary = Board._viewport_size.Y * 0.08f;
        foreach (BattleDamageCaption caption in captions)
        {
            Rect2 bounds = caption.GetGlobalRect();
            _test.True(bounds.Position.X >= 0.0f && bounds.End.X <= Board._viewport_size.X
                && bounds.Position.Y >= topHudBoundary && bounds.End.Y <= Board._viewport_size.Y,
                $"controlled comet framing keeps caption {caption.Name} inside the viewport below the HUD: {bounds}");
        }
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord, string sprite, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 3, hp);
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("action_points", 3);
        unit.SetCurrentAp(3);
        return unit;
    }

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("MeteorFall", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_COMET_DROP_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native comet-drop capture");
    }

    private sealed partial class SaveResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal SaveResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source,
            BattleUnitState target, IEnumerable<CombatEffectDefinition> effects,
            DamageResolutionContext context) => base.ResolveEffects(source, target, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(
                    new[] { _roll, _roll, _roll }));
    }
}
