using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> delta -> board -> sandstorm player.
// Captures use the production renderer; this is not a production-main application E2E.
public partial class run_sandstorm_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_sandstorm";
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
    private BattleSandstormPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleSandstormPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_sandstorm_presentation/{Guid.NewGuid():N}";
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

            if (Environment.GetEnvironmentVariable("MAGIC_SANDSTORM_BRANCHES_ONLY") != "1")
                foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_SANDSTORM_DIRECTIONS_ONLY") != "1")
                foreach (string branch in new[] { "low_level", "near", "far", "height", "save", "shield", "kill",
                    "barrier", "interrupted", "cancel_pre", "cancel_post", "stalled" })
                    await Playback(branch, Vector2I.Right);
        }
        catch (Exception exception) { _test.Fail("Sandstorm presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Sandstorm presentation regression"));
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
        _actor = Unit("sandstorm_actor", "player", _aim - direction * distance, "battle.unit.player.mage", 200);
        _actor.display_name = "沙暴术 · 施法者";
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
        _target = Unit("sandstorm_target", "enemy", _aim, "battle.unit.player.shield_warrior", 200);
        if (branch == "kill") _target.SetCurrentHp(1);
        _target.display_name = "沙暴术 · 中心目标";
        _target.attribute_snapshot.SetValue("willpower", 10);
        _units = new()
        {
            _actor, _target,
            Unit("sandstorm_outer", "enemy", _aim + Vector2I.One * 2, "battle.unit.player.warrior", 200),
            Unit("sandstorm_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 200),
        };
        if (branch == "interrupted")
        {
            _actor.SetCurrentHp(1);
            _units.Add(Unit("sandstorm_interrupt_ally", "player", _actor.GetAnchorCoord() + Vector2I.Down * 2,
                "battle.unit.player.archer", 200));
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "sandstorm_pike_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "sandstorm_interrupt_bow",
                weapon_profile_type_id = "sandstorm_interrupt_bow", weapon_family = "bow",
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
            _target.ReplaceShieldStateTyped(100, 100, 100, "sandstorm_capture_shield", _target.unit_id, "test");
        if (branch == "height")
        {
            _state.GetCell(_aim).SetBaseHeight(7);
            _state.GetCell(_aim + Vector2I.One * 2).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "sandstorm_barrier", ProfileId = "sandstorm_barrier",
                DisplayName = "沙暴测试屏障", SourceUnitId = "other",
                AnchorCoord = _aim + direction, RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "sandstorm_layer", DisplayName = "屏障" },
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
            .Where(unit => unit.unit_id != "sandstorm_sentinel")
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
        _test.True(result.Ok && Player != null, branch + " starts typed sandstorm-storm playback");
        if (Player == null)
            throw new InvalidOperationException(branch + $": no sandstorm player; command={result.Ok}, reason={result.Message}");
        BattleSandstormPresentationPlayer player = Player;
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationTestFraming.FitGround(Board, fact, 320);
        _test.Eq(fact.Style, BattleGroundPresentationStyle.Sandstorm,
            "formal command publishes typed sandstorm-storm facts");
        _test.Eq(fact.OriginalTargetCoord, _aim, "sandstorm is centered on the selected target origin");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East),
            "four-direction cast pose faces the actual target");
        _test.True(player.UsesAttackPoses, "mage uses authored cast poses");
        _test.True(!fact.Released || player.DurationSeconds >= player.ContactTime,
            "released contact lies inside the playback duration");
        _test.Eq(player.UsesSandShader, fact.Released && fact.AllowedCells.Count > 0,
            "released visible sand owns the shader volume only while allowed cells exist");
        _test.Eq(player.GroundEffectCount, fact.Released ? fact.AllowedCells.Count : 0,
            "one decorative cell effect is created only for each allowed cell");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "blocked cells never receive decorative sand or gravel");
        _test.Eq(fact.Targets.Select(target => target.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "multiple stones do not create repeated target settlement");
        foreach (BattleGroundImpactTarget target in fact.Targets)
        {
            _test.False(target.AppliedStatusIds.Contains((StringName)"blinded"),
                "the visual never fabricates the description-only blinded status");
            _test.False(target.AppliedStatusIds.Contains((StringName)"marked"),
                "the redesigned sandstorm never fabricates the removed marked status");
            _test.True(target.DamagePresentation.Components.All(component =>
                    component.Kind == DamageTagKind.PhysicalSlash),
                "captions preserve committed physical-slash damage typing");
        }
        if (branch == "low_level")
            _test.Eq(fact.RawCells.Max(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                Math.Abs(cell.Coord.Y - _aim.Y))), 2,
                "level zero keeps the production radius-two footprint");
        if (branch == "normal")
            _test.Eq(fact.RawCells.Max(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                Math.Abs(cell.Coord.Y - _aim.Y))), 3,
                "level seven keeps the production radius-three footprint");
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
                "actual barrier facts clip sandstorm cells");
        if (branch == "interrupted")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted,
                "real disrupting-arrow reaction publishes an interrupted fact");
            _test.False(_actor.IsAlive(), "interruption comes from the committed reaction kill");
            _test.Eq(fact.Targets.Count, 0, "interrupted cast creates no false target impacts");
            _test.Eq(fact.RawCells.Count, 0, "interrupted cast creates no false sandstorm area");
        }
        else
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released,
                "normal branches release the authored ground impact");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");

        bool sawContact = false;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_SANDSTORM_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        string stem = $"{branch}_{player.CastFacing}";
        var capturedStages = new HashSet<string>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "stalled" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200",
                    "health stays at the pre-contact value while sandstorm falls");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "the unique contact applies every committed target once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text,
                    $"{_target.GetCurrentHp()}/200", "contact synchronizes committed health");
                _test.True(Token(_target.unit_id).TokenHealthText()?.Visible == true,
                    "low sand curtain keeps the target health bar readable at contact");
                _test.False(fact.Targets.Any(target =>
                        target.AppliedStatusIds.Contains((StringName)"blinded")),
                    "contact feedback does not turn the obsolete description into runtime truth");
                AssertTerrainFieldsMatch(fact, "contact");
                _test.True(Board._controller.AdvanceTerrainFieldVisuals(.025),
                    "the committed sand field remains independently animatable after contact");
                foreach (BattleGroundImpactTarget target in fact.Targets)
                {
                    var caption = Board.FindChild("SandstormResult" + target.TargetBefore.UnitId,
                        true, false) as BattleDamageCaption;
                    _test.False(caption?.GetNodeOrNull<Label>("Details")?.Text.Contains("标记") == true,
                        "sandstorm caption does not claim the removed marked status");
                }
                if (fact.BarrierContacts.Count > 0)
                    _test.Eq(Board.FindChildren("SandstormBarrier*", recursive: true, owned: false)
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
                "the persistent sand field advances after the short action releases its gate");
            _test.False(Panel.IsPresentationPlaying,
                "a long-lived sand field does not occupy the short-action presentation gate");
        }
        _test.Eq(_state.timeline.current_tu, tu, "animation never advances battle TU");
        _test.Eq(TemporaryEffects(Board), 0, "temporary dust, gravel, captions, shader borrowers, and audio are cleared");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post")
            _test.True(sawContact, "every released branch reaches its unique contact");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]),
                "sandstorm presentation never displaces units");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/200",
                "completion and cancellation restore final committed health");
        }
        await Capture(stem + "_finished");
        if (fact.Released && branch == "normal" && direction == Vector2I.Right)
            await VerifyPersistentFieldExpiry(fact, sequence);
        ConsoleProcessOutput.WriteStandard("Sandstorm scene case completed: " + stem);
    }

    private static string _elapsedStage(BattleSandstormPresentationPlayer player, string fallback) =>
        player.Stage == BattleActionPresentationStage.Strike ? "rise" : fallback;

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

    private async Task VerifyPersistentFieldExpiry(BattleGroundImpactPresentation fact, bool sequence)
    {
        for (int frame = 0; frame < 60; frame++)
        {
            Panel._Process(.025);
            await _wait.NextFrameAsync();
            if (sequence) await Capture($"sequence_field_{frame:D3}");
        }
        _test.False(Panel.IsPresentationPlaying,
            "the recorded persistent sand phase stays outside the action queue");

        await VerifyPersistentFieldRebuild();

        Vector2I fieldHoverCoord = fact.TerrainFieldsAfter
            .SelectMany(field => field.Cells)
            .Select(cell => cell.Coord)
            .First(coord => _state.GetCell(coord)?.occupant_unit_id == "");
        Panel.UpdateHoverPreview(
            _state,
            fieldHoverCoord,
            Array.Empty<Vector2I>(),
            "",
            ""
        );
        Label terrainFieldLabel = Panel.hover_overlay?.FindChild(
            "TerrainFieldLabel",
            recursive: true,
            owned: false
        ) as Label;
        _test.True(Panel.hover_overlay?.Visible == true,
            "hovering an empty persistent-sand cell opens the terrain information panel");
        _test.True(terrainFieldLabel?.Text.Contains("剩余", StringComparison.Ordinal) == true,
            "empty-cell terrain hover exposes the committed remaining TU");
        _test.True(terrainFieldLabel?.Text.Contains("双方", StringComparison.Ordinal) == true,
            "empty-cell terrain hover states that both factions are affected");
        await Capture("normal_right_field_hover");
        Panel.ClearHoverPreview();

        await VerifySameSourceReplayAndBlockedReplay(sequence);
        await VerifyRangedAttackThroughPersistentSand(sequence);

        int remainingTu = fact.TerrainFieldsAfter.Max(field => field.RemainingTu);
        _state.PhaseKind = BattlePhaseKind.TimelineRunning;
        _state.active_unit_id = "";
        _state.timeline.ready_unit_ids.Clear();
        foreach (BattleUnitState unit in _state.Units())
            unit?.SetActionThresholdTyped(1000000);
        RuntimeCommandResult tick = Runtime.CommandBattleTickTyped(
            remainingTu / _state.timeline.tu_per_tick + 2);
        _test.True(tick.Ok, "formal battle ticks expire the committed sand field");

        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 0,
            "snapshot sync removes the expired sand field from the active set");
        _test.Eq(Board._controller.PersistentTerrainCellCount, 0,
            "snapshot sync removes every expired sand cell from the active set");
        bool retiring = Board._controller.AdvanceTerrainFieldVisuals(0);
        for (int frame = 0; frame < 12; frame++)
        {
            Panel._Process(.05);
            await _wait.NextFrameAsync();
            if (sequence) await Capture($"sequence_expiry_{frame:D3}");
        }
        _test.True(retiring, "expired sand visuals fade through the persistent-field controller");
        _test.False(Board._controller.AdvanceTerrainFieldVisuals(.05),
            "expired sand visuals finish their bounded fade after synchronization");
        await Capture("normal_right_field_expired");
    }

    private async Task VerifyPersistentFieldRebuild()
    {
        IReadOnlyList<BattleTerrainFieldVisualSnapshot> committed =
            BattleTerrainFieldVisualSnapshotCapture.CaptureAll(_state);
        int expectedFields = committed.Count(field => field.RemainingTu > 0 && field.Cells.Count > 0);
        int expectedCells = committed.Where(field => field.RemainingTu > 0)
            .Sum(field => field.Cells.Count);
        BattleTerrainFieldVisualSnapshot sand = committed.Single(field =>
            field.Kind == BattleTerrainFieldVisualKind.Sand
            && field.SourceUnitId == _actor.unit_id
            && field.SourceSkillId == SkillId);
        Vector2I hoverCoord = sand.Cells
            .Select(cell => cell.Coord)
            .First(coord => _state.GetCell(coord)?.occupant_unit_id == "");

        Panel.HideBattle();
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 0,
            "HideBattle disposes every active sand field renderer");
        _test.Eq(Board._controller.PersistentTerrainCellCount, 0,
            "HideBattle disposes every active sand field cell renderer");

        await RenderBoard();
        _test.Eq(Board._controller.PersistentTerrainFieldCount, expectedFields,
            "RenderFromRuntime rebuilds the exact active sand field count");
        _test.Eq(Board._controller.PersistentTerrainCellCount, expectedCells,
            "RenderFromRuntime rebuilds the exact active sand field cell count");
        Panel.UpdateHoverPreview(_state, hoverCoord, Array.Empty<Vector2I>(), "", "");
        Label terrainLabel = Panel.hover_overlay?.FindChild(
            "TerrainFieldLabel", recursive: true, owned: false) as Label;
        _test.True(terrainLabel?.Text.Contains(
                $"剩余{sand.RemainingTu}TU", StringComparison.Ordinal) == true,
            "rebuilt sand hover retains the committed remaining TU");
        await Capture("normal_right_field_restored");
        Panel.ClearHoverPreview();
    }

    private async Task VerifySameSourceReplayAndBlockedReplay(bool sequence)
    {
        BattleTerrainFieldVisualSnapshot original = RequireActiveSandField();
        Vector2I replayAim = _aim + Vector2I.Up * 2;
        PrepareSandstormReplay();
        BattleCommand replay = SandstormCommand(replayAim);
        BattlePreview replayPreview = _world._runtime_proxy.PreviewBattleCommand(replay);
        _test.True(replayPreview.allowed,
            "same-source sandstorm replay remains legal after fixture restores turn resources");
        RuntimeCommandResult replayResult = _world._runtime_proxy.IssueBattleCommand(replay);
        _test.True(replayResult.Ok,
            "same-source sandstorm replacement uses the formal production command");
        BattleGroundImpactPresentation replayFact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(.025);
            await _wait.NextFrameAsync();
            if (sequence) await Capture($"sequence_recast_{frame:D3}");
        }
        _test.False(Panel.IsPresentationPlaying,
            "same-source replacement releases the short action gate");
        BattleTerrainFieldVisualSnapshot replaced = RequireActiveSandField();
        _test.True(replaced.InstanceId != original.InstanceId,
            "effective same-source replay publishes a new field instance");
        _test.True(replaced.Cells.Select(cell => cell.Coord).SequenceEqual(
                replayFact.TerrainFieldsAfter.Single(field =>
                    field.InstanceId == replaced.InstanceId).Cells.Select(cell => cell.Coord)),
            "same-source replay renderer uses the committed replacement cells");
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 1,
            "same-source replay replaces instead of stacking a second sand field");
        _test.Eq(Board._controller.PersistentTerrainCellCount, replaced.Cells.Count,
            "same-source replay removes all old rendered cells");
        await Capture("normal_right_same_source_recast");

        Vector2I blockedAim = _aim + Vector2I.Down * 2;
        _state.ReplaceLayeredBarrierFieldsTyped(BuildFullBlockBarriers(blockedAim));
        _state.MarkRuntimeEdgesDirty();
        PrepareSandstormReplay();
        BattleTerrainFieldVisualSnapshot beforeBlocked = RequireActiveSandField();
        BattleCommand blocked = SandstormCommand(blockedAim);
        BattlePreview blockedPreview = _world._runtime_proxy.PreviewBattleCommand(blocked);
        RuntimeCommandResult blockedResult = _world._runtime_proxy.IssueBattleCommand(blocked);
        if (!blockedPreview.allowed)
        {
            _test.False(blockedResult.Ok,
                "a legality-rejected fully blocked replay remains rejected at execution");
            _test.False(Panel.IsPresentationPlaying,
                "a rejected fully blocked replay creates no false action presentation");
        }
        else
        {
            _test.True(blockedResult.Ok,
                "a legal fully blocked replay still runs through the production command");
            BattleGroundImpactPresentation blockedFact = Runtime
                .GetLastCommandBattlePresentationDelta()
                .Presentations<BattleGroundImpactPresentation>().Single();
            _test.True(blockedFact.AllowedCells.Count == 0,
                "the fully covered replay commits no unblocked sand cells");
            for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
            {
                Panel._Process(.025);
                await _wait.NextFrameAsync();
                if (sequence) await Capture($"sequence_blocked_recast_{frame:D3}");
            }
        }
        BattleTerrainFieldVisualSnapshot afterBlocked = RequireActiveSandField();
        AssertSameField(beforeBlocked, afterBlocked,
            "fully blocked or rejected replay preserves the existing sand field");
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 1,
            "fully blocked or rejected replay keeps exactly one active sand field");
        _test.Eq(Board._controller.PersistentTerrainCellCount, beforeBlocked.Cells.Count,
            "fully blocked or rejected replay keeps every old rendered sand cell");
        await Capture("normal_right_blocked_recast_preserves_field");

        _state.ReplaceLayeredBarrierFieldsTyped(
            Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>()
        );
        _state.MarkRuntimeEdgesDirty();
        Runtime.RefreshBattleRuntimeState();
        await RenderBoard();
    }

    private void PrepareSandstormReplay()
    {
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, 7);
        _actor.SetCooldownTyped(SkillId, 0);
        _actor.ResetTurnStateForTurnStartTyped();
        _actor.SetCurrentAp(3);
        _actor.SetCurrentMp(400);
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.RefreshBattleRuntimeState();
    }

    private BattleCommand SandstormCommand(Vector2I targetCoord) => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = _actor.unit_id,
        skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
        target_coord = targetCoord,
    };

    private BattleTerrainFieldVisualSnapshot RequireActiveSandField()
    {
        IReadOnlyList<BattleTerrainFieldVisualSnapshot> fields =
            BattleTerrainFieldVisualSnapshotCapture.CaptureAll(_state);
        BattleTerrainFieldVisualSnapshot[] owned = fields.Where(field =>
            field.Kind == BattleTerrainFieldVisualKind.Sand
            && field.SourceUnitId == _actor.unit_id
            && field.SourceSkillId == SkillId).ToArray();
        _test.Eq(owned.Length, 1,
            "the sandstorm source owns exactly one effective persistent field");
        return owned.Single();
    }

    private void AssertSameField(
        BattleTerrainFieldVisualSnapshot expected,
        BattleTerrainFieldVisualSnapshot actual,
        string label
    )
    {
        _test.Eq(actual.InstanceId, expected.InstanceId, label + "：实例ID");
        _test.Eq(actual.RemainingTu, expected.RemainingTu, label + "：剩余TU");
        _test.True(expected.Cells.Select(cell => cell.Coord)
                .SequenceEqual(actual.Cells.Select(cell => cell.Coord)),
            label + "：有效格");
    }

    private List<KeyValuePair<StringName, BattleBarrierInstanceState>> BuildFullBlockBarriers(
        Vector2I center
    )
    {
        var fields = new List<KeyValuePair<StringName, BattleBarrierInstanceState>>();
        for (int y = -3; y <= 3; y++)
        for (int x = -3; x <= 3; x++)
        {
            Vector2I coord = center + new Vector2I(x, y);
            if (!_state.ContainsCell(coord))
                continue;
            StringName id = $"sand_full_block_{coord.X}_{coord.Y}";
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = id,
                ProfileId = "sand_full_block",
                DisplayName = "全域投射屏障",
                SourceUnitId = "other",
                AnchorCoord = coord,
                RadiusCells = 0,
                AreaPattern = "radius",
                RemainingTu = 100,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState
                {
                    LayerId = $"sand_full_block_layer_{coord.X}_{coord.Y}",
                    DisplayName = "屏障",
                },
            });
            fields.Add(new KeyValuePair<StringName, BattleBarrierInstanceState>(id, barrier));
        }
        return fields;
    }

    private async Task VerifyRangedAttackThroughPersistentSand(bool sequence)
    {
        const string shotSkillId = "archer_aimed_shot";
        ConfigureRangedAttacker(_actor, shotSkillId);
        ConfigureRangedAttacker(_target, shotSkillId);
        BattleTestFixture.ConfigureHitResolverForTests(
            Runtime.GetBattleRuntime(),
            new FixedHitResolver(10)
        );

        BattleCommand friendlyCommand = RangedCommand(_actor, _target, shotSkillId);
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.RefreshBattleRuntimeState();
        RuntimeCommandResult selected = Runtime.CommandBattleSelectSkillTyped(0);
        _test.True(selected.Ok, "the player selects the ranged skill through the formal slot command: " + selected.Message);
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
        _test.Eq(((IGameRuntimeBattleSelectionPort)Runtime).GetSelectedSkillId(), new StringName(shotSkillId),
            "the formal player selection survives the HUD refresh");
        BattlePreview friendlyPreview = _world._runtime_proxy.PreviewBattleCommand(friendlyCommand);
        _test.True(friendlyPreview.allowed,
            "the friendly ranged preview remains legal through persistent sand");
        BattleTerrainAttackDisadvantageContribution friendlyContribution =
            friendlyPreview.hit_preview?.TerrainAttackDisadvantageTyped;
        _test.True(friendlyContribution != null && friendlyContribution.AffectedRayCells.Count > 0,
            "the friendly attack ray receives the authoritative sand contribution");

        BattlePreview hoverPreview = Panel.UpdateHoverPreview(
            _state,
            _target.GetAnchorCoord(),
            new[] { _target.GetAnchorCoord() },
            shotSkillId,
            ""
        );
        _test.True(hoverPreview?.hit_preview?.TerrainAttackDisadvantageTyped != null,
            "player hover preview preserves the same terrain contribution");
        int previewCellCount = Board.FindChildren(
            "SandInterferencePreview*",
            recursive: true,
            owned: false
        ).Count;
        _test.Eq(previewCellCount, friendlyContribution?.AffectedRayCells.Count ?? 0,
            "player hover draws one sand-colored outline for each affected ray cell");
        await Capture("normal_right_ray_preview");
        Panel.ClearHoverPreview();

        BattleCommand enemyCommand = RangedCommand(_target, _actor, shotSkillId);
        _state.active_unit_id = _target.unit_id;
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_target.GetAnchorCoord());
        Runtime.RefreshBattleRuntimeState();
        Panel.SetProcess(true);
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
        BattlePreview enemyPreview = _world._runtime_proxy.PreviewBattleCommand(enemyCommand);
        _test.True(enemyPreview.allowed,
            "the enemy ranged preview remains legal through persistent sand");
        BattleTerrainAttackDisadvantageContribution contribution =
            enemyPreview.hit_preview?.TerrainAttackDisadvantageTyped;
        _test.True(contribution != null && contribution.AffectedRayCells.Count > 0,
            "the enemy attack ray returns the committed sand cells from policy");

        int hpBefore = _actor.GetCurrentHp();
        RuntimeCommandResult issued = _world._runtime_proxy.IssueBattleCommand(enemyCommand);
        _test.True(issued.Ok, "the enemy performs a real ranged attack through sand");
        BattleRangedShotPresentation shot = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleRangedShotPresentation>()
            .SingleOrDefault();
        _test.True(shot != null, "the real ranged command publishes one frozen shot fact");
        if (shot != null)
        {
            _test.Eq(shot.SourceBefore.UnitId, _target.unit_id,
                "the shot fact retains the enemy attacker");
            _test.Eq(shot.TargetBefore.UnitId, _actor.unit_id,
                "the shot fact retains the friendly target");
            _test.True(shot.Hit,
                "the fixed hit resolver commits a hit instead of inferring one from the HUD");
            _test.Eq(_actor.GetCurrentHp(), hpBefore - shot.Damage,
                "the committed target HP matches the frozen ranged-shot damage");
        }
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(.025);
            await _wait.NextFrameAsync();
            if (sequence) await Capture($"sequence_shot_{frame:D3}");
        }
        _test.False(Panel.IsPresentationPlaying,
            "the real ranged shot releases its action gate while the sand field persists");
        _test.True(Board._controller.PersistentTerrainFieldCount > 0,
            "the real shot does not consume the persistent sand field");
    }

    private static BattleCommand RangedCommand(
        BattleUnitState source,
        BattleUnitState target,
        StringName skillId
    ) => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = source.unit_id,
        skill_id = skillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
        target_unit_id = target.unit_id,
        target_coord = target.GetAnchorCoord(),
    };

    private static void ConfigureRangedAttacker(BattleUnitState unit, StringName skillId)
    {
        unit.control_mode = "manual";
        unit.SetCurrentAp(3);
        unit.SetKnownActiveSkillIds(new[] { skillId });
        unit.SetKnownSkillLevelTyped(skillId, 0, preserveZero: true);
        unit.attribute_snapshot.SetValue("stamina_max", 200);
        unit.attribute_snapshot.SetValue("agility", 14);
        unit.attribute_snapshot.SetValue("perception", 14);
        unit.attribute_snapshot.SetValue("proficiency_bonus", 2);
        unit.UnlockCombatResource("stamina");
        unit.SetCurrentStamina(200);
        unit.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped",
            weapon_item_id = $"{unit.unit_id}_sand_test_bow",
            weapon_profile_type_id = "shortbow",
            weapon_family = "bow",
            weapon_range_type = "ranged",
            weapon_attack_range = 8,
            weapon_current_grip = "one_handed",
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
            weapon_physical_damage_tag = "physical_pierce",
        });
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
        int count = node.Name.ToString().StartsWith("Sandstorm", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_SANDSTORM_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        // As in the storm-call capture, flush even when the terminal canvas is static.
        await _wait.NextFrameAsync();
        RenderingServer.ForceDraw();
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native sandstorm capture");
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
