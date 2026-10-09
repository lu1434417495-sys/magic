using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled native integration: formal GameRuntime command -> committed delta -> production board/player.
// Captures exercise the production renderer, but remain narrower than a production-main application E2E.
public partial class run_support_control_presentation_regression : LifecycleTestSceneTree
{
    private static readonly string[] SkillIds =
    {
        "mage_cold_snap", "mage_dispel_wave", "mage_permafrost_field", "mage_arcane_aegis",
        "mage_mana_font", "mage_mass_hypnosis", "mage_null_zone", "mage_sleep_dust",
        "mage_spell_totem", "mage_spellward",
    };
    private static readonly HashSet<string> SupportIds = new(StringComparer.Ordinal)
    {
        "mage_arcane_aegis", "mage_mana_font", "mage_spell_totem", "mage_spellward",
    };
    private static readonly HashSet<string> DamageIds = new(StringComparer.Ordinal)
    {
        "mage_cold_snap", "mage_dispel_wave", "mage_permafrost_field",
    };

    private readonly TestHarness _test = new();
    private StringName _skillId;
    private SkillDefinition _definition;
    private SkillEffectiveCombatDefinition _effective;
    private bool _isSupport, _hasDamage;
    private int _cases;
    private WorldMapSystem _world;
    private GameSession _session;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _target, _wrongTeam;
    private List<BattleUnitState> _units;
    private Vector2I _aim;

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
            string directory = $"user://test_support_control_presentation/{Guid.NewGuid():N}";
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

            string requested = Environment.GetEnvironmentVariable("MAGIC_SUPPORT_SKILL_ID");
            foreach (string id in SkillIds.Where(id => string.IsNullOrEmpty(requested) || id == requested))
            {
                _skillId = id;
                _definition = TestSkillDefinitionProjection.LoadSkillDefinition(id);
                _isSupport = SupportIds.Contains(id);
                _hasDamage = DamageIds.Contains(id);
                foreach (Vector2I direction in new[] { Vector2I.Right, Vector2I.Left, Vector2I.Up, Vector2I.Down })
                    await Playback("normal", direction);
                if (Environment.GetEnvironmentVariable("MAGIC_SUPPORT_SAMPLE_ONLY") != "1")
                {
                    var branches = new List<string>
                    {
                        "low_level", "near", "far", "height", "barrier", "fizzle",
                        "cancel_pre", "cancel_post", "long_frame",
                    };
                    if (!_isSupport) branches.Add("save");
                    if (_hasDamage) { branches.Add("shield"); branches.Add("kill"); }
                    foreach (string branch in branches)
                        await Playback(branch, Vector2I.Right);
                }
            }
            _test.True(_cases > 0, "at least one selected support/control scenario completed");
            ConsoleProcessOutput.WriteStandard($"Support/control native scenarios completed: {_cases}");
        }
        catch (Exception exception) { _test.Fail("Support/control presentation: " + exception); }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "clean isolated save");
            RequestTestExit(_test.Finish("Support control presentation regression"));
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
        _state.ReplaceLayeredBarrierFieldsTyped(Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());
        _aim = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        int level = branch == "low_level" ? 0 : 7;
        _effective = SkillEffectiveCombatDefinition.BuildUncached(_definition, level);
        int distance = branch == "near" ? 2 : branch == "far"
            ? _effective.RangeValue : Math.Min(4, _effective.RangeValue);
        _actor = Unit("support_actor", "player", _aim - direction * distance,
            "battle.unit.player.mage", 200);
        _actor.display_name = _definition.DisplayName + " · 施法者";
        _actor.control_mode = "manual";
        _actor.SetFacing(BattleFacingRules.FaceVector(direction, BattleFacing.East));
        _actor.SetKnownActiveSkillIds(new[] { _skillId });
        _actor.SetKnownSkillLevelTyped(_skillId, level, preserveZero: true);
        _actor.attribute_snapshot.SetValue("mp_max", 400);
        _actor.attribute_snapshot.SetValue("stamina_max", 200);
        _actor.attribute_snapshot.SetValue("aura_max", 20);
        _actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        _actor.attribute_snapshot.SetValue("intelligence", 16);
        _actor.attribute_snapshot.SetValue("hidden_luck_at_birth", 0);
        _actor.attribute_snapshot.SetValue("faith_luck_bonus", 0);
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        _actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        _actor.SetCurrentMp(400);
        _actor.SetCurrentStamina(200);
        _actor.SetCurrentAura(20);

        string targetFaction = _isSupport ? "player" : "enemy";
        string wrongFaction = _isSupport ? "enemy" : "player";
        _target = Unit("support_target", targetFaction, _aim,
            "battle.unit.player.shield_warrior", 200);
        _target.display_name = _definition.DisplayName + " · 中心目标";
        _target.attribute_snapshot.SetValue("strength", 10);
        _target.attribute_snapshot.SetValue("agility", 10);
        _target.attribute_snapshot.SetValue("constitution", 10);
        _target.attribute_snapshot.SetValue("willpower", 10);
        if (branch == "kill") _target.SetCurrentHp(1);
        if (_skillId == "mage_cold_snap")
            _target.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = "bone_chill", source_unit_id = "support_chill_source",
                source_skill_id = "mage_bone_chill", stacks = 2, power = 1, duration = 60,
            });
        _wrongTeam = Unit("support_wrong_team", wrongFaction, _aim + direction,
            "battle.unit.player.archer", 200);
        _units = new()
        {
            _actor, _target, _wrongTeam,
            Unit("support_outer", targetFaction, _aim + new Vector2I(direction.Y, direction.X),
                "battle.unit.player.warrior", 200),
            Unit("support_sentinel", "enemy", Vector2I.Zero, "battle.unit.player.archer", 200),
        };
        if (branch == "fizzle")
        {
            _actor.SetCurrentHp(1);
            BattleUnitState interrupter = Unit("support_interrupter", "enemy",
                _actor.GetAnchorCoord() + Vector2I.Down * 2, "battle.unit.player.archer", 200);
            SkillDefinition readiness = TestSkillDefinitionProjection.LoadSkillDefinition(
                "archer_disrupting_arrow", "support_control_interruption");
            interrupter.AddKnownActiveSkill(readiness.SkillId);
            interrupter.SetKnownSkillLevelTyped(readiness.SkillId, 3);
            interrupter.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "support_interrupt_bow",
                weapon_profile_type_id = "support_interrupt_bow", weapon_family = "bow",
                weapon_range_type = "ranged", weapon_current_grip = "two_handed",
                weapon_attack_range = 5, weapon_uses_two_hands = true,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 8 },
                weapon_physical_damage_tag = "physical_pierce",
            });
            interrupter.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = readiness.CombatProfile.SpellReaction.ReadinessStatusId,
                source_unit_id = interrupter.unit_id, source_skill_id = readiness.SkillId,
                source_skill_level = 3, stacks = 1, power = 1,
            });
            _units.Add(interrupter);
        }
        if (branch == "shield")
            _target.ReplaceShieldStateTyped(100, 100, 100, "support_capture_shield", _target.unit_id, "test");
        if (branch == "height")
        {
            _state.GetCell(_aim).SetBaseHeight(7);
            _state.GetCell(_aim + Vector2I.One).SetBaseHeight(2);
        }
        if (branch == "barrier")
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "support_barrier", ProfileId = "support_barrier",
                DisplayName = "测试屏障", SourceUnitId = "other",
                AnchorCoord = _aim + direction, RadiusCells = 0, AreaPattern = "radius",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[]
            {
                new BattleBarrierLayerState { LayerId = "support_layer", DisplayName = "屏障" },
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
            .Where(unit => unit.unit_id != "support_sentinel")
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
        var anchors = _units.ToDictionary(unit => unit.unit_id, unit => unit.GetAnchorCoord());
        var bodyPositions = _units.ToDictionary(unit => unit.unit_id,
            unit => Token(unit.unit_id).TokenBody().Position);
        var bodyScales = _units.ToDictionary(unit => unit.unit_id,
            unit => Token(unit.unit_id).TokenBody().Scale);
        var bodyRotations = _units.ToDictionary(unit => unit.unit_id,
            unit => Token(unit.unit_id).TokenBody().Rotation);
        var bodyColors = _units.ToDictionary(unit => unit.unit_id,
            unit => Token(unit.unit_id).TokenBody().SelfModulate);
        Sprite2D targetBody = Token(_target.unit_id).TokenBody();
        Vector2 bodyPosition = targetBody.Position, bodyScale = targetBody.Scale;
        float bodyRotation = targetBody.Rotation;
        Color bodyColor = targetBody.SelfModulate;
        int hpBefore = _target.GetCurrentHp(), tu = _state.timeline.current_tu;
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = _actor.unit_id,
            skill_id = _skillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(_skillId),
            target_coord = _aim,
        };
        RuntimeCommandResult result = _world._runtime_proxy.IssueBattleCommand(command);
        _test.True(result.Ok && Player != null,
            $"{_skillId} {branch} starts production material playback");
        if (Player == null) throw new InvalidOperationException($"{_skillId} {branch}: {result.Message}");
        BattleOrganicBurstPresentationPlayer player = Player;
        CombatSkillResourceCosts costs = _effective.ResourceCosts;
        _test.Eq(_actor.GetCurrentAp(), 3 - costs.ApCost, "formal command spends authored AP once");
        _test.Eq(_actor.GetCurrentMp(), 400 - costs.MpCost, "formal command spends authored MP once");
        _test.Eq(_actor.GetCurrentStamina(), 200 - costs.StaminaCost,
            "formal command spends authored stamina once");
        _test.Eq(_actor.GetCurrentAura(), 20 - costs.AuraCost, "formal command spends authored aura once");
        int settledAp = _actor.GetCurrentAp(), settledMp = _actor.GetCurrentMp();
        int settledStamina = _actor.GetCurrentStamina(), settledAura = _actor.GetCurrentAura();
        BattleGroundImpactPresentation fact = Runtime.GetLastCommandBattlePresentationDelta()
            .Presentations<BattleGroundImpactPresentation>().Single();
        BattlePresentationTestFraming.FitGround(Board, fact, Board._controller.PresentationTileWidth * 2.65f);
        _test.Eq(fact.Style, _definition.CombatProfile.GroundPresentationStyle,
            "command publishes the authored typed style");
        _test.Eq(fact.AnimationProfileId, _definition.CombatProfile.AnimationProfileId,
            "profile survives committed fact capture");
        _test.Eq(fact.OriginalTargetCoord, _aim, "visual center follows the selected ground origin");
        _test.Eq(player.CastFacing, BattleFacingRules.FaceVector(direction, BattleFacing.East),
            "cast faces the actual target coordinate");
        BattleOrganicMotion motion = player.Motion;
        _test.True(player.UsesMaterialShader, "production material is loaded");
        _test.Eq(player.UsesAttackPoses, motion.CasterPose != BattleOrganicCasterPose.Channel,
            "only a channelled invocation skips weapon frames");
        if (_isSupport)
            _test.True(motion.CasterPose != BattleOrganicCasterPose.Swing
                && motion.TargetReaction == BattleOrganicTargetReaction.Lift,
                "support casts never use the attack swing and lift their allies");
        _test.Eq(player.HasMobileCarrier, fact.Released && motion.Origin != BattleOrganicOrigin.InPlace,
            "only travelling origins create a mobile carrier");
        _test.Eq(player.GroundEffectCount, fact.AllowedCells.Count,
            "only committed allowed cells receive material carriers");
        _test.True(player.VisualCellDelays.Count == player.GroundEffectCount
            && player.VisualCellDelays.All(delay => delay >= 0 && delay <= motion.SpreadSeconds + 1e-4),
            "cell stagger stays inside the authored spread window");
        if (motion.Spread != BattleOrganicSpread.Simultaneous && fact.AllowedCells.Count > 1)
            _test.True(player.VisualCellDelays.Distinct().Count() > 1, "authored spread staggers cell starts");
        _test.True(player.VisualCellCoords.SequenceEqual(fact.AllowedCells.Select(cell => cell.Coord)),
            "barrier clipping is authoritative");
        _test.Eq(fact.TerrainFieldsAfter.Count, 0, "one release does not manufacture persistent terrain");
        _test.Eq(fact.Targets.Select(hit => hit.TargetBefore.UnitId).Distinct().Count(), fact.Targets.Count,
            "shader particles do not create repeated settlement");
        if (!_hasDamage)
        {
            _test.Eq(_target.GetCurrentHp(), hpBefore,
                "pure status command does not manufacture runtime HP damage");
            _test.True(fact.Targets.All(hit => hit.Damage == 0 && hit.ShieldAbsorbed == 0
                    && hit.TargetAtImpact.Hp == hit.TargetBefore.Hp),
                "every pure status target fact remains damage-free");
        }

        CombatEffectDefinition[] activeStatuses = _definition.CombatProfile.EffectDefinitions
            .Where(effect => effect.EffectKind == BattleEffectKind.Status
                && effect.IsUnlockedAtSkillLevel(branch == "low_level" ? 0 : 7))
            .ToArray();
        if (branch is "normal" or "low_level")
        {
            _test.True(fact.AllowedCells.Any(cell => cell.Coord == _wrongTeam.GetAnchorCoord()),
                "opposite-team unit occupies an affected cell");
            _test.False(fact.Targets.Any(hit => hit.TargetBefore.UnitId == _wrongTeam.unit_id),
                "authored target filtering excludes the opposite team");
            _test.Eq(_wrongTeam.GetCurrentHp(), 200, "filtered unit takes no damage");
            _test.True(activeStatuses.All(status => !_wrongTeam.HasStatusEffect(status.StatusId)),
                "filtered unit receives no status");
        }
        if (branch == "save")
        {
            CombatEffectDefinition[] savedStatuses = activeStatuses
                .Where(status => status.SaveAbility != "").ToArray();
            if (_hasDamage)
                _test.True(fact.Targets.Count > 0 && fact.Targets.All(hit => hit.DamageSaveSucceeded),
                    "controlled successful damage saves retain half-damage facts");
            _test.True(fact.Targets.All(hit => savedStatuses.All(status =>
                    !hit.AppliedStatusIds.Contains(status.StatusId))),
                "controlled successful status saves prevent saved statuses");
        }
        if (branch == "height")
            _test.True(fact.AllowedCells.Any(cell => cell.Height == 7)
                && fact.AllowedCells.Any(cell => cell.Height == 2),
                "height facts retain terrain changes");
        if (branch is "normal" or "low_level")
            _test.Eq(fact.RawCells.Max(cell => Math.Max(Math.Abs(cell.Coord.X - _aim.X),
                    Math.Abs(cell.Coord.Y - _aim.Y))), _effective.AreaValue,
                "raw area follows the effective authored radius");
        if (branch == "barrier")
            _test.True(fact.BarrierContacts.Count > 0 && fact.BlockedCells.Count > 0
                && fact.AllowedCells.Count < fact.RawCells.Count,
                "real barrier clips cells and records visible contacts");
        if (branch == "shield")
            _test.True(fact.Targets.Any(hit => hit.ShieldAbsorbed > 0),
                "damage-only shield branch records real absorption");
        if (branch == "kill")
            _test.True(fact.Targets.Any(hit => !hit.TargetAtImpact.IsAlive),
                "damage-only kill branch freezes the real defeated state");
        if (branch == "fizzle")
        {
            _test.Eq(fact.Outcome, BattleGroundImpactOutcome.Interrupted,
                "committed disrupting reaction interrupts the cast");
            _test.Eq(fact.Targets.Count, 0, "interrupted cast has no false targets");
            _test.Eq(fact.RawCells.Count, 0, "interrupted cast has no false area");
        }
        if (fact.Released && branch is "normal" or "low_level")
        {
            BattleGroundImpactTarget targetFact = fact.Targets.Single(hit =>
                hit.TargetBefore.UnitId == _target.unit_id);
            foreach (CombatEffectDefinition status in activeStatuses)
            {
                bool expected = branch != "save";
                _test.Eq(targetFact.AppliedStatusIds.Contains(status.StatusId), expected,
                    $"{_skillId} freezes the real {status.StatusId} result");
                _test.Eq(targetFact.TargetBefore.StatusVisuals?.Any(value => value.StatusId == status.StatusId) == true,
                    false, $"{status.StatusId} is absent before contact");
                if (expected)
                    _test.True(targetFact.TargetAtImpact.StatusVisuals?.Any(value =>
                            value.StatusId == status.StatusId) == true,
                        $"{status.StatusId} is present in the contact snapshot");
            }
        }

        _test.False(_world._runtime_proxy.Advance(10), "presentation pauses combat time");
        bool sawContact = false, statusBodyReaction = false;
        int projectileDepthChecks = 0;
        double manualElapsed = 0;
        BattleSpellVisualProfile visualProfile = (Board._controller.AnimationProfiles
            ?? BattleAnimationProfiles.Production).Resolve(fact.AnimationProfileId,
                BattleOrganicBurstPresentationPlayer.TemplateFor(fact.Style));
        IBattlePresentationStage stagePort = Board._controller;
        Vector2 sourceCoord = new(fact.SourceBefore.Anchor.X
            + (fact.SourceBefore.Footprint.X - 1) * .5f,
            fact.SourceBefore.Anchor.Y + (fact.SourceBefore.Footprint.Y - 1) * .5f);
        Vector2? launch = null;
        bool sequence = Environment.GetEnvironmentVariable("MAGIC_SUPPORT_SEQUENCE") == "1"
            && branch == "normal" && direction == Vector2I.Right;
        var stages = new HashSet<string>();
        string stem = $"{branch}_{player.CastFacing}";
        for (int frame = 0; Panel.IsPresentationPlaying && frame < 240; frame++)
        {
            double manualDelta = branch == "long_frame" ? 10 : .025;
            Panel._Process(manualDelta);
            manualElapsed += Math.Clamp(manualDelta, 0, .04);
            await _wait.NextFrameAsync();
            float travel = (float)Math.Clamp((manualElapsed - visualProfile.ChargeSeconds)
                / Math.Max(.001, player.ContactTime - visualProfile.ChargeSeconds), 0, 1);
            if (player.ProjectileLaunchCaptured)
            {
                if (launch.HasValue)
                    _test.True(player.ProjectileLaunchPoint.IsEqualApprox(launch.Value),
                        "launch point stays frozen after release");
                else launch = player.ProjectileLaunchPoint;
            }
            if (player.Stage == BattleActionPresentationStage.Strike && player.HasMobileCarrier)
            {
                var projectile = Board.FindChild("OrganicBurstProjectile", true, false) as Node2D;
                _test.True(projectile != null, "mobile strike keeps its production carrier attached");
                float depthProgress = motion.Origin switch
                {
                    BattleOrganicOrigin.Sky => 1,
                    BattleOrganicOrigin.Ground => 1 - (1 - travel) * (1 - travel),
                    _ => travel * travel * (3 - 2 * travel),
                };
                Vector2 depthCoord = sourceCoord.Lerp(fact.TargetCoord, depthProgress);
                int expectedDepth = stagePort.PresentationDepth(depthCoord) + 5;
                _test.Eq(projectile?.ZIndex ?? int.MinValue, expectedDepth,
                    "mobile carrier depth follows its current source-to-target coordinate");
                projectileDepthChecks++;
            }
            if (!sawContact && !player.ImpactApplied)
            {
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text, $"{hpBefore}/200",
                    "board HP remains pre-contact");
                _test.True(Board.FindChild("OrganicBurstResult" + _target.unit_id, true, false) == null,
                    "status/damage caption is absent before contact");
            }
            if (player.ImpactApplied && !sawContact)
            {
                sawContact = true;
                _test.Eq(player.AppliedUnitCount, fact.Targets.Count,
                    "one contact projects all committed results exactly once");
                _test.Eq(Token(_target.unit_id).TokenHealthText()?.Text,
                    $"{_target.GetCurrentHp()}/200", "contact synchronizes committed HP");
                foreach (BattleGroundImpactTarget hit in fact.Targets)
                {
                    var caption = Board.FindChild("OrganicBurstResult" + hit.TargetBefore.UnitId,
                        true, false) as BattleDamageCaption;
                    _test.True(caption != null, "each committed target gets one result caption");
                    StringName[] visible = hit.AppliedStatusIds.Where(id => hit.TargetAtImpact.IsAlive
                        && hit.TargetAtImpact.StatusVisuals?.Any(value => value.StatusId == id) == true).ToArray();
                    if (!_hasDamage && visible.Length > 0)
                    {
                        _test.Eq(caption?.Text, "生效", "pure status success uses a truthful main caption");
                        _test.False(caption?.Text == "抵消", "pure status success is never reported as resisted");
                    }
                    if (!_hasDamage && branch == "save"
                        && hit.SaveResults.Any(save => save.HasSave && save.Success))
                        _test.Eq(caption?.Text, "豁免成功",
                            "pure control successful save uses the truthful main caption");
                    string details = caption?.GetNodeOrNull<Label>("Details")?.Text ?? "";
                    foreach (StringName statusId in visible)
                        _test.True(details.Contains(BattleStatusSemanticTable.GetDisplayLabel(statusId)),
                            $"caption names applied status {statusId}");
                }
                BattlePresentationTestFraming.CheckCaptions(_test, Board);
            }
            if (!_hasDamage && branch == "normal" && player.ImpactApplied)
            {
                Sprite2D body = Token(_target.unit_id).TokenBody();
                statusBodyReaction |= !body.Position.IsEqualApprox(bodyPosition)
                    || !body.Scale.IsEqualApprox(bodyScale)
                    || !Mathf.IsEqualApprox(body.Rotation, bodyRotation)
                    || !body.SelfModulate.IsEqualApprox(bodyColor);
            }
            string stage = player.Stage switch
            {
                BattleActionPresentationStage.Anticipation => "charge",
                BattleActionPresentationStage.Strike => "flight",
                BattleActionPresentationStage.Impact => "contact",
                _ => "recovery",
            };
            if ((branch == "normal" || (branch is "height" or "near" or "far") && stage == "contact")
                && stages.Add(stage))
                await Capture(stem + "_" + stage);
            if (branch == "normal" && stage == "flight" && travel >= .45f
                && stages.Add("flight_mid"))
                await Capture(stem + "_flight_mid");
            if (sequence) await Capture($"sequence_{frame:D3}");
            if (branch == "cancel_pre" && frame == 1) Panel.CancelPresentationPlayback();
            if (branch == "cancel_post" && player.ImpactApplied) Panel.CancelPresentationPlayback();
        }
        _test.False(Panel.IsPresentationPlaying, "playback completes or cancels");
        if (branch == "normal" && player.HasMobileCarrier)
            _test.True(projectileDepthChecks > 0,
                "each directional mobile cast verifies at least one in-flight depth");
        if (!_hasDamage && branch == "normal")
            _test.Eq(statusBodyReaction, motion.TargetReaction != BattleOrganicTargetReaction.Recoil,
                "pure status contact shows only its authored non-damage body reaction");
        _test.Eq(_state.timeline.current_tu, tu, "visuals do not advance TU");
        _test.Eq(_actor.GetCurrentAp(), settledAp, "visuals do not spend AP");
        _test.Eq(_actor.GetCurrentMp(), settledMp, "visuals do not spend MP");
        _test.Eq(_actor.GetCurrentStamina(), settledStamina, "visuals do not spend stamina");
        _test.Eq(_actor.GetCurrentAura(), settledAura, "visuals do not spend aura");
        _test.Eq(TemporaryEffects(Board), 0, "all temporary nodes and audio are removed");
        _test.Eq(Board._controller.PersistentTerrainFieldCount, 0,
            "single ground impact leaves no terrain visual");
        if (fact.Released && branch is not "cancel_pre" and not "cancel_post")
            _test.True(sawContact, "released impact reaches the production contact stage");
        if (branch is "cancel_pre" or "cancel_post")
        {
            foreach (CombatEffectDefinition status in activeStatuses)
            {
                _test.True(_target.HasStatusEffect(status.StatusId),
                    $"{branch} keeps the already committed {status.StatusId} runtime status");
                BattleGroundImpactTarget targetFact = fact.Targets.Single(hit =>
                    hit.TargetBefore.UnitId == _target.unit_id);
                _test.True(targetFact.TargetAtImpact.StatusVisuals?.Any(value =>
                        value.StatusId == status.StatusId) == true,
                    $"{branch} restores the committed {status.StatusId} presentation snapshot");
            }
        }
        foreach (BattleUnitState unit in _units)
            _test.Eq(unit.GetAnchorCoord(), anchors[unit.unit_id],
                "complete/cancel leaves every authoritative anchor unchanged");
        foreach (BattleUnitState unit in _units.Where(unit => unit.IsAlive()))
        {
            Node2D token = Token(unit.unit_id);
            Sprite2D body = token.TokenBody();
            _test.True(Token(unit.unit_id).Position.IsEqualApprox(positions[unit.unit_id]),
                "final position remains committed");
            _test.True(body.Position.IsEqualApprox(bodyPositions[unit.unit_id])
                && body.Scale.IsEqualApprox(bodyScales[unit.unit_id])
                && Mathf.IsEqualApprox(body.Rotation, bodyRotations[unit.unit_id])
                && body.SelfModulate.IsEqualApprox(bodyColors[unit.unit_id]),
                "complete/cancel restores every surviving token body property");
            _test.Eq(Token(unit.unit_id).TokenHealthText()?.Text,
                $"{unit.GetCurrentHp()}/200", "complete/cancel restores committed health");
            IReadOnlyList<BattleStatusVisualSnapshot> statuses =
                BattleActionUnitSnapshotCapture.StatusVisuals(unit);
            _test.Eq(token.GetNodeOrNull("FrostShell") != null,
                statuses.Any(status => status.StatusId == "frozen" && status.Count > 0),
                "complete/cancel frost visual matches the authoritative status");
            _test.Eq(token.GetNodeOrNull("FearWisps") != null,
                statuses.Any(status => status.StatusId == "frightened" && status.Count > 0),
                "complete/cancel fear visual matches the authoritative status");
        }
        if (branch == "normal") await Capture(stem + "_finished");
        _cases++;
        ConsoleProcessOutput.WriteStandard($"NATIVE {_skillId} {stem}: completed");
    }

    private Node2D Token(StringName id) => Board.unit_layer.GetNodeOrNull<Node2D>(id.ToString());

    private static BattleUnitState Unit(string id, string faction, Vector2I coord, string sprite, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 3, hp);
        unit.battle_sprite_asset_id = sprite;
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("action_points", 3);
        unit.attribute_snapshot.SetValue("hp_max", 200);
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
        string directory = Environment.GetEnvironmentVariable("MAGIC_SUPPORT_CAPTURE_DIR");
        if (!string.IsNullOrEmpty(directory))
            directory = System.IO.Path.Combine(directory, _skillId.ToString()[5..]);
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        await _wait.NextFrameAsync();
        RenderingServer.ForceDraw();
        System.IO.Directory.CreateDirectory(directory);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")),
            Error.Ok, "native support/control capture");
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
