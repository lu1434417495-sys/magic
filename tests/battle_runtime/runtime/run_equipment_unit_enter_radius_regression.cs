using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// §6.2：装备 on_unit_enter_radius 触发通用 ABI 回归。
// 覆盖：走进半径触发；半径内继续移动不重复触发；走出再走进重新触发；forced move
// （knockback）进半径触发；部署（PlaceUnit 直放，无 commit 事件）不触发；半径外不
// 触发；ally/enemy team filter；cooldown_tu 与 once_scope 正交；trigger/timing
// 闭集与 authoring 校验（radius>0、filter 合法、非进入触发禁用 radius/filter）。
public partial class run_equipment_unit_enter_radius_regression : LifecycleTestSceneTree
{
    private static readonly StringName EnterBindingId = "binding.test.unit_enter_radius";
    private static readonly StringName TurnScopeBindingId = "binding.test.enter_turn_scope";
    private static readonly StringName AllyFilterBindingId = "binding.test.enter_ally_filter";
    private static readonly StringName MarkerStatusId = "test_enter_radius_marker";
    private static readonly StringName TurnScopeMarkerStatusId = "test_enter_turn_scope_marker";
    private static readonly StringName AllyMarkerStatusId = "test_enter_ally_marker";
    private const int EnterRadius = 2;
    private const int TurnScopeCooldownTu = 500;
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestTriggerTimingClosedDomain();
            TestContentValidationAcceptsAndRejects();
            TestWalkInDoesNotRefireWhileInsideAndReentersAfterLeaving();
            TestLargeFootprintUsesPreviousOccupiedCells();
            TestForcedMoveIntoRadiusTriggers();
            TestChargeSidePushIntoRadiusTriggers();
            TestDeployPlacementDoesNotTrigger();
            TestOutsideRadiusNeverTriggers();
            TestTargetTeamFilterAllyVersusEnemy();
            TestCooldownAndOnceScopeOrthogonal();
        }
        catch (Exception ex)
        {
            _test.Fail($"Equipment unit enter radius regression crashed: {ex}");
        }

        RequestTestExit(_test.Finish("Equipment unit enter radius regression"));
    }

    private void TestTriggerTimingClosedDomain()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        IReadOnlyDictionary<EquipmentAbilityTriggerKind, EquipmentAbilityTriggerTimingSpec> specs =
            registry.GetTriggerTimingSpecsTyped();
        _test.True(
            specs.ContainsKey(EquipmentAbilityTriggerKind.OnUnitEnterRadius),
            "trigger timing specs should register on_unit_enter_radius."
        );
        _test.True(
            specs[EquipmentAbilityTriggerKind.OnUnitEnterRadius].AllowedTimings.Contains(
                EquipmentAbilityTimingKind.AfterUnitEnter
            ),
            "on_unit_enter_radius should allow the after_unit_enter timing."
        );
        _test.False(
            specs[EquipmentAbilityTriggerKind.OnUnitEnterRadius].AllowedTimings.Contains(
                EquipmentAbilityTimingKind.AfterHit
            )
                || specs[EquipmentAbilityTriggerKind.OnUnitEnterRadius].AllowedTimings.Contains(
                    EquipmentAbilityTimingKind.AfterTurn
                ),
            "on_unit_enter_radius should reject after_hit/after_turn timings."
        );
        _test.True(
            EquipmentAbilityClosedVocabulary.IsKnownTrigger("on_unit_enter_radius")
                && EquipmentAbilityClosedVocabulary.IsKnownTiming("after_unit_enter")
                && EquipmentAbilityClosedVocabulary.IsKnownFactId("entered_unit_id"),
            "closed vocabulary should expose the new trigger, timing and entered_unit_id fact."
        );
        _test.True(
            EquipmentAbilityDefinitionProjection.TryParseTrigger(
                "on_unit_enter_radius",
                out EquipmentAbilityTriggerKind trigger
            )
                && trigger == EquipmentAbilityTriggerKind.OnUnitEnterRadius,
            "TryParseTrigger should parse on_unit_enter_radius."
        );
        _test.True(
            EquipmentAbilityDefinitionProjection.TryParseTiming(
                "after_unit_enter",
                out EquipmentAbilityTimingKind timing
            )
                && timing == EquipmentAbilityTimingKind.AfterUnitEnter,
            "TryParseTiming should parse after_unit_enter."
        );
    }

    private void TestContentValidationAcceptsAndRejects()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult accepted = registry.Rebuild(
            new[] { BuildEnterPack("on_unit_enter_radius", "after_unit_enter", EnterRadius, "enemy") },
            BuildValidationContext()
        );
        _test.True(
            accepted.Success,
            $"an on_unit_enter_radius pack should build: {FormatErrors(accepted.Errors)}"
        );
        EquipmentAbilityBindingDefinition definition =
            registry.GetBindingDefinitionsTyped()[EnterBindingId];
        _test.Eq(
            definition?.Reactions?[0]?.Trigger,
            EquipmentAbilityTriggerKind.OnUnitEnterRadius,
            "the projected reaction should carry the OnUnitEnterRadius trigger."
        );
        _test.Eq(
            definition?.Reactions?[0]?.Radius,
            EnterRadius,
            "the projected reaction should carry radius."
        );
        _test.Eq(
            definition?.Reactions?[0]?.TargetTeamFilter,
            new StringName("enemy"),
            "the projected reaction should carry target_team_filter."
        );

        EquipmentAbilityRegistryBuildResult badTiming = registry.Rebuild(
            new[] { BuildEnterPack("on_unit_enter_radius", "after_hit", EnterRadius, "enemy") },
            BuildValidationContext()
        );
        _test.False(
            badTiming.Success,
            "on_unit_enter_radius with after_hit timing should be rejected."
        );
        AssertErrorContains(badTiming.Errors, "EQA_TRIGGER_TIMING_UNSUPPORTED", "timing");

        EquipmentAbilityRegistryBuildResult zeroRadius = registry.Rebuild(
            new[] { BuildEnterPack("on_unit_enter_radius", "after_unit_enter", 0, "enemy") },
            BuildValidationContext()
        );
        _test.False(zeroRadius.Success, "on_unit_enter_radius with radius 0 should be rejected.");
        AssertErrorContains(zeroRadius.Errors, "EQA_ENTER_RADIUS_INVALID", "radius");

        EquipmentAbilityRegistryBuildResult badFilter = registry.Rebuild(
            new[] { BuildEnterPack("on_unit_enter_radius", "after_unit_enter", EnterRadius, "any") },
            BuildValidationContext()
        );
        _test.False(
            badFilter.Success,
            "on_unit_enter_radius with target_team_filter any should be rejected."
        );
        AssertErrorContains(badFilter.Errors, "EQA_TARGET_TEAM_FILTER_INVALID", "target_team_filter");

        EquipmentAbilityRegistryBuildResult strayRadius = registry.Rebuild(
            new[] { BuildEnterPack("on_attack_hit", "after_hit", EnterRadius, "enemy") },
            BuildValidationContext()
        );
        _test.False(
            strayRadius.Success,
            "radius/target_team_filter on a non enter-radius trigger should be rejected."
        );
    }

    private void TestWalkInDoesNotRefireWhileInsideAndReentersAfterLeaving()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        BattleUnitState mover = fixture.AddEnemy("enter_walker", new Vector2I(1, 2));

        fixture.MoveAlongPath(mover, new Vector2I(1, 2), new Vector2I(2, 2), new Vector2I(3, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            1,
            "walking into the radius should trigger once (previous step was outside)."
        );

        // 已在半径内继续深入：上一步距 source 2（<= radius），不得重复触发。
        fixture.MoveAlongPath(mover, new Vector2I(3, 2), new Vector2I(4, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            1,
            "moving further while already inside the radius must not re-trigger."
        );

        // 走出半径。
        fixture.MoveAlongPath(mover, new Vector2I(4, 2), new Vector2I(3, 2), new Vector2I(2, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            1,
            "leaving the radius must not trigger."
        );

        // 再走进：上一步 (2,2) 距 source 3（> radius），重新触发。
        fixture.MoveAlongPath(mover, new Vector2I(2, 2), new Vector2I(3, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            2,
            "re-entering the radius after leaving should trigger again."
        );
    }

    private void TestForcedMoveIntoRadiusTriggers()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        BattleUnitState pusher = fixture.AddAlly("enter_knockback_pusher", new Vector2I(9, 2));
        BattleUnitState mover = fixture.AddEnemy("enter_knockback_target", new Vector2I(8, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            0,
            "the knockback target should start outside the aura (distance 3)."
        );

        CombatEffectDefinition knockback = TestSkillDefinitionProjection.BuildEffect(
            "forced_move",
            forcedMoveMode: "knockback",
            forcedMoveDistance: 2
        );
        using var batch = new BattleEventBatch();
        int movedSteps = fixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
            pusher,
            mover,
            knockback,
            batch,
            BattleForcedMoveContext.Empty,
            BattleSaveContext.ForSkill("test_enter_knockback")
        );

        _test.True(movedSteps >= 1, $"knockback should move the target at least one step (got {movedSteps}).");
        _test.Eq(
            mover.GetAnchorCoord(),
            new Vector2I(6, 2),
            "knockback (distance 2) should push the target two steps away from the pusher."
        );
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            1,
            "a forced move that carries the target into the radius should trigger the enter reaction exactly once."
        );
    }

    private void TestLargeFootprintUsesPreviousOccupiedCells()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        fixture.SetBattleTu(0);
        BattleUnitState mover = fixture.AddLargeEnemy(
            "enter_large_footprint",
            new Vector2I(2, 2)
        );

        // source=(5,2), 2x2 mover=(2,2)->(2,1): both footprints stay at distance 2.
        // The previous anchor alone is distance 3 and must not create a false enter event.
        fixture.MoveAlongPath(mover, new Vector2I(2, 2), new Vector2I(2, 1));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            0,
            "a large unit moving entirely inside the radius must not trigger from its previous anchor alone."
        );

        fixture.MoveAlongPath(mover, new Vector2I(2, 1), new Vector2I(1, 1));
        fixture.MoveAlongPath(mover, new Vector2I(1, 1), new Vector2I(2, 1));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            1,
            "a large unit should trigger when its previous footprint was outside and its new footprint enters."
        );
        _test.Eq(
            fixture.MarkerStacks(mover, TurnScopeMarkerStatusId),
            1,
            "the first large-footprint entry should consume the cooldown reaction."
        );

        fixture.MoveAlongPath(mover, new Vector2I(2, 1), new Vector2I(1, 1));
        fixture.Holder.ResetPerTurnCharges();
        fixture.SetBattleTu(TurnScopeCooldownTu - 1);
        fixture.MoveAlongPath(mover, new Vector2I(1, 1), new Vector2I(2, 1));
        _test.Eq(
            fixture.MarkerStacks(mover, TurnScopeMarkerStatusId),
            1,
            "large-footprint re-entry before the cooldown boundary must remain blocked."
        );

        fixture.MoveAlongPath(mover, new Vector2I(2, 1), new Vector2I(1, 1));
        fixture.Holder.ResetPerTurnCharges();
        fixture.SetBattleTu(TurnScopeCooldownTu);
        fixture.MoveAlongPath(mover, new Vector2I(1, 1), new Vector2I(2, 1));
        _test.Eq(
            fixture.MarkerStacks(mover, TurnScopeMarkerStatusId),
            2,
            "large-footprint re-entry should fire again at the cooldown boundary."
        );
    }

    private void TestChargeSidePushIntoRadiusTriggers()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        BattleUnitState charger = fixture.AddEnemy(
            "enter_charge_side_pusher",
            new Vector2I(4, 5)
        );
        BattleUnitState blocker = fixture.AddEnemy(
            "enter_charge_side_target",
            new Vector2I(5, 5)
        );
        SkillDefinition skill = BuildChargeSkill();
        CombatCastVariantDefinition variant = skill.CombatProfile.CastVariants[0];

        using var batch = new BattleEventBatch();
        bool handled = false;
        fixture.InBoundary(
            batch,
            () => handled = fixture.Runtime._charge_resolver.handle_charge_skill_command_result(
                charger,
                skill,
                variant,
                BattleGroundSkillValidationResult.AllowedResult(
                    "allowed",
                    new[] { new Vector2I(5, 5) },
                    direction: Vector2I.Right,
                    distance: 1,
                    resolvedAnchorCoord: new Vector2I(5, 5)
                ),
                batch
            )
        );

        _test.True(handled, "the real charge resolver should execute the side-push fixture.");
        _test.Eq(
            charger.GetAnchorCoord(),
            new Vector2I(5, 5),
            "the charger should occupy the blocker's former cell after the side-push."
        );
        _test.Eq(
            blocker.GetAnchorCoord(),
            new Vector2I(5, 4),
            "the blocker should be side-pushed upward into the holder's radius."
        );
        _test.Eq(
            fixture.MarkerStacks(blocker, MarkerStatusId),
            1,
            "a real charge side-push into another unit's equipment radius should trigger the enter reaction."
        );
    }

    private static SkillDefinition BuildChargeSkill()
    {
        StringName skillId = "equipment_enter_radius_charge_probe";
        CombatCastVariantDefinition variant = TestSkillDefinitionProjection.BuildCastVariant(
            "charge_line",
            0,
            new[] { TestSkillDefinitionProjection.BuildEffect("charge") },
            targetMode: "ground",
            requiredCoordCount: 1
        );
        return TestSkillDefinitionProjection.BuildSkill(
            skillId,
            displayName: "Enter radius charge probe",
            tags: new[] { new StringName("melee"), new StringName("charge") },
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                skillId,
                targetMode: "ground",
                targetTeamFilter: "any",
                rangeValue: 1,
                castVariants: new[] { variant }
            )
        );
    }

    private void TestDeployPlacementDoesNotTrigger()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        BattleUnitState deployed = BattleTestFixture.BuildUnit(
            "enter_deployed",
            "enemies",
            new Vector2I(5, 3),
            currentHp: 30
        );
        bool placed = fixture.Runtime.GetGridService().PlaceUnit(
            fixture.State,
            deployed,
            deployed.GetAnchorCoord(),
            ignore_height: true
        );
        _test.True(placed, "direct placement (deploy/summon path) should succeed inside the radius.");
        fixture.State.SetUnit(deployed);
        fixture.State.enemy_unit_ids.Add(deployed.unit_id);

        _test.Eq(
            fixture.MarkerStacks(deployed, MarkerStatusId),
            0,
            "deployment/placement must not count as entering the radius."
        );
    }

    private void TestOutsideRadiusNeverTriggers()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        BattleUnitState mover = fixture.AddEnemy("enter_far_walker", new Vector2I(1, 2));

        fixture.MoveAlongPath(mover, new Vector2I(1, 2), new Vector2I(2, 2), new Vector2I(2, 3));
        _test.Eq(
            fixture.MarkerStacks(mover, MarkerStatusId),
            0,
            "moving while staying outside the radius must not trigger."
        );
    }

    private void TestTargetTeamFilterAllyVersusEnemy()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        // ally filter binding 挂在第二个持有者身上，避免与 enemy binding 互相干扰。
        BattleUnitState allyHolder = fixture.AddAllyHolderWithAllyFilter(new Vector2I(8, 2));

        // enemy 相对 ally source 是 enemy：ally filter 不触发。
        BattleUnitState enemyWalker = fixture.AddEnemy("enter_filter_enemy", new Vector2I(5, 2));
        fixture.MoveAlongPath(enemyWalker, new Vector2I(5, 2), new Vector2I(6, 2));
        _test.Eq(
            fixture.MarkerStacks(enemyWalker, AllyMarkerStatusId),
            0,
            "an enemy entering an ally-filtered radius must not trigger."
        );

        // ally 从半径外走进：(10,3) 距 (8,2)=3 → (9,3) 距 2，构成进入事件。
        BattleUnitState allyWalker = fixture.AddAlly("enter_filter_ally", new Vector2I(10, 3));
        fixture.MoveAlongPath(allyWalker, new Vector2I(10, 3), new Vector2I(9, 3));
        _test.Eq(
            fixture.MarkerStacks(allyWalker, AllyMarkerStatusId),
            1,
            "an ally entering an ally-filtered radius should trigger."
        );

        // 半径内继续移动（正交步）不重复触发。
        fixture.MoveAlongPath(allyWalker, new Vector2I(9, 3), new Vector2I(9, 2));
        fixture.MoveAlongPath(allyWalker, new Vector2I(9, 2), new Vector2I(10, 2));
        _test.Eq(
            fixture.MarkerStacks(allyWalker, AllyMarkerStatusId),
            1,
            "moving inside the radius must not re-trigger for the ally filter either."
        );

        // 走出半径再走进：重新触发一次。
        fixture.MoveAlongPath(allyWalker, new Vector2I(10, 2), new Vector2I(10, 3));
        _test.Eq(
            fixture.MarkerStacks(allyWalker, AllyMarkerStatusId),
            1,
            "leaving the radius must not trigger."
        );
        fixture.MoveAlongPath(allyWalker, new Vector2I(10, 3), new Vector2I(9, 3));
        _test.Eq(
            fixture.MarkerStacks(allyWalker, AllyMarkerStatusId),
            2,
            "an ally re-entering the ally-filtered radius should trigger exactly once."
        );
    }

    private void TestCooldownAndOnceScopeOrthogonal()
    {
        using EnterFixture fixture = new EnterFixture(_test);
        BattleUnitState mover = fixture.AddEnemy("enter_turn_scope", new Vector2I(1, 2));
        fixture.SetBattleTu(0);

        fixture.MoveAlongPath(mover, new Vector2I(1, 2), new Vector2I(2, 2), new Vector2I(3, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, TurnScopeMarkerStatusId),
            1,
            "the first enter should fire the once_scope+cooldown reaction."
        );

        // 同回合内走出再走进：once_scope（turn）与 cooldown 都应拦截。
        fixture.MoveAlongPath(mover, new Vector2I(3, 2), new Vector2I(2, 2));
        fixture.MoveAlongPath(mover, new Vector2I(2, 2), new Vector2I(3, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, TurnScopeMarkerStatusId),
            1,
            "re-entering on the same turn must be blocked (once_scope turn consumed and cooldown running)."
        );

        // 新回合：once_scope 重新武装，但 cooldown（500 TU）仍应拦截 → 正交性。
        fixture.Holder.ResetPerTurnCharges();
        fixture.MoveAlongPath(mover, new Vector2I(3, 2), new Vector2I(2, 2));
        fixture.MoveAlongPath(mover, new Vector2I(2, 2), new Vector2I(3, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, TurnScopeMarkerStatusId),
            1,
            "after a turn reset the cooldown gate must still block while inside the cooldown window."
        );

        // 冷却结束后：新回合 once_scope 重新武装，触发恢复。
        // （按规范顺序 once_scope → cooldown gate：上一轮 once_scope 在冷却拦截前已被消费，
        // 因此此处需要一次新的回合重置来同时满足两道门。）
        fixture.SetBattleTu(TurnScopeCooldownTu);
        fixture.Holder.ResetPerTurnCharges();
        fixture.MoveAlongPath(mover, new Vector2I(3, 2), new Vector2I(2, 2));
        fixture.MoveAlongPath(mover, new Vector2I(2, 2), new Vector2I(3, 2));
        _test.Eq(
            fixture.MarkerStacks(mover, TurnScopeMarkerStatusId),
            2,
            "after the cooldown boundary the reaction should fire again."
        );
    }

    private static EquipmentAbilityContentPackImportModel BuildEnterPack(
        StringName trigger,
        StringName timing,
        int radius,
        StringName teamFilter
    )
    {
        return new EquipmentAbilityContentPackImportModel
        {
            pack_id = "pack.test.unit_enter_radius",
            schema_version = 1,
            load_order = 10,
            bindings = new[]
            {
                new EquipmentAbilityBindingImportModel
                {
                    binding_id = EnterBindingId.ToString(),
                    trait_id = "trait.test.unit_enter_radius",
                    override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    reactions = new[]
                    {
                        new EquipmentAbilityReactionImportModel
                        {
                            reaction_id = "reaction.unit_enter_radius",
                            trigger = trigger.ToString(),
                            timing = timing.ToString(),
                            radius = radius,
                            target_team_filter = teamFilter.ToString(),
                            condition_group = new EquipmentAbilityConditionGroupImportModel(),
                            actions = new[]
                            {
                                new EquipmentAbilityActionImportModel
                                {
                                    action_id = "action.enter_marker",
                                    kind = "apply_status",
                                    payload = new ApplyStatusActionPayloadImportModel
                                    {
                                        target_selector = "target",
                                        status_id = MarkerStatusId.ToString(),
                                        duration_tu = 500,
                                        stack_delta = 1,
                                        stack_behavior = "add",
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };
    }

    private static EquipmentAbilityContentValidationContext BuildValidationContext()
    {
        return new EquipmentAbilityContentValidationContext
        {
            KnownTraitIds = new HashSet<StringName> { "trait.test.unit_enter_radius" },
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>
            {
                ["known_skill"] = TestSkillDefinitionProjection.BuildSkill("known_skill"),
            },
            KnownStatusIds = new HashSet<StringName>
            {
                MarkerStatusId,
                TurnScopeMarkerStatusId,
                AllyMarkerStatusId,
            },
        };
    }

    private void AssertErrorContains(IReadOnlyList<string> errors, string code, string pathFragment)
    {
        foreach (string error in errors)
        {
            if ((error ?? "").Contains(code) && (error ?? "").Contains(pathFragment))
                return;
        }
        _test.Fail(
            $"Expected error containing code={code} path={pathFragment}. errors={FormatErrors(errors)}"
        );
    }

    private static string FormatErrors(IEnumerable<string> errors)
    {
        List<string> values = new();
        foreach (string error in errors ?? Array.Empty<string>())
            values.Add(error ?? "");
        return values.Count == 0 ? "[]" : $"[{string.Join(" | ", values)}]";
    }

    private sealed class EnterFixture : IDisposable
    {
        private readonly TestHarness _test;

        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Holder;

        internal EnterFixture(TestHarness test)
        {
            _test = test;
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [EnterBindingId] = BuildEnterBinding(),
                [TurnScopeBindingId] = BuildTurnScopeBinding(),
                [AllyFilterBindingId] = BuildAllyFilterBinding(),
            };
            Runtime.setup(equipment_ability_bindings: bindings);
            Holder = BattleTestFixture.BuildUnit(
                "enter_holder",
                "heroes",
                new Vector2I(5, 2),
                currentHp: 100
            );
            AttachEnterSource(Holder, EnterBindingId, TurnScopeBindingId);
            State = BattleTestFixture.BuildFlatState("equipment_unit_enter_radius", new Vector2I(12, 6));
            BattleTestFixture.InstallUnits(State, new List<BattleUnitState> { Holder }, new List<BattleUnitState>());
            Runtime.SetupStateForTests(State);
        }

        internal void SetBattleTu(int currentTu)
        {
            State.timeline.current_tu = Math.Max(currentTu, 0);
        }

        internal BattleUnitState AddEnemy(StringName unitId, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, "enemies", coord, currentHp: 30);
            State.SetUnit(unit);
            State.enemy_unit_ids.Add(unit.unit_id);
            Runtime.GetGridService().PlaceUnit(State, unit, coord, ignore_height: true);
            return unit;
        }

        internal BattleUnitState AddLargeEnemy(StringName unitId, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(
                unitId,
                "enemies",
                coord,
                currentHp: 30
            );
            _test.True(
                unit.SetBodySizeCategory("large"),
                "the large-footprint enter-radius fixture should accept the large body category."
            );
            State.SetUnit(unit);
            State.enemy_unit_ids.Add(unit.unit_id);
            Runtime.GetGridService().PlaceUnit(State, unit, coord, ignore_height: true);
            return unit;
        }

        internal BattleUnitState AddAlly(StringName unitId, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, "heroes", coord, currentHp: 100);
            State.SetUnit(unit);
            State.ally_unit_ids.Add(unit.unit_id);
            Runtime.GetGridService().PlaceUnit(State, unit, coord, ignore_height: true);
            return unit;
        }

        internal BattleUnitState AddAllyHolderWithAllyFilter(Vector2I coord)
        {
            BattleUnitState holder = AddAlly("enter_ally_filter_holder", coord);
            AttachEnterSource(holder, AllyFilterBindingId);
            return holder;
        }

        internal void MoveAlongPath(BattleUnitState mover, params Vector2I[] path)
        {
            if (mover == null || path == null || path.Length < 2)
                return;
            using var batch = new BattleEventBatch();
            Runtime._movement_service.MoveUnitAlongValidatedPathTyped(
                mover,
                path,
                path[^1],
                batch
            );
            _test.Eq(
                mover.GetAnchorCoord(),
                path[^1],
                $"the test move should commit the mover to {path[^1]}."
            );
        }

        internal void InBoundary(BattleEventBatch batch, Action action)
        {
            using var boundary = Runtime.BeginReactionBoundary(batch);
            using var originScope = Runtime.EffectExecutionContext.Push(
                BattleEffectOrigin.PlayerCommand()
            );
            try
            {
                action();
                boundary.Complete();
            }
            catch
            {
                Runtime.AbortActiveReactionBoundary();
                throw;
            }
        }

        internal int MarkerStacks(BattleUnitState unit, StringName statusId) =>
            unit?.GetStatusEffect(statusId)?.stacks ?? 0;

        private static void AttachEnterSource(
            BattleUnitState unit,
            params StringName[] bindingIds
        )
        {
            unit.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = $"projected:eq_{unit.unit_id}",
                        EquipmentDefId = "item.test.unit_enter_radius",
                        SourceEquipmentInstanceId = $"eq_{unit.unit_id}",
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new List<StringName>(bindingIds),
                    },
                },
                temporalProgressModifiers: null
            );
        }

        private static EquipmentAbilityReactionDefinition BuildEnterReaction(
            StringName reactionId,
            int radius,
            StringName teamFilter,
            StringName markerStatusId,
            int cooldownTu = 0,
            StringName onceScope = default
        )
        {
            return new EquipmentAbilityReactionDefinition
            {
                ReactionId = reactionId,
                Trigger = EquipmentAbilityTriggerKind.OnUnitEnterRadius,
                Timing = EquipmentAbilityTimingKind.AfterUnitEnter,
                Radius = radius,
                TargetTeamFilter = teamFilter,
                CooldownTu = cooldownTu,
                OnceScope = onceScope,
                Actions = new[]
                {
                    new EquipmentAbilityActionDefinition
                    {
                        ActionId = $"{reactionId}.marker",
                        Kind = EquipmentAbilityActionKind.ApplyStatus,
                        PayloadDefinition = new ApplyStatusActionPayloadDefinition
                        {
                            TargetSelector = "target",
                            StatusId = markerStatusId,
                            DurationTu = 500,
                            StackDelta = 1,
                            StackBehavior = "add",
                        },
                    },
                },
            };
        }

        private static EquipmentAbilityBindingDefinition BuildEnterBinding()
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = EnterBindingId,
                TraitId = "trait.test.unit_enter_radius",
                Reactions = new[]
                {
                    BuildEnterReaction(
                        "reaction.unit_enter_radius",
                        EnterRadius,
                        "enemy",
                        MarkerStatusId
                    ),
                },
            };
        }

        private static EquipmentAbilityBindingDefinition BuildTurnScopeBinding()
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = TurnScopeBindingId,
                TraitId = "trait.test.unit_enter_radius",
                Reactions = new[]
                {
                    BuildEnterReaction(
                        "reaction.enter_turn_scope",
                        EnterRadius,
                        "enemy",
                        TurnScopeMarkerStatusId,
                        cooldownTu: TurnScopeCooldownTu,
                        onceScope: "turn"
                    ),
                },
            };
        }

        private static EquipmentAbilityBindingDefinition BuildAllyFilterBinding()
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = AllyFilterBindingId,
                TraitId = "trait.test.unit_enter_radius",
                Reactions = new[]
                {
                    BuildEnterReaction(
                        "reaction.enter_ally_filter",
                        EnterRadius,
                        "ally",
                        AllyMarkerStatusId
                    ),
                },
            };
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
        }
    }
}
