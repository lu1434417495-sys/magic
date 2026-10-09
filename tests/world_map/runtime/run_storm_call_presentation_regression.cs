using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> delta -> board -> storm player.
// Captures use the production renderer; this is not a production-main application E2E.
public partial class run_storm_call_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_storm_call";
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
    private BattleStormCallPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleStormCallPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_storm_call_presentation/{Guid.NewGuid():N}";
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

            if (Environment.GetEnvironmentVariable("MAGIC_STORM_CALL_BRANCHES_ONLY") != "1")
                foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_STORM_CALL_DIRECTIONS_ONLY") != "1")
                foreach (string branch in new[] { "level0", "near", "far", "height", "save", "shield", "kill",
                    "barrier", "center_barrier", "interrupted", "cancel_pre", "cancel_post", "stalled" })
                    await Playback(branch, Vector2I.Right);
        }
        catch (Exception exception) { _test.Fail("Storm call presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Storm call presentation regression"));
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
        _actor = Unit("storm_actor", "player", _aim - direction * distance, "battle.unit.player.mage", 200);
        _actor.display_name = "唤雷术 · 施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch == "level0" ? 0 : 7);
        _actor.attribute_snapshot.SetValue("mp_max", 400);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.SetCurrentMp(400);
        _target = Unit("storm_target", "enemy", _aim, "battle.unit.player.shield_warrior", 200);
        if (branch == "kill") _target.SetCurrentHp(1);
        _target.display_name = "唤雷术 · 中心目标";
        _target.attribute_snapshot.SetValue("willpower", 10);
        _units = new()
        {
            _actor, _target,
            Unit("storm_outer", "enemy", _aim + Vector2I.One * 2, "battle.unit.player.warrior", 200),
            Unit("storm_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 200),
        };
        if (branch == "interrupted")
        {
            _actor.SetCurrentHp(1);
            _units.Add(Unit("storm_interrupt_ally", "player", _actor.GetAnchorCoord() + Vector2I.Down * 2,
                "battle.unit.player.archer", 200));
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "storm_call_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "storm_interrupt_bow",
                weapon_profile_type_id = "storm_interrupt_bow", weapon_family = "bow",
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
            _target.ReplaceShieldStateTyped(100, 100, 100, "storm_capture_shield", _target.unit_id, "test");
        if (branch == "height")
        {
            _state.GetCell(_aim).SetBaseHeight(7);
            _state.GetCell(_aim + Vector2I.One * 2).SetBaseHeight(2);
        }
        if (branch is "barrier" or "center_barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "storm_barrier", ProfileId = "storm_barrier",
                DisplayName = "唤雷测试屏障", SourceUnitId = "other",
                AnchorCoord = branch == "center_barrier" ? _aim : _aim + direction,
                RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "storm_layer", DisplayName = "屏障" },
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
            .Where(unit => unit.unit_id != "storm_sentinel")
            .Select(unit => (Token(unit.unit_id), Vector2.Zero))
            .Append((Token(_target.unit_id), new Vector2(0, -180))).ToArray());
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
        _test.True(result.Ok && Player != null, branch + " starts typed storm-call playback");
        if (Player == null)
            throw new InvalidOperationException(branch + $": no storm player; command={result.Ok}, reason={result.Message}");
        BattleStormCallPresentationPlayer player = Player;
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationTestFraming.FitGround(Board, fact,
            Board._controller.PresentationTileWidth * 2.65f);
        _test.Eq(fact.Style, BattleGroundPresentationStyle.StormCall,
            "formal command publishes typed storm-call facts");
        _test.Eq(fact.OriginalTargetCoord, _aim, "storm is centered on the selected target origin");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East),
            "four-direction cast pose faces the actual target");
        _test.True(player.UsesAttackPoses, "mage uses authored cast poses");
        _test.True(!fact.Released || player.DurationSeconds >= player.ContactTime,
            "released contact lies inside the playback duration");
        _test.Eq(player.GroundEffectCount, fact.Released ? fact.AllowedCells.Count : 0,
            "one decorative cell effect is created only for each allowed cell");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "blocked cells never receive decorative storm");
        _test.Eq(fact.Targets.Select(target => target.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "decorative lightning branches do not create repeated target settlement");
        foreach (BattleGroundImpactTarget target in fact.Targets)
            _test.False(target.AppliedStatusIds.Contains((StringName)"slow"),
                "storm call never fabricates slow status");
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
        if (branch == "level0")
        {
            _test.True(fact.RawCells.All(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                    Math.Abs(cell.Coord.Y - _aim.Y)) <= 1),
                "level-zero storm keeps its authored radius-one area");
            _test.True(fact.Targets.All(target => !target.AppliedStatusIds.Contains((StringName)"shocked")),
                "level-zero storm does not fabricate the level-three shocked effect");
        }
        if (branch == "barrier")
            _test.True(fact.BarrierContacts.Count > 0 && fact.BlockedCells.Count > 0
                && fact.AllowedCells.Count < fact.RawCells.Count,
                "actual barrier facts clip storm cells");
        if (branch == "center_barrier")
        {
            _test.True(fact.BlockedCells.Any(cell => cell.Coord == fact.TargetCoord)
                && fact.AllowedCells.Count > 0, "center is blocked while part of the area remains allowed");
            Node2D trunk = Board.FindChild("StormCallTrunk", true, false) as Node2D;
            _test.True(trunk != null && fact.AllowedCells.Any(cell => trunk.Position.IsEqualApprox(
                Board._controller.PresentationGroundPosition(cell.Coord, cell.Height))),
                "main lightning lands only on a committed allowed ground cell");
            _test.Eq(_target.GetCurrentHp(), hpBefore, "blocked center takes no storm damage");
        }
        if (branch == "interrupted")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted,
                "real disrupting-arrow reaction publishes an interrupted fact");
            _test.False(_actor.IsAlive(), "interruption comes from the committed reaction kill");
            _test.Eq(fact.Targets.Count, 0, "interrupted cast creates no false target impacts");
            _test.Eq(fact.RawCells.Count, 0, "interrupted cast creates no false storm area");
        }
        else
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released,
                "normal branches release the authored ground impact");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");

        bool sawContact = false;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_STORM_CALL_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        string stem = $"{branch}_{player.CastFacing}";
        var capturedStages = new HashSet<string>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "stalled" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200",
                    "health stays at the pre-contact value while storm falls");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "the unique contact applies every committed target once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text,
                    $"{_target.GetCurrentHp()}/200", "contact synchronizes committed health");
                _test.False(Token(_target.unit_id).GetNodeOrNull("FrostShell") != null,
                    "lightning feedback does not fabricate a frost shell");
                foreach (BattleGroundImpactTarget target in fact.Targets)
                {
                    var caption = Board.FindChild("StormCallResult" + target.TargetBefore.UnitId,
                        true, false) as BattleDamageCaption;
                    bool shocked = target.AppliedStatusIds.Contains((StringName)"shocked")
                        && target.TargetAtImpact.IsAlive
                        && target.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "shocked") == true;
                    _test.Eq(caption?.GetNodeOrNull<Label>("Details")?.Text.Contains("感电") == true,
                        shocked, "shocked caption requires a committed surviving shocked state");
                }
                if (fact.BarrierContacts.Count > 0)
                    _test.Eq(Board.FindChildren("StormCallBarrier*", recursive: true, owned: false)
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
        _test.Eq(_state.timeline.current_tu, tu, "animation never advances battle TU");
        _test.Eq(TemporaryEffects(Board), 0, "temporary cloud, lightning, captions, and audio are cleared");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post")
            _test.True(sawContact, "every released branch reaches its unique contact");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]),
                "storm presentation never displaces units");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/200",
                "completion and cancellation restore final committed health");
        }
        await Capture(stem + "_finished");
        ConsoleProcessOutput.WriteStandard("Storm call scene case completed: " + stem);
    }

    private static string _elapsedStage(BattleStormCallPresentationPlayer player, string fallback) =>
        player.Stage == BattleActionPresentationStage.Strike ? "descent" : fallback;

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());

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
        int count = node.Name.ToString().StartsWith("StormCall", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_STORM_CALL_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        // A terminal still can have no dirty canvas after all effects are freed.
        // Flush the native viewport explicitly instead of waiting for another draw signal.
        await _wait.NextFrameAsync();
        RenderingServer.ForceDraw();
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native storm capture");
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
