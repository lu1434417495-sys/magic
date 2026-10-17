using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: production command -> delta -> board -> flame player.
// Captures use the production renderer; this is not a production-main application E2E.
public partial class run_sunflare_bomb_presentation_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_sunflare_bomb";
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
    private BattleSunflareBombPresentationPlayer Player =>
        Board._controller.CurrentActionPlayer as BattleSunflareBombPresentationPlayer;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_sunflare_bomb_presentation/{Guid.NewGuid():N}";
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
            VerifyAuthoredFacts();
            new DisplaySettingsService().ApplySettings(new(new Vector2I(1280, 720), false), Root);
            await _wait.FramesAsync(4);

            if (Environment.GetEnvironmentVariable("MAGIC_SUNFLARE_BOMB_BRANCHES_ONLY") != "1")
                foreach (Vector2I direction in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
            if (Environment.GetEnvironmentVariable("MAGIC_SUNFLARE_BOMB_DIRECTIONS_ONLY") != "1")
                foreach (string branch in new[] { "low_level", "near", "far", "height", "save", "shield", "kill",
                    "barrier", "fizzle", "cancel_pre", "cancel_post", "long_frame" })
                    await Playback(branch, Vector2I.Right);
        }
        catch (Exception exception) { _test.Fail("Sunflare bomb presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Sunflare bomb presentation regression"));
        }
    }

    private void VerifyAuthoredFacts()
    {
        SkillDefinition definition = TestSkillDefinitionProjection.LoadSkillDefinition(
            SkillId, "sunflare_bomb_presentation_frozen_facts");
        int[] dice = { 5, 6, 6, 7, 7, 8, 8, 9 };
        for (int level = 0; level <= 7; level++)
        {
            SkillEffectiveCombatDefinition effective =
                SkillEffectiveCombatDefinition.BuildUncached(definition, level);
            _test.Eq(effective.RangeValue, level >= 3 ? 6 : 5,
                $"level {level} keeps authored range");
            _test.Eq(effective.AreaValue, level >= 7 ? 3 : 2,
                $"level {level} keeps authored radius");
            _test.Eq(effective.ResourceCosts.ApCost, 3, $"level {level} keeps 3 AP cost");
            _test.Eq(effective.ResourceCosts.MpCost, 100, $"level {level} keeps 100 MP cost");
            _test.Eq(effective.ResourceCosts.AuraCost, 1, $"level {level} keeps 1 aura cost");
            CombatEffectDefinition damage = definition.CombatProfile.EffectDefinitions.Single(effect =>
                effect.EffectKind == BattleEffectKind.Damage && effect.IsUnlockedAtSkillLevel(level));
            _test.Eq(damage.DiceCount, dice[level], $"level {level} keeps authored fire dice count");
            _test.Eq(damage.DiceSides, 6, $"level {level} keeps d6 fire dice");
            bool burning = definition.CombatProfile.EffectDefinitions.Any(effect =>
                effect.EffectKind == BattleEffectKind.Status && effect.StatusId == "burning"
                && effect.IsUnlockedAtSkillLevel(level));
            _test.Eq(burning, level >= 3, $"level {level} keeps level-three burning threshold");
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
        _actor = Unit("sunflare_bomb_actor", "player", _aim - direction * distance, "battle.unit.player.mage", 200);
        _actor.display_name = "日耀焚弹 · 施法者";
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
        _target = Unit("sunflare_bomb_target", "enemy", _aim, "battle.unit.player.shield_warrior", 200);
        if (branch == "kill") _target.SetCurrentHp(1);
        _target.display_name = "日耀焚弹 · 中心目标";
        _target.attribute_snapshot.SetValue("willpower", 10);
        _units = new()
        {
            _actor, _target,
            Unit("sunflare_bomb_outer", "enemy", _aim + Vector2I.One * 2, "battle.unit.player.warrior", 200),
            Unit("sunflare_bomb_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 200),
        };
        if (branch == "fizzle")
        {
            _actor.SetCurrentHp(1);
            _units.Add(Unit("sunflare_bomb_interrupt_ally", "player", _actor.GetAnchorCoord() + Vector2I.Down * 2,
                "battle.unit.player.archer", 200));
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "sunflare_bomb_scene_interruption");
            _target.AddKnownActiveSkill(readiness.SkillId);
            _target.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            _target.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "sunflare_bomb_interrupt_bow",
                weapon_profile_type_id = "sunflare_bomb_interrupt_bow", weapon_family = "bow",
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
            _target.ReplaceShieldStateTyped(100, 100, 100, "flame_capture_shield", _target.unit_id, "test");
        if (branch == "height")
        {
            _state.GetCell(_aim).SetBaseHeight(7);
            _state.GetCell(_aim + Vector2I.One * 2).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "sunflare_bomb_barrier", ProfileId = "sunflare_bomb_barrier",
                DisplayName = "日耀焚弹测试屏障", SourceUnitId = "other",
                AnchorCoord = _aim + direction, RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "sunflare_bomb_layer", DisplayName = "屏障" },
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
            .Where(unit => unit.unit_id != "sunflare_bomb_sentinel")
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
        _test.True(result.Ok && Player != null, branch + " starts typed sunflare-bomb playback");
        if (Player == null)
            throw new InvalidOperationException(branch + $": no flame player; command={result.Ok}, reason={result.Message}");
        BattleSunflareBombPresentationPlayer player = Player;
        _test.Eq(_actor.GetCurrentAp(), 0, "formal command spends the authored 3 AP once");
        _test.Eq(_actor.GetCurrentMp(), 300, "formal command spends the authored 100 MP once");
        _test.Eq(_actor.GetCurrentAura(), 19, "formal command spends the authored 1 aura once");
        int settledAp = _actor.GetCurrentAp();
        int settledMp = _actor.GetCurrentMp();
        int settledAura = _actor.GetCurrentAura();
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationTestFraming.FitGround(Board, fact,
            Board._controller.PresentationTileWidth * 2.65f);
        _test.Eq(fact.Style, BattleGroundPresentationStyle.SunflareBomb,
            "formal command publishes typed sunflare-bomb facts");
        _test.Eq(fact.OriginalTargetCoord, _aim, "flame is centered on the selected target origin");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East),
            "four-direction cast pose faces the actual target");
        _test.True(player.UsesAttackPoses, "mage uses authored cast poses");
        _test.Eq(player.UsesFlameShader, fact.Released && fact.AllowedCells.Count > 0,
            "released allowed cells use the leased sunflare flame-volume shader");
        _test.True(!fact.Released || player.DurationSeconds >= player.ContactTime,
            "released contact lies inside the playback duration");
        _test.Eq(player.GroundEffectCount, fact.Released ? fact.AllowedCells.Count : 0,
            "one decorative cell effect is created only for each allowed cell");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "blocked cells never receive decorative flame");
        _test.Eq(fact.TerrainFieldsAfter.Count, 0,
            "sunflare bomb commits one impact and never publishes a persistent terrain field");
        _test.Eq(fact.Targets.Select(target => target.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "decorative fire and smoke do not create repeated target settlement");
        foreach (BattleGroundImpactTarget target in fact.Targets)
            _test.False(target.AppliedStatusIds.Contains((StringName)"slow"),
                "sunflare bomb never fabricates slow status");
        if (branch == "near")
            _test.Eq((fact.TargetCoord - fact.SourceBefore.Anchor).Length(), 2f,
                "near-distance cast uses the selected two-cell origin");
        if (branch == "far")
            _test.Eq((fact.TargetCoord - fact.SourceBefore.Anchor).Length(), 6f,
                "far-distance cast uses the selected level-three six-cell origin");
        if (branch == "height")
            _test.True(fact.AllowedCells.Any(cell => cell.Height == 7)
                && fact.AllowedCells.Any(cell => cell.Height == 2),
                "allowed-cell facts retain high and low terrain");
        if (branch == "low_level")
        {
            _test.True(fact.RawCells.All(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                    Math.Abs(cell.Coord.Y - _aim.Y)) <= 2),
                "low-level flame keeps its authored radius-two area");
            _test.True(fact.Targets.All(target => !target.AppliedStatusIds.Contains((StringName)"burning")),
                "low-level flame does not fabricate the level-three burning effect");
        }
        else if (branch == "normal")
            _test.True(fact.RawCells.Any(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                    Math.Abs(cell.Coord.Y - _aim.Y)) == 3),
                "max-level sunflare bomb consumes the authored radius-three facts");
        if (branch == "barrier")
            _test.True(fact.BarrierContacts.Count > 0 && fact.BlockedCells.Count > 0
                && fact.AllowedCells.Count < fact.RawCells.Count,
                "actual barrier facts clip flame cells");
        if (branch == "fizzle")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted,
                "real disrupting-arrow reaction publishes an interrupted fact");
            _test.False(_actor.IsAlive(), "interruption comes from the committed reaction kill");
            _test.Eq(fact.Targets.Count, 0, "interrupted cast creates no false target impacts");
            _test.Eq(fact.RawCells.Count, 0, "interrupted cast creates no false flame area");
        }
        else
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Released,
                "normal branches release the authored ground impact");
        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");

        bool sawContact = false;
        Vector2? launchPoint = null;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_SUNFLARE_BOMB_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        string stem = $"{branch}_{player.CastFacing}";
        var capturedStages = new HashSet<string>();
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            Panel._Process(branch == "long_frame" ? 10 : .025);
            await _wait.NextFrameAsync();
            if (player.ProjectileLaunchCaptured)
            {
                Vector2 sourceCenter = new(fact.SourceBefore.Anchor.X
                    + (fact.SourceBefore.Footprint.X - 1) * .5f,
                    fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
                Vector2 sourceGround = Board._controller.PresentationGroundPosition(
                    sourceCenter, fact.SourceBefore.Height);
                _test.True(player.ProjectileLaunchPoint.DistanceTo(sourceGround)
                    > Board._controller.PresentationTileWidth * .08f,
                    "projectile launch freezes above the caster ground point");
                if (launchPoint.HasValue)
                    _test.True(player.ProjectileLaunchPoint.IsEqualApprox(launchPoint.Value),
                        "projectile launch point stays frozen after release");
                else launchPoint = player.ProjectileLaunchPoint;
            }
            if (!sawContact && !player.ImpactApplied)
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200",
                    "health stays at the pre-contact value while flame falls");
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "the unique contact applies every committed target once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text,
                    $"{_target.GetCurrentHp()}/200", "contact synchronizes committed health");
                _test.False(Token(_target.unit_id).GetNodeOrNull("FrostShell") != null,
                    "sunflare bomb feedback does not fabricate a frost shell");
                foreach (BattleGroundImpactTarget target in fact.Targets)
                {
                    var caption = Board.FindChild("SunflareBombResult" + target.TargetBefore.UnitId,
                        true, false) as BattleDamageCaption;
                    bool burning = target.AppliedStatusIds.Contains((StringName)"burning")
                        && target.TargetAtImpact.IsAlive
                        && target.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "burning") == true;
                    _test.Eq(caption?.GetNodeOrNull<Label>("Details")?.Text
                            .Contains(BattleStatusSemanticTable.GetDisplayLabel("burning")) == true,
                        burning, "burning caption requires a committed surviving burning state");
                }
                if (fact.BarrierContacts.Count > 0)
                    _test.Eq(Board.FindChildren("SunflareBombBarrier*", recursive: true, owned: false)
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
        _test.Eq(_actor.GetCurrentAp(), settledAp, "playback never spends AP again");
        _test.Eq(_actor.GetCurrentMp(), settledMp, "playback never spends MP again");
        _test.Eq(_actor.GetCurrentAura(), settledAura, "playback never spends aura again");
        _test.Eq(TemporaryEffects(Board), 0, "temporary flame, motes, captions, materials, and audio are cleared");
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 0,
            "single-release sunflare bomb leaves no persistent terrain renderer");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post")
            _test.True(sawContact, "every released branch reaches its unique contact");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]),
                "flame presentation never displaces units");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text, $"{unit.GetCurrentHp()}/200",
                "completion and cancellation restore final committed health");
        }
        await Capture(stem + "_finished");
        ConsoleProcessOutput.WriteStandard("Sunflare bomb scene case completed: " + stem);
    }

    private static string _elapsedStage(BattleSunflareBombPresentationPlayer player, string fallback) =>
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
        int count = node.Name.ToString().StartsWith("SunflareBomb", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporaryEffects(child);
        return count;
    }

    private async Task Capture(string name)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_SUNFLARE_BOMB_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        // A terminal still can have no dirty canvas after all effects are freed.
        // Flush the native viewport explicitly instead of waiting for another draw signal.
        await _wait.NextFrameAsync();
        RenderingServer.ForceDraw();
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native flame capture");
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
