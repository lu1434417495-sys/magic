using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> delta -> board -> plasma player.
// Captures use the production renderer; this is not a production-main application E2E.
public partial class run_ten_skill_presentation_regression : LifecycleTestSceneTree
{
    private StringName SkillId;
    private SkillDefinition _definition;
    private SkillEffectiveCombatDefinition _effective;
    private StringName _statusId;
    private int _cases;
    private static readonly string[] SkillIds = {
        "mage_apocalypse_word", "mage_hallucinatory_field", "mage_living_meteor", "mage_quicksand",
        "mage_silence_orb", "mage_skybreaker", "mage_starfall_gate", "mage_static_field",
        "mage_storm_nexus", "mage_wither_field" };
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
    private BattleOrganicBurstPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleOrganicBurstPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_organic_presentation/{Guid.NewGuid():N}";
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

            string requested = Environment.GetEnvironmentVariable("MAGIC_TEN_SKILLS_ID");
            foreach (string id in SkillIds.Where(id => string.IsNullOrEmpty(requested) || id == requested))
            {
                SkillId = id;
                _definition = TestSkillDefinitionProjection.LoadSkillDefinition(id);
                _statusId = _definition.CombatProfile.EffectDefinitions.First(e => e.EffectKind == BattleEffectKind.Status).StatusId;
                foreach (Vector2I direction in new[] { Vector2I.Right, Vector2I.Left, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
                if (Environment.GetEnvironmentVariable("MAGIC_TEN_SKILLS_SAMPLE_ONLY") != "1")
                    foreach (string branch in new[] { "low_level", "near", "far", "height", "save", "shield", "kill",
                        "barrier", "fizzle", "cancel_pre", "cancel_post", "long_frame" })
                        await Playback(branch, Vector2I.Right);
            }
            _test.True(_cases > 0, "at least one selected skill scenario completed");
            ConsoleProcessOutput.WriteStandard($"Ten skill native scenarios completed: {_cases}");

        }
        catch (Exception exception) { _test.Fail("Organic burst presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Organic burst presentation regression"));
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
        int level = branch == "low_level" ? 0 : 7;
        _effective = SkillEffectiveCombatDefinition.BuildUncached(_definition, level);
        int distance = branch == "near" ? 2 : branch == "far" ? _effective.RangeValue : Math.Min(4, _effective.RangeValue);
        _actor = Unit("organic_actor", "player", _aim - direction * distance, "battle.unit.player.mage", 200);
        _actor.display_name = _definition.DisplayName + " · 施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { SkillId });
        _actor.SetKnownSkillLevelTyped(SkillId, branch == "low_level" ? 0 : 7);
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
        _target = Unit("organic_target", "enemy", _aim, "battle.unit.player.shield_warrior", 200);
        if (branch == "kill") _target.SetCurrentHp(1);
        _target.display_name = _definition.DisplayName + " · 中心目标";
        _target.attribute_snapshot.SetValue("agility", 10);
        _target.attribute_snapshot.SetValue("constitution", 10);
        _units = new()
        {
            _actor, _target,
            Unit("organic_outer", "enemy", _aim + Vector2I.One, "battle.unit.player.warrior", 200),
            Unit("organic_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 200),
        };
        if (branch is "normal" or "low_level")
            _units.Add(Unit("organic_ally", "player", _aim + direction,
                "battle.unit.player.archer", 200));
        if (branch == "fizzle")
        {
            _actor.SetCurrentHp(1);
            _units.Add(Unit("organic_interrupt_ally", "player", _actor.GetAnchorCoord() + Vector2I.Down * 2,
                "battle.unit.player.archer", 200));
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "organic_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "organic_interrupt_bow",
                weapon_profile_type_id = "organic_interrupt_bow", weapon_family = "bow",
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
            _state.GetCell(_aim + Vector2I.One).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "organic_barrier", ProfileId = "organic_barrier",
                DisplayName = "测试屏障", SourceUnitId = "other",
                AnchorCoord = _aim + direction, RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "organic_layer", DisplayName = "屏障" },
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
            .Where(unit => unit.unit_id != "organic_sentinel")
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
        BattleOrganicBurstPresentationPlayer player = Player;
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
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East), "cast faces actual target");
        BattleOrganicMotion motion = player.Motion;
        _test.True(player.UsesMaterialShader, "production material is loaded");
        _test.Eq(player.UsesAttackPoses, motion.CasterPose != BattleOrganicCasterPose.Channel,
            "only a channelled invocation skips weapon frames");
        _test.Eq(player.HasMobileCarrier, fact.Released && motion.Origin != BattleOrganicOrigin.InPlace,
            "only travelling origins create a mobile carrier");
        _test.Eq(player.GroundEffectCount, fact.AllowedCells.Count, "only committed allowed cells receive material carriers");
        _test.True(player.VisualCellDelays.Count == player.GroundEffectCount
            && player.VisualCellDelays.All(delay => delay >= 0 && delay <= motion.SpreadSeconds + 1e-4),
            "cell stagger stays inside the authored spread window");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)), "barrier clipping is authoritative");
        _test.Eq(fact.TerrainFieldsAfter.Count, 0, "one release does not manufacture persistent terrain");
        _test.Eq(fact.Targets.Select(hit => hit.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "shader particles do not create repeated settlement");
        if (branch is "normal" or "low_level")
        {
            var ally = _units.Single(unit => unit.unit_id == "organic_ally");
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
            _test.True(fact.AllowedCells.Any(cell => cell.Height == 7) && fact.AllowedCells.Any(cell => cell.Height == 2),
                "height facts retain terrain changes");
        if (branch is "normal" or "low_level")
            _test.Eq(fact.RawCells.Max(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X), Math.Abs(cell.Coord.Y - _aim.Y))),
                _effective.AreaValue, "raw area follows effective authored level radius");
        if (branch == "low_level")
            _test.True(fact.Targets.All(hit => !hit.AppliedStatusIds.Contains(_statusId)), "level-zero status remains locked");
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
        Vector2? launch = null;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_TEN_SKILLS_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        var stages = new HashSet<string>();
        string stem = $"{branch}_{player.CastFacing}";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "long_frame" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (player.ProjectileLaunchCaptured)
            {
                if (launch.HasValue) _test.True(player.ProjectileLaunchPoint.IsEqualApprox(launch.Value), "launch point stays frozen");
                else launch = player.ProjectileLaunchPoint;
            }
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200", "HP remains pre-contact");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count, "one contact projects all committed results exactly once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{_target.GetCurrentHp()}/200", "contact synchronizes committed HP");
                foreach (BattleGroundImpactTarget hit in fact.Targets)
                {
                    var caption = Board.FindChild("OrganicBurstResult" + hit.TargetBefore.UnitId, true, false) as BattleDamageCaption;
                    bool visible = hit.AppliedStatusIds.Contains(_statusId) && hit.TargetAtImpact.IsAlive
                        && hit.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == _statusId) == true;
                    string expectedLabel = _statusId == "marked" ? "标记" : _statusId == "shocked" ? "感电" : "虚弱诅咒";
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
        int count = node.Name.ToString().StartsWith("OrganicBurst", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_TEN_SKILLS_CAPTURE_DIR");
        if (!string.IsNullOrEmpty(directory)) directory = System.IO.Path.Combine(directory, SkillId.ToString()[5..]);
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        // A terminal still can have no dirty canvas after all effects are freed.
        // Flush the native viewport explicitly instead of waiting for another draw signal.
        await _wait.NextFrameAsync();
        RenderingServer.ForceDraw();
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native plasma capture");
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
