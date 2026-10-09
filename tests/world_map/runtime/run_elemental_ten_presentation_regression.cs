using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> delta -> board -> ten independent players.
// Captures use the production renderer; this is not a production-main application E2E.
public partial class run_elemental_ten_presentation_regression : LifecycleTestSceneTree
{
    private StringName SkillId;
    private SkillDefinition _definition;
    private SkillEffectiveCombatDefinition _effective;
    private StringName _statusId;
    private int _cases;
    private static readonly string[] SkillIds = { "mage_inferno_pillar", "mage_mud_wave", "mage_phoenix_arc", "mage_plasma_beam", "mage_stone_spike", "mage_thunder_lance", "mage_void_spike", "mage_ember_mine", "mage_runic_trap", "mage_mana_leech" };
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
    private IBattleActionPresentationPlayer Player => Board._controller.CurrentActionPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_elemental_presentation/{Guid.NewGuid():N}";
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

            string requested = Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_TEN_ID");
            string batch = Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_BATCH_IDS");
            string[] selected = string.IsNullOrWhiteSpace(batch) ? SkillIds
                : batch.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            _test.Eq(selected.Distinct(StringComparer.Ordinal).Count(), selected.Length, "batch has no duplicate skills");
            foreach (string id in selected.Where(id => string.IsNullOrEmpty(requested) || id == requested))
            {
                SkillId = id;
                _definition = TestSkillDefinitionProjection.LoadSkillDefinition(id);
                _statusId = _definition.CombatProfile.EffectDefinitions.First(e => e.EffectKind == BattleEffectKind.Status).StatusId;
                foreach (Vector2I direction in Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_TEN_EARLY") == "1"
                    ? new[] { Vector2I.Right } : new[] { Vector2I.Right, Vector2I.Left, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
                if (Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_TEN_SAMPLE_ONLY") != "1")
                    foreach (string branch in new[] { "low_level", "mid_level", "near", "far", "height", "save", "shield", "kill",
                        "barrier", "fizzle", "cancel_pre", "cancel_post", "long_frame" })
                        await Playback(branch, Vector2I.Right);
            }
            if (string.IsNullOrEmpty(requested)
                && Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_TEN_EARLY") != "1"
                && Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_TEN_SAMPLE_ONLY") != "1")
                _test.Eq(_cases, selected.Length * 17, "all formal ground branches complete");
            _test.True(_cases > 0, "at least one selected skill scenario completed");
            ConsoleProcessOutput.WriteStandard($"Elemental ten native scenarios completed: {_cases}");

        }
        catch (Exception exception) { _test.Fail("Elemental ten presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Elemental ten presentation regression"));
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
        int level = branch == "low_level" ? 0 : branch == "mid_level" ? 3 : 7;
        _effective = SkillEffectiveCombatDefinition.BuildUncached(_definition, level);
        int distance = branch == "near" ? 2 : branch == "far" ? _effective.RangeValue : Math.Min(4, _effective.RangeValue);
        _actor = Unit("elemental_actor", "player", _aim - direction * distance, "battle.unit.player.mage", 200);
        _actor.display_name = _definition.DisplayName + " · 施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, level, preserveZero: true);
        _test.True(_actor.HasKnownSkillLevelTyped(SkillId), "fixture preserves an explicit skill level including zero");
        _test.Eq(_actor.GetKnownSkillLevelTyped(SkillId, -1), level, "fixture level agrees with the effective profile");
        _actor.attribute_snapshot.SetValue("mp_max", 400);
        _actor.attribute_snapshot.SetValue("aura_max", 20);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        _actor.SetCurrentMp(400);
        _actor.SetCurrentAura(20);
        _target = Unit("elemental_target", "enemy", _aim, "battle.unit.player.shield_warrior", 200);
        if (branch == "kill") _target.SetCurrentHp(1);
        _target.display_name = _definition.DisplayName + " · 中心目标";
        _target.attribute_snapshot.SetValue("agility", 10);
        _target.attribute_snapshot.SetValue("constitution", 10);
        _units = new()
        {
            _actor, _target,
            Unit("elemental_outer", "enemy", _aim + (_effective.AreaPattern == "cone" ? direction + new Vector2I(-direction.Y, direction.X) : -direction), "battle.unit.player.warrior", 200),
            Unit("elemental_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 200),
        };
        if ((branch is "normal" or "low_level" or "mid_level") && _effective.AreaPattern != "single")
            _units.Add(Unit("elemental_ally", "player", _aim + direction,
                "battle.unit.player.archer", 200));
        if (branch == "fizzle")
        {
            _actor.SetCurrentHp(1);
            _units.Add(Unit("elemental_interrupt_ally", "player", _actor.GetAnchorCoord() + Vector2I.Down * 2,
                "battle.unit.player.archer", 200));
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "elemental_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "elemental_interrupt_bow",
                weapon_profile_type_id = "elemental_interrupt_bow", weapon_family = "bow",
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
            _target.ReplaceShieldStateTyped(100, 100, 100, "plasma_capture_shield", _target.unit_id, "test");
        if (branch == "height")
        {
            _state.GetCell(_aim).SetBaseHeight(7);
            _state.GetCell(_aim + direction).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "elemental_barrier", ProfileId = "elemental_barrier",
                DisplayName = "测试屏障", SourceUnitId = "other",
                AnchorCoord = _effective.AreaPattern == "single" ? _aim : _aim + direction,
                RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "elemental_layer", DisplayName = "屏障" },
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
            .Where(unit => unit.unit_id != "elemental_sentinel")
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
        int hpBefore = _target.GetCurrentHp(), tu = _state.timeline.current_tu;
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id,
            skill_id = SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = _aim };
        RuntimeCommandResult result = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(result.Ok && Player != null, $"{SkillId} {branch} starts production material playback");
        if (Player == null) throw new InvalidOperationException($"{SkillId} {branch}: {result.Message}");
        IBattleActionPresentationPlayer player = Player;
        var visual = VisualInfo(player);
        var costs = _effective.ResourceCosts;
        _test.Eq(_actor.GetCurrentAp(), 3 - costs.ApCost, "formal command spends authored AP once");
        _test.Eq(_actor.GetCurrentMp(), 400 - costs.MpCost, "formal command spends authored MP once");
        _test.Eq(_actor.GetCurrentAura(), 20 - costs.AuraCost, "formal command spends authored aura once");
        int settledAp = _actor.GetCurrentAp(), settledMp = _actor.GetCurrentMp(), settledAura = _actor.GetCurrentAura();
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationTestFraming.FitGround(Board, fact, Board._controller.PresentationTileWidth * 2.65f);
        _test.Eq(fact.Style, _definition.CombatProfile.GroundPresentationStyle, "command publishes the authored typed style");
        _test.Eq(fact.AnimationProfileId, _definition.CombatProfile.AnimationProfileId, "profile survives committed fact capture");
        _test.Eq(fact.OriginalTargetCoord, _aim, "visual center follows the selected ground origin");
        _test.Eq(visual.Facing, BattleFacingRules.FaceVector(direction, BattleFacing.East), "cast faces actual target");
        _test.True(visual.Cells.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)), "independent player uses committed clipped cells");
        _test.Eq(fact.TerrainFieldsAfter.Count, 0, "one release does not manufacture persistent terrain");
        _test.Eq(fact.Targets.Select(hit => hit.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "shader particles do not create repeated settlement");
        _test.True(fact.Targets.All(hit => !hit.HasAttackRoll), "direct ground effects do not invent attack rolls");
        if ((branch is "normal" or "low_level" or "mid_level") && _effective.AreaPattern != "single")
        {
            var ally = _units.Single(unit => unit.unit_id == "elemental_ally");
            _test.True(fact.AllowedCells.Any(cell => cell.Coord == ally.GetAnchorCoord()), "ally occupies affected area");
            _test.False(fact.Targets.Any(hit => hit.TargetBefore.UnitId == ally.unit_id), "enemy filtering excludes ally");
            _test.Eq(ally.GetCurrentHp(), 200, "ally takes no damage");
            _test.False(ally.HasStatusEffect(_statusId), "ally receives no harmful status");
        }
        if (branch == "save")
        {
            _test.True(fact.Targets.Count > 0 && fact.Targets.All(hit => hit.DamageSaveSucceeded), "controlled successful damage saves");
            _test.True(fact.Targets.All(hit => !hit.AppliedStatusIds.Contains(_statusId)), "independent successful status saves prevent status");
        }
        if (branch == "height")
        {
            _test.True(fact.AllowedCells.Any(cell => cell.Coord == _aim && cell.Height == 7),
                "height facts retain the raised target");
            _test.True(fact.AllowedCells.All(cell => cell.Height == _state.GetCell(cell.Coord).current_height),
                "each affected cell retains its actual terrain height");
            if (_effective.AreaPattern != "single")
                _test.True(fact.AllowedCells.Any(cell => cell.Height == 2), "area retains the lower adjacent terrain");
        }
        if (branch is "normal" or "low_level" or "mid_level")
            _test.Eq(fact.RawCells.Max(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X), Math.Abs(cell.Coord.Y - _aim.Y))),
                _effective.AreaPattern == "single" ? 0 : _effective.AreaValue, "extent follows effective authored area");
        if (branch is "normal" or "low_level" or "mid_level")
        {
            int level = branch == "low_level" ? 0 : branch == "mid_level" ? 3 : 7;
            CombatEffectDefinition status = _definition.CombatProfile.EffectDefinitions.SingleOrDefault(effect =>
                effect.EffectKind == BattleEffectKind.Status && effect.IsUnlockedAtSkillLevel(level));
            _test.True(fact.Targets.Count > 0 && fact.Targets.All(hit =>
                hit.AppliedStatusIds.Contains(_statusId) == (status != null)),
                "failed status save applies precisely the unlocked authored status");
            if (status != null && _statusId == "slow")
            {
                BattleStatusEffectState applied = _target.GetStatusEffect(_statusId);
                _test.Eq(BattleStatusSemanticTable.GetMoveCostDelta(applied), status.Power,
                    "formal frost command changes actual movement cost at this level");
                _test.Eq(applied?.duration ?? 0, status.DurationTu,
                    "formal frost command preserves authored control duration");
            }
        }
        if (branch == "barrier")
            _test.True(fact.BarrierContacts.Count > 0 && fact.BlockedCells.Count > 0 && fact.AllowedCells.Count < fact.RawCells.Count,
                "real barrier clips cells and records visible contacts");
        if (branch == "fizzle")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted, "committed disrupting reaction interrupts the cast");
            _test.Eq(fact.Targets.Count, 0, "interrupted cast has no false targets");
            _test.Eq(fact.RawCells.Count, 0, "interrupted cast has no false area");
        }
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");
        bool sawContact = false;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_TEN_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        var stages = new HashSet<string>();
        string stem = $"{branch}_{visual.Facing}";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "long_frame" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200", "HP remains pre-contact");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(VisualInfo(player).Applied, fact.Targets.Count, "one contact projects all committed results exactly once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{_target.GetCurrentHp()}/200", "contact synchronizes committed HP");
                foreach (BattleGroundImpactTarget hit in fact.Targets)
                {
                    var caption = Board.FindChild(player.GetType().Name.Replace("Battle", "").Replace("PresentationPlayer", "") + "Result" + hit.TargetBefore.UnitId, true, false) as BattleDamageCaption;
                    bool visible = hit.AppliedStatusIds.Contains(_statusId) && hit.TargetAtImpact.IsAlive
                        && hit.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == _statusId) == true;
                    string expectedLabel = BattleStatusSemanticTable.GetDisplayLabel(_statusId);
                    _test.Eq(caption?.GetNodeOrNull<Label>("Details")?.Text.Contains(expectedLabel) == true,
                        visible, "status caption follows actual surviving state");
                }
                BattlePresentationTestFraming.CheckCaptions(_test, Board);
            }
            string stage = player.Stage switch { BattleActionPresentationStage.Anticipation => "charge",
                BattleActionPresentationStage.Strike => "flight", BattleActionPresentationStage.Impact => "contact", _ => "recovery" };
            if ((branch == "normal" || (branch is "height" or "near" or "far") && stage == "contact") && stages.Add(stage))
                await Capture(stem + "_" + stage);
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "cancel_pre" && frame == 1) Panel.CancelPresentationPlayback();
            if (branch == "cancel_post" && player.ImpactApplied) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "playback completes or cancels");
        _test.Eq(_state.timeline.current_tu, tu, "visuals do not advance TU");
        _test.Eq(_actor.GetCurrentAp(), settledAp, "visuals do not spend AP");
        _test.Eq(_actor.GetCurrentMp(), settledMp, "visuals do not spend MP");
        _test.Eq(_actor.GetCurrentAura(), settledAura, "visuals do not spend aura");
        _test.Eq(TemporaryEffects(Board), 0, "all temporary nodes and audio are removed");
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 0, "single impact leaves no terrain visual");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post") _test.True(sawContact, "released impact is projected");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]), "final position remains committed");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/200", "complete/cancel restores committed health");
        }
        if (branch == "normal") await Capture(stem + "_finished");
        _cases++;
        ConsoleProcessOutput.WriteStandard($"NATIVE {SkillId} {stem}: completed");
    }

    private static (BattleFacing Facing, IReadOnlyList<Vector2I> Cells, int Applied) VisualInfo(IBattleActionPresentationPlayer player) => player switch
    {
        BattleInfernoPillarPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleMudWavePresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattlePhoenixArcPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattlePlasmaBeamPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleStoneSpikePresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleThunderLancePresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleVoidSpikePresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleArcaneTurretPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleCrystalSentinelPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleEmberWispPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleFrostSpritePresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleEmberMinePresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleRunicTrapPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        BattleManaLeechPresentationPlayer p => (p.CastFacing, p.VisualCellCoords, p.AppliedUnitCount),
        _ => throw new InvalidOperationException("The skill must dispatch to its independent production player."),
    };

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
        int count = node is AudioStreamPlayer || node is BattleArcaneTurretEffect || node is BattleCrystalSentinelEffect || node is BattleEmberWispEffect || node is BattleFrostSpriteEffect ||  node is BattleInfernoPillarEffect || node is BattleMudWaveEffect || node is BattlePhoenixArcEffect || node is BattlePlasmaBeamEffect || node is BattleStoneSpikeEffect || node is BattleThunderLanceEffect || node is BattleVoidSpikeEffect || node is BattleEmberMineEffect || node is BattleRunicTrapEffect || node is BattleManaLeechEffect || node is BattleDamageCaption ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_ELEMENTAL_TEN_CAPTURE_DIR");
        if (!string.IsNullOrEmpty(directory)) directory = System.IO.Path.Combine(directory, SkillId.ToString()[5..]);
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        // A terminal still can have no dirty canvas after all effects are freed.
        // Flush the native viewport explicitly instead of waiting for another draw signal.
        await _wait.NextFrameAsync();
        RenderingServer.ForceDraw();
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native elemental capture");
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
