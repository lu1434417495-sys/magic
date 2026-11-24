using System;
using Godot;

public partial class run_equipment_unit_transit_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => Run();
    private void Run()
    {
        BattleState state = null;
        try
        {
            using var grid = new BattleGridService();
            state = BattleTestFixture.BuildFlatState("unit_transit", new(5, 3));
            var actor = Unit("actor", new(0, 1));
            var blocker = Unit("blocker", new(1, 1));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { blocker });
            var transitSources = new[] { new BattleEquipmentStealthSource("pass", "owner", "binding",
                new EquipmentStealthProfileDefinition { ProfileId = "pass", IgnoreUnitObstacles = true }) };
            actor.EquipmentStealthState.Sources = transitSources;
            _test.True(grid.CanUnitStepBetweenAnchors(state, actor, new(0, 1), new(1, 1)), "transit path may pass intermediate unit");
            _test.False(grid.CanPlaceUnit(state, actor, new(1, 1)), "the same occupied cell is never a valid landing");
            using (var transit = new BattleGridService.UnitTransitScope(grid, state, actor, true))
            {
                _test.True(transit.Move(new(1, 1), false), "canonical transit commits intermediate anchor");
                _test.Eq(actor.GetAnchorCoord(), new Vector2I(1, 1), "terrain and position reactions see actual traversed anchor");
                _test.Eq(grid.GetCellState(state, new(1, 1)).occupant_unit_id, blocker.unit_id, "transit preserves blocker occupant");
                _test.Eq(grid.GetCellState(state, new(0, 1)).occupant_unit_id, actor.unit_id, "last legal landing remains reserved");
                actor.EquipmentStealthState.Sources = Array.Empty<BattleEquipmentStealthSource>();
                _test.True(transit.Move(new(2, 1), true), "committed transit permission survives source expiration");
            }
            _test.Eq(actor.GetAnchorCoord(), new Vector2I(2, 1), "successful transit ends on the legal destination");
            _test.Eq(grid.GetCellState(state, new(0, 1)).occupant_unit_id, new StringName(""), "successful landing releases previous reserve");
            using (var expiredSource = new BattleGridService.UnitTransitScope(grid, state, actor, true))
                _test.False(expiredSource.Move(new(1, 1), false), "a new transit scope cannot reuse expired ordinary permission just because enabled is true");
            _test.Eq(actor.GetAnchorCoord(), new Vector2I(2, 1), "rejected unqualified transit leaves the legal anchor unchanged");
            actor.EquipmentStealthState.Sources = transitSources;
            using (var interrupted = new BattleGridService.UnitTransitScope(grid, state, actor, true))
                _test.True(interrupted.Move(new(1, 1), false), "interrupted segment entered occupied cell");
            _test.Eq(actor.GetAnchorCoord(), new Vector2I(2, 1), "interrupt restores the last legal empty anchor");
            _test.Eq(grid.GetCellState(state, new(1, 1)).occupant_unit_id, blocker.unit_id, "interrupt cannot erase another unit");
            using (var cannotLand = new BattleGridService.UnitTransitScope(grid, state, actor, true))
                _test.False(cannotLand.Move(new(1, 1), true), "final occupied landing is rejected before movement");
            grid.GetCellState(state, new(3, 1)).base_terrain = "deep_water";
            using (var wall = new BattleGridService.UnitTransitScope(grid, state, actor, true))
                _test.False(wall.Move(new(3, 1), true), "transit does not bypass impassable terrain");
            using (var clearedDuringTransit = new BattleGridService.UnitTransitScope(grid, state, actor, true))
            {
                _test.True(clearedDuringTransit.Move(new(1, 1), false), "transit enters a still-occupied cell");
                grid.ClearUnitOccupancy(state, blocker);
            }
            _test.Eq(grid.GetCellState(state, new(1, 1)).occupant_unit_id, actor.unit_id,
                "if a position reaction clears blocker, surviving actor takes the now-legal landing occupancy");
            _test.True(actor.EquipmentStealthState.TryConsumeOpportunity(), "opportunity starts available");
            _test.False(actor.EquipmentStealthState.TryConsumeOpportunity(), "opportunity is one per accepted action");
            var clone = actor.EquipmentStealthState.Clone();
            clone.BeginAcceptedAction();
            _test.False(actor.EquipmentStealthState.OpportunityAvailable, "preview refresh cannot change real opportunity");
            actor.EquipmentStealthState.BeginAcceptedAction();
            _test.True(actor.EquipmentStealthState.OpportunityAvailable, "accepted action refreshes opportunity");
            TestMixedTransitPermissions();
            TestCanonicalOpportunityMovement();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(null, state); }
        RequestTestExit(_test.Finish("Equipment unit transit regression"));
    }

    private void TestMixedTransitPermissions()
    {
        using var grid = new BattleGridService();
        BattleState state = BattleTestFixture.BuildFlatState("mixed_unit_transit", new(3, 1));
        try
        {
            var actor = Unit("mixed_actor", new(0, 0));
            var blocker = Unit("mixed_blocker", new(1, 0));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { blocker });
            actor.EquipmentStealthState.Sources = new[] { new BattleEquipmentStealthSource("pass", "owner", "binding",
                new EquipmentStealthProfileDefinition { ProfileId = "pass", IgnoreUnitObstacles = true }) };
            actor.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
            using (var transit = new BattleGridService.UnitTransitScope(grid, state, actor, true))
            {
                _test.True(transit.Move(new(1, 0), false), "combined ordinary and phase permission enters an occupied intermediate cell");
                actor.EquipmentStealthState.Sources = Array.Empty<BattleEquipmentStealthSource>();
                actor.EquipmentSpatialState.Permissions.Clear();
                _test.True(transit.Move(new(2, 0), true), "losing phase does not erase independently committed ordinary unit transit");
            }
            _test.Eq(actor.GetAnchorCoord(), new Vector2I(2, 0), "combined permission transit finishes at its free destination");
            _test.Eq(state.GetCell(new(1, 0)).occupant_unit_id, blocker.unit_id, "combined permission transit preserves the blocker");
        }
        finally { BattleTestFixture.DisposeBattleFixture(null, state); }
    }

    private void TestCanonicalOpportunityMovement()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var skill = TestSkillDefinitionProjection.BuildSkill("test_basic_melee", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("test_basic_melee", new[] {
                    TestSkillDefinitionProjection.BuildEffect("damage", addWeaponDice: true, useWeaponPhysicalDamageTag: true,
                        diceCount: 1, diceSides: 1, damageTag: "physical_slash") },
                    targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 1, staminaCost: 0));
            runtime = new BattleRuntimeModule();
            runtime.setup(skill_definitions: new System.Collections.Generic.Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill },
                basic_attack_skill_id: skill.SkillId,
                equipment_ability_bindings: new System.Collections.Generic.Dictionary<StringName, EquipmentAbilityBindingDefinition>
                { ["boots"] = new EquipmentAbilityBindingDefinition { BindingId = "boots", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] {
                    new EquipmentStealthProfileDefinition { ProfileId = "boots", OpportunityAttackImmunity = true } })} });
            state = BattleTestFixture.BuildFlatState("opportunity_move", new(5, 4));
            var mover = Unit("mover", new(1, 1));
            var guard = Unit("guard", new(0, 1));
            guard.RestoreWeaponProjectionForMutationSnapshotExact(BattleUnitWeaponProjectionSnapshot.Present(
                new BattleWeaponProjectionValues("equipped", "test_sword", "test_sword_profile", "melee", "sword", "one_handed", 1,
                    new BattleWeaponDiceValues(true, 1, 6, 0), BattleWeaponDiceValues.PresentEmpty, false, false, "physical_slash")));
            BattleTestFixture.InstallUnits(state, new[] { mover }, new[] { guard });
            runtime.SetupStateForTests(state);
            runtime.ConfigureDamageResolverForTests(new FixedRollDamageResolver());
            BattleTestFixture.ConfigureHitResolverForTests(runtime, new FixedHitResolver(10));
            using var batch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch, () =>
                runtime._movement_service.MoveUnitAlongValidatedPathTyped(mover, new[] { new Vector2I(1, 1), new Vector2I(2, 1) }, new(2, 1), batch));
            _test.True(mover.GetCurrentHp() < 100, "voluntary exit resolves canonical melee opportunity damage");
            _test.Eq(mover.GetAnchorCoord(), new Vector2I(2, 1), "surviving mover completes its exit after the attack");
            _test.False(guard.EquipmentStealthState.OpportunityAvailable, "actual opportunity consumes the guard's shared allowance");
            int hp = mover.GetCurrentHp();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch, () =>
            {
                runtime._movement_service.MoveUnitAlongValidatedPathTyped(mover, new[] { new Vector2I(2, 1), new Vector2I(1, 1) }, new(1, 1), batch);
                runtime._movement_service.MoveUnitAlongValidatedPathTyped(mover, new[] { new Vector2I(1, 1), new Vector2I(2, 1) }, new(2, 1), batch);
            });
            _test.Eq(mover.GetCurrentHp(), hp, "another exit cannot reuse an opportunity before accepted action refresh");
            guard.EquipmentStealthState.BeginAcceptedAction();
            mover.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState {
                EffectiveInstanceKey = "test:boots", SourceEquipmentInstanceId = "test:boots", EquipmentDefId = "test_boots",
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment, AbilityIds = new() { "boots" } } }, null);
            mover.EquipmentStealthState.Sources = new[] { new BattleEquipmentStealthSource("boots", "boots", "boots",
                new EquipmentStealthProfileDefinition { ProfileId = "boots", OpportunityAttackImmunity = true }) };
            BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch, () =>
            {
                runtime._movement_service.MoveUnitAlongValidatedPathTyped(mover, new[] { new Vector2I(2, 1), new Vector2I(1, 1) }, new(1, 1), batch);
                runtime._movement_service.MoveUnitAlongValidatedPathTyped(mover, new[] { new Vector2I(1, 1), new Vector2I(2, 1) }, new(2, 1), batch);
            });
            _test.Eq(mover.GetCurrentHp(), hp, "equipment immunity prevents ordinary movement opportunities");
            _test.True(guard.EquipmentStealthState.OpportunityAvailable, "immune movement does not spend the observer's opportunity");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private static BattleUnitState Unit(string id, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = id, display_name = id };
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCombatResources(100, 0, 0, 0, 2, 2);
        unit.SetAnchorCoord(coord);
        unit.SetUnarmedWeaponProjectionTyped();
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }
}
