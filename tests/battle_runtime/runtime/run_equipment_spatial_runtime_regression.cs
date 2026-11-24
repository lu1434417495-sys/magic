using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_spatial_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestSpatialAuthoringRejectsInvalidContracts();
            TestCompletedTeleportFactsAndCooldowns();
            TestTeleportAuraCooldownFollowsTransferredInstance();
            TestCommitPrecedesLandingAndNeverRefunds();
            TestPhasePathsCarryWallBudgetAndReserveTransit();
            TestPhaseOverlayCannotOverrideOtherObstacles();
            TestFormOnlyReplacesItsOwnPermissionGroup();
            TestFormCheckpointsAndTrueSight();
            TestCoarseTimelineKeepsFormCheckpoints();
            TestReactionRejectsDistanceOnlyAndHiddenRanking();
            TestCloneIsolation();
            TestDetachedReactionAndSourceCleanup();
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        finally { TrueRandomSeedService.ClearDeterministicForTests(); }
        RequestTestExit(_test.Finish("Equipment spatial runtime regression"));
    }
    private void TestSpatialAuthoringRejectsInvalidContracts()
    {
        const string activate = "equipment_void_walker_void_incarnation", end = "equipment_void_walker_end_void_incarnation";
        var context = new EquipmentAbilityContentValidationContext
        {
            KnownSkillDefinitions = GameSessionTestFactory.GetProcessSnapshot().Skills,
            KnownStatusIds = new HashSet<StringName> { "madness" },
        };
        EquipmentSpatialProfileImportModel Form(string activation = activate, string ending = end, string status = "madness", int interval = 120, int statusDuration = 60,
            string profile = "form", string group = "group", int uses = 0, int damage = 0) => new()
        {
            profile_id = profile, group_id = group, kind = "form", activation_skill_id = activation, end_skill_id = ending, status_id = status,
            duration_tu = 300, radius = 12, check_interval_tu = interval, save_dc = 15, check_status_duration_tu = statusDuration,
            uses_per_battle = uses, damage_percent = damage,
        };
        List<string> Validate(EquipmentSpatialProfileImportModel profile, bool grants = true)
        {
            var errors = new List<string>();
            EquipmentAbilityBindingValidator.ValidateSpatialProfiles(new()
            {
                binding_id = "spatial_validation", spatial_profiles = new[] { profile },
                granted_actions = grants ? new[]
                {
                    new EquipmentGrantedActionImportModel { granted_kind = "skill", skill_id = activate },
                    new EquipmentGrantedActionImportModel { granted_kind = "skill", skill_id = end },
                    new EquipmentGrantedActionImportModel { granted_kind = "skill", skill_id = "equipment_void_walker_toggle_evasion" },
                } : Array.Empty<EquipmentGrantedActionImportModel>(),
            }, context, errors);
            return errors;
        }
        _test.Eq(Validate(Form()).Count, 0, "A valid form uses known activation/end grants and a known applied status.");
        foreach (var invalid in new[]
        {
            Form(activation: null), Form(activation: ""), Form(ending: null), Form(ending: " "), Form(status: null),
            Form(profile: null), Form(group: ""), Form(interval: 121), Form(statusDuration: 61), Form(uses: -1), Form(damage: -1),
        })
            _test.True(Validate(invalid).Any(e => e.Contains("EQA_SPATIAL_PROFILE_INVALID")), "Null/empty IDs, negative fields, and non-granular check TU values fail before projection.");
        _test.True(Validate(null).Any(e => e.Contains("EQA_SPATIAL_PROFILE_INVALID")), "A null spatial profile reports a validation error instead of throwing.");
        _test.True(Validate(Form(), grants: false).Any(e => e.Contains("EQA_SPATIAL_SKILL_NOT_GRANTED")), "Form controls must be granted by their own binding.");
        _test.True(Validate(Form(activation: "unknown_skill")).Any(e => e.Contains("EQA_REFERENCE_UNKNOWN_SKILL")), "An unknown activation skill cannot silently publish.");
        _test.True(Validate(Form(ending: "unknown_skill")).Any(e => e.Contains("EQA_REFERENCE_UNKNOWN_SKILL")), "An unknown early-end skill cannot silently publish.");
        _test.True(Validate(Form(status: "unknown_status")).Any(e => e.Contains("EQA_REFERENCE_UNKNOWN_STATUS")), "Form failure status must exist in the status catalog.");
        var reaction = new EquipmentSpatialProfileImportModel { profile_id = "reaction", group_id = "reaction", kind = "reaction_blink",
            radius = 2, uses_per_battle = 2, activation_skill_id = "equipment_void_walker_toggle_evasion" };
        _test.Eq(Validate(reaction).Count, 0, "Reaction toggle with its own known grant remains legal.");
        _test.True(Validate(reaction, grants: false).Any(e => e.Contains("EQA_SPATIAL_SKILL_NOT_GRANTED")), "Reaction toggle cannot borrow a grant from another binding.");
        _test.Eq(Validate(new EquipmentSpatialProfileImportModel { profile_id = "aura", group_id = "aura", kind = "teleport_aura",
            duration_tu = 60, cooldown_tu = 120, status_id = "presentation_only_shelter" }).Count, 0,
            "Teleport aura presentation identities do not require an applied status definition.");
    }

    private void TestCompletedTeleportFactsAndCooldowns()
    {
        using var grid = new BattleGridService();
        var state = Board(7, 1);
        var unit = Unit(state, grid, "owner", "player", 0, 0);
        var phase = Profile(EquipmentSpatialProfileKind.Phase, "phase", 60, 120);
        unit.EquipmentSpatialState.Sources = new[] { Source(phase), Source(Profile(EquipmentSpatialProfileKind.SpellEmpowerment, "spell", 60) with { DamagePercent = 30 }) };
        grid.MoveUnitForce(state, unit, new(1, 0));
        var fact = new BattleSuccessfulTeleportFact(1, unit.unit_id, BattleTeleportReason.SelfVoluntary, new(0, 0), new(1, 0), new(1, 0), true, true, true);
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, fact, null);
        _test.True(BattleEquipmentSpatialRules.IsPhaseActive(unit, 59), "Successful voluntary teleport grants 60 TU phase.");
        _test.False(BattleEquipmentSpatialRules.IsPhaseActive(unit, 60), "Phase expires exactly at 60 TU.");
        _test.Eq(unit.EquipmentSpatialState.SpellEmpowermentPercent, 30, "Teleport arms the next damage spell once.");
        BattleEquipmentSpatialRules.ConsumeWallBudget(unit, 0);
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, fact, null);
        _test.Eq(BattleEquipmentSpatialRules.WallBudget(unit, 0), 0, "Duplicate displacement cannot replenish wall budget.");
        state.timeline.current_tu = 120;
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, fact with { DisplacementId = 2, FinalPosition = new(2, 0) }, null);
        _test.Eq(unit.EquipmentSpatialState.Cooldowns["phase:Phase"], 120, "Pushed-away landing does not restart cooldown.");
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, fact with { DisplacementId = 3, Reason = BattleTeleportReason.EnemyForced }, null);
        _test.False(BattleEquipmentSpatialRules.IsPhaseActive(unit, 120), "Enemy forced teleport never grants phase.");
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, fact with { DisplacementId = 4 }, null);
        _test.Eq(unit.EquipmentSpatialState.Cooldowns["phase:Phase"], 240, "Next independent qualified displacement restarts cooldown.");
    }
    private void TestTeleportAuraCooldownFollowsTransferredInstance()
    {
        using var grid = new BattleGridService();
        var state = Board(6, 1);
        var first = Unit(state, grid, "first", "player", 0, 0);
        var second = Unit(state, grid, "second", "player", 3, 0);
        var profile = Profile(EquipmentSpatialProfileKind.TeleportAura, "aura", 60, 120) with { Radius = 0, StatusId = "shelter" };
        first.EquipmentSpatialState.Sources = new[] { new BattleEquipmentSpatialSource("first_source", "first_budget", "binding", profile, "shared_badge") };
        grid.MoveUnitForce(state, first, new(1, 0));
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid,
            new(1, first.unit_id, BattleTeleportReason.SelfVoluntary, new(0, 0), new(1, 0), new(1, 0), true, true, true), null);
        _test.Eq(first.EquipmentSpatialState.AuraGrants.Count, 1, "The initial wearer grants the badge shelter on a qualified teleport.");
        _test.Eq(first.EquipmentSpatialState.Cooldowns.Count, 0, "Badge cooldown is not stored on the old wearer.");
        var owner = BattleEquipmentUsageOwnerKey.EquipmentInstance("shared_badge");
        StringName usageId = "spatial_teleport_aura:binding:aura";
        _test.Eq(state.GetEquipmentPeriodCooldownUntilTu(owner, usageId), 120, "The battle instance ledger owns the badge cooldown.");
        first.EquipmentSpatialState.ClearSources();
        second.EquipmentSpatialState.Sources = new[] { new BattleEquipmentSpatialSource("second_source", "second_budget", "binding", profile, "shared_badge") };
        state.timeline.current_tu = 119;
        grid.MoveUnitForce(state, second, new(4, 0));
        var transferredFact = new BattleSuccessfulTeleportFact(1, second.unit_id, BattleTeleportReason.SelfVoluntary,
            new(3, 0), new(4, 0), new(4, 0), true, true, true);
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, transferredFact, null);
        _test.Eq(second.EquipmentSpatialState.AuraGrants.Count, 0, "Transferring the same badge cannot refresh its cooldown before 120 TU.");
        var detached = BattleDetachedPreviewState.Create(state);
        detached.State.timeline.current_tu = 120;
        var secondCopy = detached.GetUnit(second.unit_id);
        grid.MoveUnitForce(detached.State, secondCopy, new(3, 0));
        var readyFact = transferredFact with { DisplacementId = 2, Origin = new(4, 0), CommittedLanding = new(3, 0), FinalPosition = new(3, 0) };
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(detached.State, grid, readyFact, null);
        _test.Eq(secondCopy.EquipmentSpatialState.AuraGrants.Count, 1, "Detached preview can activate the transferred badge exactly at expiry.");
        _test.Eq(detached.State.GetEquipmentPeriodCooldownUntilTu(owner, usageId), 240, "Detached preview updates its own copied ledger.");
        _test.Eq(state.GetEquipmentPeriodCooldownUntilTu(owner, usageId), 120, "Detached badge activation leaves the real instance cooldown unchanged.");
        _test.Eq(second.EquipmentSpatialState.AuraGrants.Count, 0, "Detached preview does not grant shelter to the real wearer.");
        state.timeline.current_tu = 120;
        grid.MoveUnitForce(state, second, new(3, 0));
        BattleEquipmentSpatialRuntime.OnSuccessfulTeleport(state, grid, readyFact, null);
        _test.Eq(second.EquipmentSpatialState.AuraGrants.Count, 1, "The transferred physical badge activates normally at 120 TU.");
        _test.Eq(state.GetEquipmentPeriodCooldownUntilTu(owner, usageId), 240, "The next real activation restarts the same instance's 120 TU cooldown.");
    }

    private void TestCommitPrecedesLandingAndNeverRefunds()
    {
        using var grid = new BattleGridService();
        var state = Board(4, 1);
        var unit = Unit(state, grid, "owner", "player", 0, 0);
        int consumed = 0;
        var blocked = BattleGroundRelocationService.ExecuteVoluntaryTeleport(state, grid, unit, new(1, 0), BattleTeleportReason.ReactionVoluntary, null,
            (_, _, _, _) => false, null, () => consumed++);
        _test.False(blocked.PositionCommitted, "Blocked boundary has no actual landing commit.");
        _test.Eq(consumed, 0, "Blocked boundary does not consume use.");
        var fact = BattleGroundRelocationService.ExecuteVoluntaryTeleport(state, grid, unit, new(1, 0), BattleTeleportReason.ReactionVoluntary, null,
            (_, _, _, _) => true, (actor, _, _) => { _test.Eq(consumed, 1, "Use consumed before landing reactions."); actor.SetCurrentHp(0); }, () => consumed++);
        _test.True(fact.PositionCommitted, "Lethal landing preserves actual displacement fact.");
        _test.False(BattleEquipmentSpatialRules.IsQualifiedTeleport(fact), "Lethal landing cannot grant secondary buffs.");
        _test.Eq(consumed, 1, "Lethal landing does not refund real teleport use.");
    }
    private void TestPhasePathsCarryWallBudgetAndReserveTransit()
    {
        using var grid = new BattleGridService();
        var state = Board(5, 1);
        var unit = Unit(state, grid, "owner", "player", 0, 0);
        var blocker = Unit(state, grid, "blocker", "enemy", 1, 0);
        unit.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        Wall(state, new(2, 0), true);
        var path = grid.ResolveUnitMovePathTyped(state, unit, new(0, 0), new(4, 0), 8, null);
        _test.True(path.Allowed, "Phase path crosses unit and one declared temporary wall.");
        using var movementQuery = new BattleMovementQueryService();
        movementQuery.Setup(1, state, grid, (_, _, _) => 1);
        var query = movementQuery.resolve_current_turn_path_target(unit.unit_id, new(0, 0), new(4, 0), 1);
        _test.True(query.Ok, "AI movement query shares phase path permissions.");
        _test.Eq(query.TargetCoord, new Vector2I(0, 0), "AI path prefix does not end in an occupied transit cell when budget stops there.");
        Wall(state, new(3, 0), true);
        _test.False(grid.ResolveUnitMovePathTyped(state, unit, new(0, 0), new(4, 0), 8, null).Allowed,
            "Path search cannot spend the same wall budget twice at different coordinates.");
        _test.False(grid.ResolveUnitMovePathTyped(state, unit, new(0, 0), new(1, 0), 8, null).Allowed,
            "Occupied cells never become a legal path endpoint.");
        using (var transit = new BattleGridService.UnitTransitScope(grid, state, unit, true))
        {
            _test.True(transit.ValidateSegment(new[] { new Vector2I(0, 0), new Vector2I(1, 0), new Vector2I(2, 0) }, 1), "Transit validates through next legal endpoint.");
            _test.True(transit.Move(new(1, 0), false), "Transit can pass the occupied intermediate cell.");
            _test.Eq(state.GetCell(new(1, 0)).occupant_unit_id, blocker.unit_id, "Transit never overwrites another unit's occupancy.");
            unit.EquipmentSpatialState.Permissions.Clear();
            _test.False(transit.Move(new(2, 0), true), "Lost phase qualification terminates the segment.");
        }
        _test.Eq(unit.GetAnchorCoord(), new Vector2I(0, 0), "Interrupted transit restores last committed legal anchor.");
        unit.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        Wall(state, new(2, 0), false);
        _test.False(grid.ResolveUnitMovePathTyped(state, unit, new(0, 0), new(3, 0), 8, null).Allowed, "Unmarked temporary walls remain blocked.");
    }
    private void TestPhaseOverlayCannotOverrideOtherObstacles()
    {
        using var grid = new BattleGridService();
        var state = Board(3, 1);
        var unit = Unit(state, grid, "owner", "player", 0, 0);
        unit.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        state.PutTemporaryEdgeFeature(new()
        {
            OriginCoord = new(0, 0), Direction = Vector2I.Right, BindingId = "ordinary_wall", ActionId = "ordinary", ExpiresAtTu = 600,
            Feature = new() { feature_kind = "wall", render_kind = "wall", render_layers = 1, blocks_move = true, blocks_occupancy = true },
        }, true, 20);
        Wall(state, new(0, 0), true);
        _test.False(grid.CanPhaseStep(state, unit, new(0, 0), new(1, 0), 1, out _),
            "A phase-passable overlay cannot lend permission to an ordinary wall on the same edge.");
        var separate = Board(3, 1);
        var actor = Unit(separate, grid, "actor", "player", 0, 0);
        actor.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        Wall(separate, new(0, 0), true);
        var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "barrier", ProfileId = "barrier",
            SourceUnitId = "other", AnchorCoord = new(0, 0), RadiusCells = 0, AreaPattern = "diamond", RemainingTu = 240 };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "layer", Order = 1 } });
        separate.PutLayeredBarrierField("barrier", barrier);
        _test.False(grid.CanPhaseStep(separate, actor, new(0, 0), new(1, 0), 1, out _),
            "An explicit phase wall cannot bypass a layered-barrier boundary on the same edge.");
        separate.RemoveLayeredBarrierFieldPayload("barrier");
        // Unit placement derives legality from terrain plus movement tags; passable is only
        // the global/no-unit projection and does not override a unit's terrain capability.
        separate.GetCell(new(1, 0)).SetBaseTerrain("deep_water");
        _test.False(grid.CanPlaceFootprint(separate, new(1, 0), actor.GetFootprintSize(), actor.unit_id, actor),
            "The fixture terrain is impassable under the canonical unit placement rules.");
        _test.False(grid.CanPhaseStep(separate, actor, new(0, 0), new(1, 0), 1, out _),
            "An explicit phase wall cannot bypass the unit's deep-water movement restriction.");
    }
    private void TestFormOnlyReplacesItsOwnPermissionGroup()
    {
        using var grid = new BattleGridService();
        var state = Board(3, 1);
        var unit = Unit(state, grid, "owner", "player", 0, 0);
        var form = Profile(EquipmentSpatialProfileKind.Form, "form", 300) with { GroupId = "shared_group", ActivationSkillId = "activate", EndSkillId = "end" };
        unit.EquipmentSpatialState.Sources = new[] { Source(form) };
        unit.EquipmentSpatialState.Permissions["shared_group"] = new("phase", 60, false, 0, 0, 0);
        var foreign = new BattleSpatialPermission("foreign", 180, false, 0, 1, 0);
        unit.EquipmentSpatialState.Permissions["other_group"] = foreign;
        unit.EquipmentSpatialState.Cooldowns["shared_group:Phase"] = 120;
        BattleEquipmentSpatialRuntime.OnGrantedSkill(new() { SourceUnit = unit, BindingId = "binding", SkillId = "activate", BattleState = state });
        _test.True(unit.EquipmentSpatialState.Permissions["shared_group"].Form, "Form replaces its own group's phase permission.");
        _test.Eq(unit.EquipmentSpatialState.Permissions["other_group"], foreign, "Form activation preserves unrelated permission groups.");
        _test.Eq(unit.EquipmentSpatialState.Cooldowns["shared_group:Phase"], 120, "Form activation does not reset the phase cooldown.");
        BattleEquipmentSpatialRuntime.OnGrantedSkill(new() { SourceUnit = unit, BindingId = "binding", SkillId = "end", BattleState = state });
        _test.False(unit.EquipmentSpatialState.Permissions.ContainsKey("shared_group"), "Ending form does not restore the overwritten phase.");
        _test.Eq(unit.EquipmentSpatialState.Permissions["other_group"], foreign, "Ending form preserves unrelated permission groups.");
    }

    private void TestFormCheckpointsAndTrueSight()
    {
        using var grid = new BattleGridService();
        var state = Board(15, 1);
        var unit = Unit(state, grid, "owner", "player", 0, 0);
        var enemy = Unit(state, grid, "invisible", "enemy", 5, 0);
        enemy.ConcealmentState.Invisible = new() { SourceKey = "invisibility", ExpiresAtTu = 600 };
        var form = Profile(EquipmentSpatialProfileKind.Form, "form", 300) with { Radius = 12, CheckIntervalTu = 120, SaveDc = 15, CheckStatusDurationTu = 60, StatusId = "madness" };
        unit.EquipmentSpatialState.Sources = new[] { Source(form) };
        unit.EquipmentSpatialState.Permissions["form"] = new("form", 300, true, 0, 1, 0);
        _test.True(BattleObservationRules.ResolveForFaction(state, grid, "player", enemy).IsVisible, "Form reveals invisibility within ordinary clear line and range.");
        _test.False(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, unit, enemy), "True sight removes invisibility attack disadvantage.");
        enemy.ConcealmentState.SmokeFields.Add(new() { SourceKey = "smoke", ExpiresAtTu = 500, Cells = new() { new(3, 0) } });
        _test.False(BattleObservationRules.ResolveForFaction(state, grid, "player", enemy).CanTarget, "True sight does not reveal through smoke.");
        int checks = 0, statuses = 0;
        foreach (int now in new[] { 119, 120, 120, 239, 240, 299, 300 })
        {
            state.timeline.current_tu = now;
            BattleEquipmentSpatialRuntime.AdvanceTime(state, (_, dc) => { checks++; _test.Eq(dc, 15, "Form uses configured Will DC."); return false; }, (_, status, duration) => { statuses++; _test.Eq(duration, 60, "Failed checkpoint uses 60 TU status."); });
        }
        _test.Eq(checks, 2, "Form saves once each at 120 and 240 TU, never per activation.");
        _test.Eq(statuses, 2, "Failed checks route through one canonical status callback each.");
        _test.False(BattleEquipmentSpatialRules.IsFormActive(unit, 300), "Expiry removes form before same-TU queries.");
    }
    private void TestCoarseTimelineKeepsFormCheckpoints()
    {
        var runtime = new BattleRuntimeModule();
        var state = BattleTestFixture.BuildFlatState("spatial_coarse_timeline", new(5, 5));
        try
        {
            var form = Profile(EquipmentSpatialProfileKind.Form, "form", 300) with
                { ActivationSkillId = "activate", CheckIntervalTu = 120, SaveDc = 1, StatusId = "madness", CheckStatusDurationTu = 60 };
            runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                { ["binding"] = new() { BindingId = "binding", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { form })} });
            var unit = BattleTestFixture.BuildUnit("holder", "ally", new(1, 1), currentHp: 100);
            var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(4, 4), currentHp: 100);
            unit.attribute_snapshot.SetValue("willpower", 20);
            unit.attribute_snapshot.SetValue("willpower_modifier", 5);
            unit.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
                { EffectiveInstanceKey = "instance", EquipmentDefId = "item", SourceEquipmentInstanceId = "instance",
                  SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment, AbilityIds = new List<StringName> { "binding" } } }, null);
            BattleTestFixture.InstallUnits(state, new[] { unit }, new[] { enemy });
            runtime.SetupStateForTests(state);
            using var batch = new BattleEventBatch();
            runtime.OnEquipmentTemporalGrantedSkill(new() { SourceUnit = unit, BindingId = "binding", SkillId = "activate", BattleState = state, Batch = batch });
            _test.True(runtime.HasEquipmentDamageAuras(), "Active spatial form requests exact TU stepping even without a damage aura.");
            TrueRandomSeedService.ConfigureDeterministicForTests(764);
            int first = TrueRandomSeedService.RandiRange(1, 20), second = TrueRandomSeedService.RandiRange(1, 20);
            _test.True(first > 1 && second > 1, "Deterministic fixture avoids failed-save status processing.");
            long expectedNextRandom = TrueRandomSeedService.GenerateSeed();
            TrueRandomSeedService.ConfigureDeterministicForTests(764);
            BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch,
                BattleEffectOrigin.Timeline("timeline_tick"),
                () => runtime._timeline_driver.ApplyTimelineStep(batch, 300));
            _test.Eq(TrueRandomSeedService.GenerateSeed(), expectedNextRandom, "One coarse 300 TU step executes exactly the 120 and 240 TU saves before expiry.");
            _test.Eq(state.timeline.current_tu, 300, "Coarse stepping preserves the requested total elapsed TU.");
            _test.False(BattleEquipmentSpatialRules.IsFormActive(unit, 300), "Form expires at 300 TU after both checkpoints.");
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
            BattleTestFixture.DisposeBattleFixture(runtime, state);
        }
    }

    private void TestReactionRejectsDistanceOnlyAndHiddenRanking()
    {
        using var grid = new BattleGridService();
        var state = Board(7, 3);
        var unit = Unit(state, grid, "owner", "player", 3, 1);
        var attacker = Unit(state, grid, "attacker", "enemy", 0, 1);
        unit.EquipmentSpatialState.Sources = new[] { Source(Profile(EquipmentSpatialProfileKind.ReactionBlink, "blink") with { Radius = 2, UsesPerBattle = 2 }) };
        bool attempted = false;
        _test.False(BattleEquipmentSpatialRuntime.TryReactionBlink(state, grid, unit, attacker, 1, null, _ => true,
            (_, _) => { attempted = true; return default; }), "Merely farther from attacker is not a safety improvement.");
        _test.False(attempted, "Distance-only candidates never invoke relocation.");
        var hidden = Unit(state, grid, "hidden", "enemy", 4, 0);
        hidden.ConcealmentState.Hidden = new() { SourceKey = "hide", ExpiresAtTu = 500 };
        Vector2I selected = default;
        BattleEquipmentSpatialRuntime.TryReactionBlink(state, grid, unit, attacker, 2, null, c => c.X < 4,
            (cell, _) => { selected = cell; return default; });
        _test.Eq(selected, new Vector2I(4, 0), "Unrevealed occupancy does not affect deterministic candidate ranking; actual collision remains a commit-time check.");
        _test.Eq(unit.EquipmentSpatialState.Uses.Count, 0, "A failed selected landing consumes no uses.");
    }
    private void TestDetachedReactionAndSourceCleanup()
    {
        using var grid = new BattleGridService();
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        var state = Board(7, 3);
        var unit = Unit(state, grid, "owner", "player", 3, 1);
        var attacker = Unit(state, grid, "attacker", "enemy", 2, 1);
        unit.EquipmentSpatialState.Sources = new[] { Source(Profile(EquipmentSpatialProfileKind.ReactionBlink, "blink") with { Radius = 2, UsesPerBattle = 2 }) };
        var originalNonce = state.attack_roll_nonce;
        var detached = BattleDetachedPreviewState.Create(state);
        var targetCopy = detached.GetUnit(unit.unit_id);
        TrueRandomSeedService.ConfigureDeterministicForTests(151);
        long expectedNextRandom = TrueRandomSeedService.GenerateSeed();
        TrueRandomSeedService.ConfigureDeterministicForTests(151);
        _test.True(runtime.TrySpatialReaction(new()
        {
            BattleState = detached.State, Attacker = detached.GetUnit(attacker.unit_id), Target = targetCopy, RootActionId = 77,
            IsPreview = true, IsDetachedPreview = true,
            IncomingAttackLegalInDetachedState = (board, source, target) => grid.GetDistanceBetweenUnits(source, target) <= 1,
        }), "Detached preview executes the same safe reaction candidate.");
        _test.True(grid.GetDistanceBetweenUnits(detached.GetUnit(attacker.unit_id), targetCopy) > 1, "Detached target position invalidates the original melee attack.");
        _test.Eq(targetCopy.EquipmentSpatialState.Uses["blink"], 1, "Detached reaction consumes its own budget.");
        _test.Eq(unit.EquipmentSpatialState.Uses.Count, 0, "Preview never spends the live reaction budget.");
        _test.Eq(unit.GetAnchorCoord(), new Vector2I(3, 1), "Preview never relocates the live target.");
        _test.Eq(state.attack_roll_nonce, originalNonce, "Preview does not advance the real attack random stream.");
        _test.Eq(TrueRandomSeedService.GenerateSeed(), expectedNextRandom, "Detached reaction leaves the canonical real RNG stream unchanged.");
        TrueRandomSeedService.ClearDeterministicForTests();
        unit.EquipmentSpatialState.Permissions["phase"] = new("removed", 60, false, 0, 1, 0);
        attacker.EquipmentSpatialState.AuraGrants["grant"] = new(unit.unit_id, "removed", 60, "shelter");
        unit.EquipmentSpatialState.Uses["blink"] = 1;
        unit.EquipmentSpatialState.Cooldowns["phase:Phase"] = 120;
        BattleEquipmentSpatialRuntime.Reconcile(state, new BattleEquipmentAbilityRuntimeService(), grid);
        _test.Eq(unit.EquipmentSpatialState.Permissions.Count, 0, "Source removal clears phase immediately.");
        _test.Eq(attacker.EquipmentSpatialState.AuraGrants.Count, 0, "Source removal clears this source's remote blessing.");
        _test.Eq(unit.EquipmentSpatialState.Uses["blink"], 1, "Removing and re-equipping does not reset battle usage.");
        _test.Eq(unit.EquipmentSpatialState.Cooldowns["phase:Phase"], 120, "Removing source does not reset cooldown.");
    }

    private void TestCloneIsolation()
    {
        var state = new BattleEquipmentSpatialState();
        state.AttemptedRootActions.Add(1);
        state.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        var clone = state.Clone();
        clone.AttemptedRootActions.Add(2);
        clone.Permissions["phase"] = clone.Permissions["phase"] with { WallEdgesRemaining = 0 };
        _test.Eq(state.AttemptedRootActions.Count, 1, "Detached root attempt ledger is isolated.");
        _test.Eq(state.Permissions["phase"].WallEdgesRemaining, 1, "Detached phase budget is isolated.");
    }
    private static EquipmentSpatialProfileDefinition Profile(EquipmentSpatialProfileKind kind, string id, int duration = 0, int cooldown = 0) => new()
        { Kind = kind, ProfileId = id, GroupId = id, DurationTu = duration, CooldownTu = cooldown };
    private static BattleEquipmentSpatialSource Source(EquipmentSpatialProfileDefinition profile) => new(profile.ProfileId.ToString(), profile.GroupId.ToString(), "binding", profile, "instance");
    private static BattleState Board(int width, int height)
    {
        var state = new BattleState { battle_id = "spatial_test", map_size = new(width, height), timeline = new() };
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            state.SetCell(new(x, y), new BattleCellState { coord = new(x, y), base_terrain = "land", passable = true });
        return state;
    }
    private static BattleUnitState Unit(BattleState state, BattleGridService grid, string id, string faction, int x, int y)
    {
        var unit = BattleUnitTestBuilder.Create(id).InFaction(faction).At(new(x, y)).WithVitals(100, 100).Build();
        state.SetUnit(unit);
        grid.PlaceUnit(state, unit, new(x, y), true);
        return unit;
    }
    private static void Wall(BattleState state, Vector2I origin, bool passable) => state.PutTemporaryEdgeFeature(new()
    {
        OriginCoord = origin, Direction = Vector2I.Right, BindingId = "wall", ActionId = "apply_wall", CreatedAtTu = 0, ExpiresAtTu = 600,
        Feature = new() { feature_kind = "wall", render_kind = "wall", render_layers = 1, blocks_move = true, blocks_occupancy = true, blocks_los = true, phase_passable = passable },
    }, true, 20);
}
