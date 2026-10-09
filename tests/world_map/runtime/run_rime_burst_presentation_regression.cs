using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> delta -> board -> rime player.
// Captures use the production renderer; this is not a production-main application E2E.
public partial class run_rime_burst_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_rime_burst";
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
    private BattleRimeBurstPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleRimeBurstPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_rime_burst_presentation/{Guid.NewGuid():N}";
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

            if (Environment.GetEnvironmentVariable("MAGIC_RIME_BURST_BRANCHES_ONLY") != "1")
                foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_RIME_BURST_DIRECTIONS_ONLY") != "1")
                foreach (string branch in new[] { "low_level", "near", "far", "height", "save", "shield", "kill",
                    "barrier", "interrupted", "cancel_pre", "cancel_post", "stalled" })
                    await Playback(branch, Vector2I.Right);
        }
        catch (Exception exception) { _test.Fail("Rime burst presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Rime burst presentation regression"));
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
        int distance = branch == "near" ? 2 : branch == "far" ? 5 : 4;
        _actor = Unit("rime_actor", "player", _aim - direction * distance, "battle.unit.player.mage", 200);
        _actor.display_name = "冻雾爆 · 施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch == "low_level" ? 0 : 7);
        _actor.attribute_snapshot.SetValue("mp_max", 400);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.SetCurrentMp(400);
        _target = Unit("rime_target", "enemy", _aim, "battle.unit.player.shield_warrior", 200);
        if (branch == "kill") _target.SetCurrentHp(1);
        _target.display_name = "冻雾爆 · 中心目标";
        _target.attribute_snapshot.SetValue("willpower", 10);
        _units = new()
        {
            _actor, _target,
            Unit("rime_outer", "enemy", _aim + Vector2I.One, "battle.unit.player.warrior", 200),
            Unit("rime_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 200),
        };
        if (branch == "interrupted")
        {
            _actor.SetCurrentHp(1);
            _units.Add(Unit("rime_interrupt_ally", "player", _actor.GetAnchorCoord() + Vector2I.Down * 2,
                "battle.unit.player.archer", 200));
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "rime_burst_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "rime_interrupt_bow",
                weapon_profile_type_id = "rime_interrupt_bow", weapon_family = "bow",
                weapon_range_type = "ranged", weapon_current_grip = "two_handed",
                weapon_attack_range = 5, weapon_uses_two_hands = true,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_physical_damage_tag = "physical_pierce",
            });
            _target.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = readiness.CombatProfile.SpellReaction.ReadinessStatusId,
                source_unit_id = _target.unit_id, source_skill_id = readiness.SkillId,
                source_skill_level = 3, stacks = 1, power = 1,
            });
        }
        if (branch == "shield")
            _target.ReplaceShieldStateTyped(100, 100, 100, "rime_capture_shield", _target.unit_id, "test");
        if (branch == "height")
        {
            _state.GetCell(_aim).SetBaseHeight(7);
            _state.GetCell(_aim + Vector2I.One).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "rime_barrier", ProfileId = "rime_barrier",
                DisplayName = "冻雾测试屏障", SourceUnitId = "other",
                AnchorCoord = _aim + direction, RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "rime_layer", DisplayName = "屏障" },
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
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(), new FixedHitResolver(10));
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
        BattlePresentationTestFraming.Fit(Board, _units
            .Where(unit => unit.unit_id != "rime_sentinel")
            .Select(unit => (Token(unit.unit_id), Vector2.Zero)).ToArray());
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
        _test.True(result.Ok && Player != null, branch + " starts typed rime-burst playback");
        if (Player == null)
            throw new InvalidOperationException(branch + $": no rime player; command={result.Ok}, reason={result.Message}");
        BattleRimeBurstPresentationPlayer player = Player;
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationTestFraming.FitGround(Board, fact, 320);
        _test.Eq(fact.Style, BattleGroundPresentationStyle.RimeBurst,
            "formal command publishes typed rime-burst facts");
        _test.Eq(fact.OriginalTargetCoord, _aim, "rime is centered on the selected target origin");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East),
            "four-direction cast pose faces the actual target");
        _test.True(player.UsesAttackPoses, "mage uses authored cast poses");
        _test.True(!fact.Released || player.DurationSeconds >= player.ContactTime,
            "released contact lies inside the playback duration");
        _test.Eq(player.GroundEffectCount, fact.Released ? fact.AllowedCells.Count : 0,
            "one decorative cell effect is created only for each allowed cell");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "blocked cells never receive decorative rime");
        _test.Eq(fact.Targets.Select(target => target.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "decorative fog curls do not create repeated target settlement");
        foreach (BattleGroundImpactTarget target in fact.Targets)
            _test.Eq(target.AppliedStatusIds.Count, 0,
                "rime burst never fabricates frozen or slow status");
        if (branch == "low_level")
            _test.True(fact.RawCells.All(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                Math.Abs(cell.Coord.Y - _aim.Y)) <= 1),
                "level zero keeps the production radius-one footprint");
        if (branch == "normal")
            _test.True(fact.RawCells.All(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                Math.Abs(cell.Coord.Y - _aim.Y)) <= 1),
                "level seven keeps the production radius-one footprint");
        if (branch == "near")
            _test.Eq((fact.TargetCoord - fact.SourceBefore.Anchor).Length(), 2f,
                "near-distance cast uses the selected two-cell origin");
        if (branch == "far")
            _test.Eq((fact.TargetCoord - fact.SourceBefore.Anchor).Length(), 5f,
                "far-distance cast uses the selected five-cell origin");
        if (branch == "height")
            _test.True(fact.AllowedCells.Any(cell => cell.Height == 7)
                && fact.AllowedCells.Any(cell => cell.Height == 2),
                "allowed-cell facts retain high and low terrain");
        if (branch == "barrier")
            _test.True(fact.BarrierContacts.Count > 0 && fact.BlockedCells.Count > 0
                && fact.AllowedCells.Count < fact.RawCells.Count,
                "actual barrier facts clip rime cells");
        if (branch == "interrupted")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted,
                "real disrupting-arrow reaction publishes an interrupted fact");
            _test.False(_actor.IsAlive(), "interruption comes from the committed reaction kill");
            _test.Eq(fact.Targets.Count, 0, "interrupted cast creates no false target impacts");
            _test.Eq(fact.RawCells.Count, 0, "interrupted cast creates no false rime area");
        }
        else
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released,
                "normal branches release the authored ground impact");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");

        bool sawContact = false;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_RIME_BURST_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        string stem = $"{branch}_{player.CastFacing}";
        var capturedStages = new HashSet<string>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "stalled" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200",
                    "health stays at the pre-contact value before rime contact");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "the unique contact applies every committed target once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text,
                    $"{_target.GetCurrentHp()}/200", "contact synchronizes committed health");
                AssertTerrainFieldsMatch(fact, "contact");
                _test.True(Board._controller.AdvanceTerrainFieldVisuals(.025),
                    "the committed rime field remains independently animatable after contact");
                foreach (BattleGroundImpactTarget target in fact.Targets)
                {
                    var caption = Board.FindChild("RimeBurstResult" + target.TargetBefore.UnitId,
                        true, false) as BattleDamageCaption;
                    _test.False(caption?.GetNodeOrNull<Label>("Details")?.Text.Contains("减速") == true,
                        "rime damage caption does not claim the removed slow status");
                }
                if (fact.BarrierContacts.Count > 0)
                    _test.Eq(Board.FindChildren("RimeBurstBarrier*", recursive: true, owned: false)
                        .OfType<BattleDamageCaption>().Count(),
                        fact.BarrierContacts.Select(contact => contact.BarrierId).Distinct().Count(),
                        "each barrier displays one block caption");
                BattlePresentationTestFraming.CheckCaptions(_test, Board);
            }
            string stage = !player.ImpactApplied
                ? (_elapsedStage(player, "charge")) : frame < 56 ? "contact" : "recovery";
            if (capturedStages.Add(stage)) await Capture(stem + "_" + stage);
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "cancel_pre" && frame == 1) Panel.CancelPresentationPlayback();
            if (branch == "cancel_post" && player.ImpactApplied) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "playback completes or cancellation ends it");
        if (fact.Released)
        {
            AssertTerrainFieldsMatch(fact, "completion");
            _test.True(Board._controller.AdvanceTerrainFieldVisuals(.025),
                "the persistent rime field advances after the short action releases its gate");
        }
        _test.Eq(_state.timeline.current_tu, tu, "animation never advances battle TU");
        _test.Eq(TemporaryEffects(Board), 0, "temporary rime, mist, captions, and audio are cleared");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post")
            _test.True(sawContact, "every released branch reaches its unique contact");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]),
                "rime presentation never displaces units");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/200",
                "completion and cancellation restore final committed health");
        }
        await Capture(stem + "_finished");
        if (fact.Released && branch == "normal" && direction == Vector2I.Right)
            await VerifyPersistentFieldRebuild(fact, sequence);
        ConsoleProcessOutput.WriteStandard("Rime burst scene case completed: " + stem);
    }

    private static string _elapsedStage(BattleRimeBurstPresentationPlayer player, string fallback) =>
        player.Stage == BattleActionPresentationStage.Strike ? "surge" : fallback;

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());

    private void AssertTerrainFieldsMatch(BattleGroundImpactPresentation fact, string phase)
    {
        int fields = fact.TerrainFieldsAfter.Count(field => field.RemainingTu > 0 && field.Cells.Count > 0);
        int cells = fact.TerrainFieldsAfter.Where(field => field.RemainingTu > 0)
            .Sum(field => field.Cells.Count);
        _test.Eq(Board._controller.PersistentTerrainFieldCount, fields,
            $"{phase}: board field count matches committed terrain facts");
        _test.Eq(Board._controller.PersistentTerrainCellCount, cells,
            $"{phase}: board field cells match committed terrain facts");
    }

    private async Task VerifyPersistentFieldRebuild(
        BattleGroundImpactPresentation fact,
        bool sequence
    )
    {
        int tu = _state.timeline.current_tu;
        for (int frame = 0; frame < 40; frame++)
        {
            _test.True(Board._controller.AdvanceTerrainFieldVisuals(.025),
                "the completed rime field keeps advancing outside the action queue");
            await _wait.NextFrameAsync();
            if (sequence) await Capture($"sequence_field_{frame:D3}");
        }
        _test.False(Panel.IsPresentationPlaying,
            "the persistent rime field does not occupy the action presentation gate");
        _test.Eq(_state.timeline.current_tu, tu,
            "advancing persistent rime visuals never advances battle TU");

        IReadOnlyList<BattleTerrainFieldVisualSnapshot> committed =
            BattleTerrainFieldVisualSnapshotCapture.CaptureAll(_state);
        int expectedFields = committed.Count(field => field.RemainingTu > 0 && field.Cells.Count > 0);
        int expectedCells = committed.Where(field => field.RemainingTu > 0)
            .Sum(field => field.Cells.Count);
        BattleTerrainFieldVisualSnapshot field = committed.Single(snapshot =>
            snapshot.Kind == BattleTerrainFieldVisualKind.Rime
            && snapshot.SourceUnitId == _actor.unit_id
            && snapshot.SourceSkillId == SkillId);
        Vector2I hoverCoord = field.Cells
            .Select(cell => cell.Coord)
            .First(coord => _state.GetCell(coord)?.occupant_unit_id == "");

        Panel.HideBattle();
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 0,
            "HideBattle disposes every active rime field renderer");
        _test.Eq(Board._controller.PersistentTerrainCellCount, 0,
            "HideBattle disposes every active rime field cell renderer");

        await RenderBoard();
        _test.Eq(Board._controller.PersistentTerrainFieldCount, expectedFields,
            "RenderFromRuntime rebuilds the exact active rime field count");
        _test.Eq(Board._controller.PersistentTerrainCellCount, expectedCells,
            "RenderFromRuntime rebuilds the exact active rime field cell count");
        Panel.UpdateHoverPreview(_state, hoverCoord, Array.Empty<Vector2I>(), "", "");
        Label terrainLabel = Panel.hover_overlay?.FindChild(
            "TerrainFieldLabel", recursive: true, owned: false) as Label;
        _test.True(terrainLabel?.Text.Contains(
                $"剩余{field.RemainingTu}TU", StringComparison.Ordinal) == true,
            "rebuilt rime hover retains the committed remaining TU");
        await Capture("normal_right_field_restored");
        Panel.ClearHoverPreview();
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord, string sprite, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 3, hp);
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("action_points", 3);
        return unit;
    }

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("RimeBurst", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_RIME_BURST_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native rime capture");
    }

    private sealed partial class SaveResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal SaveResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source,
            BattleUnitState target, IEnumerable<CombatEffectDefinition> effects,
            DamageResolutionContext context) => base.ResolveEffects(source, target, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { _roll }));
    }
}
