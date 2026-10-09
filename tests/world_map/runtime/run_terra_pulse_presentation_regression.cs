using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> delta -> board ->
// terra-pulse player. Captures use the production renderer; this is not a
// production-main application E2E.
public partial class run_terra_pulse_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_terra_pulse";
    private readonly TestHarness _test = new();
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target, _ally;
    private List<BattleUnitState> _units;
    private Vector2I _aim, _direction;
    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;
    private BattleTerraPulsePresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleTerraPulsePresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_terra_pulse_presentation/{Guid.NewGuid():N}";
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
            await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false,
                600, "battle starts");
            _world.SetProcess(false);
            Runtime.CommandConfirmBattleStartTyped();
            _state = Runtime.GetBattleState();
            new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
            await _wait.FramesAsync(4);

            if (Environment.GetEnvironmentVariable("MAGIC_TERRA_PULSE_BRANCHES_ONLY") != "1")
                foreach (Vector2I direction in new[]
                    { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_TERRA_PULSE_DIRECTIONS_ONLY") != "1")
                foreach (string branch in new[]
                {
                    "level0", "height", "save", "shield", "kill", "barrier",
                    "fizzle", "empty", "cancel_pre", "cancel_post", "long_frame",
                })
                    await Playback(branch, Vector2I.Right);
        }
        catch (Exception exception)
        {
            _test.Fail("Terra Pulse presentation: " + exception);
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Terra Pulse presentation regression"));
        }
    }

    private void Prepare(string branch, Vector2I direction)
    {
        Panel.CancelPresentationPlayback();
        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4);
            cell.SetHeightOffset(0);
            cell.SetTerrain("land");
            cell.SetPassable(true);
            cell.ClearOccupant();
            cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear();
            cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(
            Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _direction = direction;
        _aim = new Vector2I(_state.map_size.X / 2, _state.map_size.Y / 2);
        Vector2I tangent = new(-direction.Y, direction.X);
        _actor = Unit("terra_actor", "player", _aim, "battle.unit.player.mage", 200);
        _actor.display_name = "地脉脉冲 · 施法者";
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

        _ally = Unit("terra_ally", "player", _aim - direction * 2,
            "battle.unit.player.archer", 200);
        _ally.display_name = "地脉脉冲 · 友军";
        _units = new List<BattleUnitState> { _actor, _ally };
        _target = null;
        if (branch != "empty")
        {
            _target = Unit("terra_target", "enemy", _aim + direction * 2,
                "battle.unit.player.shield_warrior", 200);
            _target.display_name = "地脉脉冲 · 主目标";
            _target.attribute_snapshot.SetValue("agility", 10);
            _target.attribute_snapshot.SetValue("constitution", 10);
            if (branch == "kill") _target.SetCurrentHp(1);
            _units.Add(_target);
            _units.Add(Unit("terra_outer", "enemy", _aim + tangent * 2,
                "battle.unit.player.warrior", 200));
        }
        _units.Add(Unit("terra_sentinel", "enemy", Vector2I.Zero,
            "battle.unit.player.archer", 200));

        if (branch == "fizzle")
        {
            _actor.SetCurrentHp(1);
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "terra_pulse_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "terra_interrupt_bow",
                weapon_profile_type_id = "terra_interrupt_bow",
                weapon_family = "bow",
                weapon_range_type = "ranged",
                weapon_current_grip = "two_handed",
                weapon_attack_range = 5,
                weapon_uses_two_hands = true,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_physical_damage_tag = "physical_pierce",
            });
            _target.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = readiness.CombatProfile.SpellReaction.ReadinessStatusId,
                source_unit_id = _target.unit_id,
                source_skill_id = readiness.SkillId,
                source_skill_level = 3,
                stacks = 1,
                power = 1,
            });
        }
        if (branch == "shield")
            _target.ReplaceShieldStateTyped(100, 100, 100, "terra_capture_shield",
                _target.unit_id, "test");
        if (branch == "height")
        {
            _state.GetCell(_target.GetAnchorCoord()).SetBaseHeight(7);
            BattleUnitState outer = _units.First(unit => unit.unit_id == "terra_outer");
            _state.GetCell(outer.GetAnchorCoord()).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "terra_barrier",
                ProfileId = "terra_barrier",
                DisplayName = "地脉脉冲测试屏障",
                SourceUnitId = "other",
                AnchorCoord = _aim + direction,
                RadiusCells = 0,
                AreaPattern = "radius",
                RemainingTu = 100,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "terra_layer", DisplayName = "屏障" },
            });
            _state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        }
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        BattleTestFixture.InstallUnits(_state,
            _units.Where(unit => unit.faction_id == "player").ToArray(),
            _units.Where(unit => unit.faction_id != "player").ToArray());
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime.GetBattleRuntime(),
            new SaveResolver(branch == "save" ? 20 : 1));
        BattleTestFixture.ConfigureHitResolverForTests(Runtime.GetBattleRuntime(),
            new FixedHitResolver(10));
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
            .Where(unit => unit.unit_id != "terra_sentinel")
            .Select(unit => (Token(unit.unit_id), Vector2.Zero)).ToArray());
        await _wait.FramesAsync(2);
        Panel.SetProcess(false);
    }

    private async Task Playback(string branch, Vector2I direction)
    {
        Prepare(branch, direction);
        await RenderBoard();
        var positions = _units.ToDictionary(unit => unit.unit_id, unit => Token(unit.unit_id).Position);
        var anchors = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetAnchorCoord());
        var heights = _state.Cells().ToDictionary(cell => cell.coord, cell => cell.current_height);
        int actorHpBefore = _actor.GetCurrentHp();
        int allyHpBefore = _ally.GetCurrentHp();
        int targetHpBefore = _target?.GetCurrentHp() ?? 0;
        int tu = _state.timeline.current_tu;
        RuntimeCommandResult result = _world._runtime_proxy.IssueBattleCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = _actor.unit_id,
            skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
            target_coord = _actor.GetAnchorCoord(),
        });
        _test.True(result.Ok && Player != null, branch + " starts typed terra-pulse playback");
        if (Player == null)
            throw new InvalidOperationException(branch
                + $": no terra player; command={result.Ok}, reason={result.Message}");
        BattleTerraPulsePresentationPlayer player = Player;
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationTestFraming.FitGround(Board, fact,
            Board._controller.PresentationTileWidth * 2.15f);

        _test.Eq(fact.Style, BattleGroundPresentationStyle.TerraPulse,
            "formal command publishes typed terra-pulse facts");
        _test.Eq(fact.OriginalTargetCoord, _actor.GetAnchorCoord(),
            "range-zero cast remains centered on the caster");
        _test.Eq(fact.TargetCoord, _actor.GetAnchorCoord(),
            "committed ground anchor remains the caster cell");
        _test.Eq(player.CastFacing, _actor.Facing,
            "self-centered cast retains each of the four committed facings");
        _test.True(player.UsesAttackPoses, "mage uses authored cast poses");
        _test.True(!fact.Released || player.DurationSeconds >= player.ContactTime,
            "released contact lies inside playback duration");
        _test.Eq(player.GroundEffectCount, fact.Released ? fact.AllowedCells.Count : 0,
            "one decorative strata cell exists only for each allowed cell");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "barrier-clipped cells never receive decorative strata");
        _test.True(!fact.Targets.Any(target => target.TargetBefore.UnitId == _actor.unit_id),
            "enemy-filtered Terra Pulse never settles on its caster");
        _test.True(!fact.Targets.Any(target => target.TargetBefore.UnitId == _ally.unit_id),
            "enemy-filtered Terra Pulse never settles on an ally");
        if (branch != "fizzle")
            _test.Eq(_actor.GetCurrentHp(), actorHpBefore,
                "released Terra Pulse does not damage caster");
        _test.Eq(_ally.GetCurrentHp(), allyHpBefore, "formal command does not damage ally");
        if (fact.Released)
        {
            _test.True(player.UsesStrataShader && player.VisualWaveBands.Count == fact.AllowedCells.Count,
                "allowed cells use the Terra Pulse shader and frozen radial bands");
            _test.Eq(player.TexturedGroundEffectCount, fact.AllowedCells.Count,
                "every allowed cell uses the porous strata material rather than a solid tile fill");
        }
        foreach (BattleGroundImpactTarget target in fact.Targets)
            _test.True(target.DamagePresentation.Components.Any(component =>
                    component.Kind == DamageTagKind.PhysicalBlunt),
                "formal target fact freezes physical-blunt damage presentation");
        if (branch == "level0")
        {
            _test.True(fact.RawCells.All(cell => Chebyshev(cell.Coord, _aim) <= 2)
                && fact.RawCells.Any(cell => Chebyshev(cell.Coord, _aim) == 2),
                "level zero uses the authored radius-two area");
            _test.True(fact.Targets.All(target =>
                    !target.AppliedStatusIds.Contains((StringName)"marked")),
                "level zero does not fabricate marked");
        }
        else if (fact.Released)
            _test.True(fact.RawCells.All(cell => Chebyshev(cell.Coord, _aim) <= 3)
                && fact.RawCells.Any(cell => Chebyshev(cell.Coord, _aim) == 3),
                "level seven uses the authored radius-three area");
        if (branch == "height")
            _test.True(fact.AllowedCells.Any(cell => cell.Height == 7)
                && fact.AllowedCells.Any(cell => cell.Height == 2),
                "allowed-cell facts retain high and low terrain");
        if (branch == "barrier")
            _test.True(fact.BarrierContacts.Count > 0 && fact.BlockedCells.Count > 0
                && fact.AllowedCells.Count < fact.RawCells.Count,
                "actual barrier facts clip the outward earth wave");
        if (branch == "empty")
            _test.Eq(fact.Targets.Count, 0,
                "empty enemy area still releases without invented settlements");
        if (branch == "fizzle")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted,
                "real disrupting-arrow reaction publishes interrupted facts");
            _test.Eq(actorHpBefore, 1, "interruption fixture starts the caster at one hp");
            _test.Eq(fact.SourceBefore.Hp, actorHpBefore,
                "interrupted fact retains the caster state before the reaction");
            _test.Eq(fact.SourceAfter.Hp, 0,
                "interrupted fact records the reaction kill as the caster final state");
            _test.Eq(_actor.GetCurrentHp(), 0,
                "formal reaction damage, rather than terra self-damage, kills the caster");
            _test.False(_actor.IsAlive(), "interruption comes from the committed reaction kill");
            _test.Eq(fact.Targets.Count, 0, "interrupted cast creates no false impacts");
            _test.Eq(fact.RawCells.Count, 0, "interrupted cast creates no false area");
        }
        else
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released,
                "normal branches release the authored self-centered impact");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");

        bool sawContact = false;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_TERRA_PULSE_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        string stem = $"{branch}_{player.CastFacing}";
        var capturedStages = new HashSet<string>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "long_frame" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied && _target != null)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text,
                    $"{targetHpBefore}/200", "health stays pre-contact during outward spread");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "the unique contact applies every committed target once");
                foreach (BattleGroundImpactTarget target in fact.Targets)
                {
                    var caption = Board.FindChild("TerraPulseResult" + target.TargetBefore.UnitId,
                        true, false) as BattleDamageCaption;
                    bool marked = target.AppliedStatusIds.Contains((StringName)"marked")
                        && target.TargetAtImpact.IsAlive
                        && target.TargetAtImpact.StatusVisuals?.Any(status =>
                            status.StatusId == "marked") == true;
                    _test.Eq(caption?.GetNodeOrNull<Label>("Details")?.Text.Contains("标记") == true,
                        marked, "marked label requires committed surviving status");
                }
                int expectedPulses = fact.Targets.Count(target =>
                    target.AppliedStatusIds.Contains((StringName)"marked")
                    && target.TargetAtImpact.IsAlive
                    && target.TargetAtImpact.StatusVisuals?.Any(status =>
                        status.StatusId == "marked") == true);
                _test.Eq(player.MarkedEffectCount, expectedPulses,
                    "body mineral mark follows actual marked status only");
                if (fact.BarrierContacts.Count > 0)
                    _test.Eq(Board.FindChildren("TerraPulseBarrier*",
                        recursive: true, owned: false)
                        .OfType<BattleDamageCaption>().Count(),
                        fact.BarrierContacts.Select(contact => contact.BarrierId).Distinct().Count(),
                        "each barrier displays one block caption");
                BattlePresentationTestFraming.CheckCaptions(_test, Board);
            }
            string stage = !player.ImpactApplied
                ? player.Stage == BattleActionPresentationStage.Strike ? "spread" : "charge"
                : frame < 48 ? "contact" : "recovery";
            if (capturedStages.Add(stage)) await Capture(stem + "_" + stage);
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "cancel_pre" && frame == 1) Panel.CancelPresentationPlayback();
            if (branch == "cancel_post" && player.ImpactApplied) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "playback completes or cancellation ends it");
        _test.Eq(_state.timeline.current_tu, tu, "animation never advances battle TU");
        _test.Eq(TemporaryEffects(Board), 0,
            "temporary strata, fissures, crystals, dust, captions, and audio are cleared");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post")
            _test.True(sawContact, "every released branch reaches its unique contact");
        foreach (BattleUnitState unit in _units)
        {
            _test.Eq(unit.GetAnchorCoord(), anchors[unit.unit_id],
                "Terra Pulse presentation never mutates canonical coordinates");
            Node2D token = Token(unit.unit_id);
            if (!unit.IsAlive())
            {
                _test.True(token == null || !token.Visible,
                    "final board projection removes or hides defeated units");
                continue;
            }
            _test.True(token != null && token.Position.IsEqualApprox(positions[unit.unit_id]),
                "terra presentation never displaces units");
            _test.Eq(token.TokenHealthText()?.Text,
                $"{unit.GetCurrentHp()}/200", "completion restores committed health");
        }
        foreach ((Vector2I coord, int height) in heights)
            _test.Eq(_state.GetCell(coord).current_height, height,
                "Terra Pulse presentation never mutates terrain height");
        await Capture(stem + "_finished");
        ConsoleProcessOutput.WriteStandard("Terra Pulse scene case completed: " + stem);
    }

    private static int Chebyshev(Vector2I left, Vector2I right) =>
        Math.Max(Math.Abs(left.X - right.X), Math.Abs(left.Y - right.Y));

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());

    private static BattleUnitState Unit(string id, string faction, Vector2I coord,
        string sprite, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 3, hp);
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("action_points", 3);
        return unit;
    }

    private static int TemporaryEffects(Node node)
    {
        int count = node.Name.ToString().StartsWith("TerraPulse", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_TERRA_PULSE_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await _wait.NextFrameAsync();
        RenderingServer.ForceDraw();
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native terra-pulse capture");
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

