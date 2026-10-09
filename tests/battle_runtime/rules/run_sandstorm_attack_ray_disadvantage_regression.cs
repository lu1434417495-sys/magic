using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_sandstorm_attack_ray_disadvantage_regression
    : LifecycleTestSceneTree
{
    private sealed class FactSink : IBattleTerrainAttackDisadvantageSink
    {
        internal int Count;
        internal BattleTerrainAttackDisadvantageFact Last;

        public void OnTerrainAttackDisadvantageApplied(
            in BattleTerrainAttackDisadvantageFact fact,
            BattleEventBatch batch
        )
        {
            Count++;
            Last = fact;
        }
    }

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        TestSupercoverIncludesCornerAdjacentCells();
        TestAnyClearFootprintRayAvoidingDustPreventsDisadvantage();
        TestStableCumulativeFieldAttribution();
        TestInapplicableFieldCannotCompleteCoverage();
        TestInapplicableCompletedCoverageCannotHideLaterApplicableField();
        TestExpiredFieldDoesNotContributeAtBoundary();
        TestDeliveryFilterIsTyped();
        TestForceHitNoCritIgnoresTerrainDisadvantage();
        TestDisadvantageSourcesOrBeforeAdvantageCancellation();
        TestActualFactUsesLogicalAttackIdentity();
        RequestTestExit(_test.Finish("Sandstorm attack ray disadvantage regression"));
    }

    private void TestSupercoverIncludesCornerAdjacentCells()
    {
        BattleState state = BuildState(new Vector2I(3, 3));
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 0));
        BattleUnitState target = BuildUnit("target", new Vector2I(2, 2));
        AddDust(state, new Vector2I(1, 0), "corner_dust", 1);

        BattleAttackRollModifierBundle bundle = BuildBundle(state, attacker, target);

        _test.True(bundle.HasDisadvantage, "diagonal corner supercover should include both adjacent cells.");
        _test.True(
            bundle.TerrainAttackDisadvantage?.AffectedRayCells.Contains(new Vector2I(1, 0))
                == true,
            "preview contribution should expose the covered corner-adjacent ray cell."
        );
    }

    private void TestAnyClearFootprintRayAvoidingDustPreventsDisadvantage()
    {
        BattleState state = BuildState(new Vector2I(6, 3));
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 1));
        BattleUnitState target = BuildUnit("target", new Vector2I(4, 1));
        SetFootprint(target, new Vector2I(2, 1), new Vector2I(4, 1), new Vector2I(5, 1));
        AddDust(state, new Vector2I(5, 1), "far_endpoint_only", 1);

        BattleAttackRollModifierBundle bundle = BuildBundle(state, attacker, target);

        _test.False(
            bundle.HasDisadvantage,
            "one clear ray to the near target footprint cell should avoid far-endpoint dust."
        );
    }

    private void TestStableCumulativeFieldAttribution()
    {
        BattleState state = BuildState(new Vector2I(6, 3));
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 1));
        BattleUnitState target = BuildUnit("target", new Vector2I(4, 1));
        SetFootprint(target, new Vector2I(2, 1), new Vector2I(4, 1), new Vector2I(5, 1));
        AddDust(state, new Vector2I(5, 1), "older_partial", 1);
        AddDust(state, new Vector2I(4, 1), "completing_field", 2);

        BattleAttackRollModifierBundle bundle = BuildBundle(state, attacker, target);

        _test.True(bundle.HasDisadvantage, "the cumulative dust union should cover every valid ray.");
        _test.Eq(
            bundle.TerrainAttackDisadvantage?.FieldInstanceId ?? default,
            new StringName("completing_field"),
            "the earliest field that completes cumulative coverage should receive attribution."
        );
        _test.Eq(
            bundle.TerrainAttackDisadvantage?.FieldCreationSequence ?? -1,
            2L,
            "attribution should retain the authoritative creation sequence."
        );
    }

    private void TestInapplicableFieldCannotCompleteCoverage()
    {
        BattleState state = BuildState(new Vector2I(5, 3));
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 1));
        BattleUnitState target = BuildUnit("defender", new Vector2I(4, 0));
        SetFootprint(target, new Vector2I(1, 3), new Vector2I(4, 0), new Vector2I(4, 2));
        BattleTerrainEffectState allyOnly = AddDust(
            state,
            new Vector2I(4, 0),
            "ally_only_partial",
            1
        );
        allyOnly.accuracy_modifier_spec.target_team_filter = "ally";
        BattleTerrainEffectState enemyOnly = AddDust(
            state,
            new Vector2I(4, 2),
            "enemy_partial",
            2
        );
        enemyOnly.accuracy_modifier_spec.target_team_filter = "enemy";

        BattleAttackRollModifierBundle bundle = BuildBundle(state, attacker, target);

        _test.False(
            bundle.HasDisadvantage,
            "an ally-only field must be filtered before its cells can complete enemy-ray coverage."
        );
    }

    private void TestInapplicableCompletedCoverageCannotHideLaterApplicableField()
    {
        BattleState state = BuildState(new Vector2I(5, 3));
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 1));
        BattleUnitState target = BuildUnit("defender", new Vector2I(4, 0));
        SetFootprint(target, new Vector2I(1, 3), new Vector2I(4, 0), new Vector2I(4, 2));
        foreach (Vector2I coord in new[] { new Vector2I(4, 0), new Vector2I(4, 2) })
        {
            BattleTerrainEffectState allyOnly = AddDust(state, coord, "ally_complete", 1);
            allyOnly.accuracy_modifier_spec.target_team_filter = "ally";
            BattleTerrainEffectState enemyOnly = AddDust(state, coord, "enemy_complete", 2);
            enemyOnly.accuracy_modifier_spec.target_team_filter = "enemy";
        }

        BattleAttackRollModifierBundle bundle = BuildBundle(state, attacker, target);

        _test.True(
            bundle.HasDisadvantage,
            "an earlier inapplicable completed field must not hide a later applicable field."
        );
        _test.Eq(
            bundle.TerrainAttackDisadvantage?.FieldInstanceId ?? default,
            new StringName("enemy_complete"),
            "the applicable field should receive stable attribution after prefiltering."
        );
    }

    private void TestExpiredFieldDoesNotContributeAtBoundary()
    {
        BattleState state = BuildState(new Vector2I(3, 1));
        state.timeline.current_tu = 10;
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 0));
        BattleUnitState target = BuildUnit("target", new Vector2I(2, 0));
        BattleTerrainEffectState field = AddDust(state, new Vector2I(1, 0), "expired", 1);
        field.remaining_tu = 10;
        field.field_lifetime_updated_tu = 0;

        _test.False(
            BuildBundle(state, attacker, target).HasDisadvantage,
            "a field expiring at the current TU should not protect that same boundary."
        );
    }

    private void TestDeliveryFilterIsTyped()
    {
        BattleState state = BuildState(new Vector2I(3, 1));
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 0));
        BattleUnitState target = BuildUnit("target", new Vector2I(2, 0));
        AddDust(state, new Vector2I(1, 0), "typed_delivery", 1);

        _test.False(
            BuildBundle(state, attacker, target, BattleAttackDeliveryKind.MeleeWeapon)
                .HasDisadvantage,
            "melee delivery should not be inferred as ranged from its distance."
        );
        _test.True(
            BuildBundle(state, attacker, target, BattleAttackDeliveryKind.ProjectileSpell)
                .HasDisadvantage,
            "an explicitly typed projectile spell should be affected."
        );
    }

    private void TestForceHitNoCritIgnoresTerrainDisadvantage()
    {
        BattleState state = BuildState(new Vector2I(3, 1));
        BattleUnitState attacker = BuildUnit("attacker", new Vector2I(0, 0));
        BattleUnitState target = BuildUnit("target", new Vector2I(2, 0));
        AddDust(state, new Vector2I(1, 0), "forced_hit_dust", 1);
        var context = new BattleAttackCheckPolicyContext
        {
            battle_state = state,
            attacker = attacker,
            target = target,
            delivery_kind = BattleAttackDeliveryKind.ProjectileSpell,
            roll_kind = "spell_attack",
            force_hit_no_crit = true,
            source_coord = attacker.GetAnchorCoord(),
            target_coord = target.GetAnchorCoord(),
        };

        BattleAttackRollModifierBundle bundle =
            new BattleAttackCheckPolicyService().BuildModifierBundle(context);

        _test.False(
            bundle.HasDisadvantage,
            "a force-hit-no-crit projectile remains a projectile but should not receive dust disadvantage."
        );
        _test.True(
            bundle.TerrainAttackDisadvantage == null,
            "a force-hit-no-crit projectile should not expose or credit a terrain contribution."
        );
    }

    private void TestDisadvantageSourcesOrBeforeAdvantageCancellation()
    {
        var resolver = new BattleHitResolver();
        BattleUnitState attacker = BuildUnit("attacker", Vector2I.Zero);
        BattleUnitState defender = BuildUnit("defender", Vector2I.One);
        var contextFalse = new AttackContext
        {
            HasIsDisadvantage = true,
            IsDisadvantage = false,
        };
        AttackResolutionMetadata preserved = resolver.ResolveAttackMetadata(
            attacker,
            defender,
            new AttackCheckInput(isDisadvantage: true),
            contextFalse
        );
        _test.True(
            preserved.IsDisadvantage,
            "an explicit context false must not clear another disadvantage source."
        );

        BattleTerrainAttackDisadvantageContribution contribution = BuildContribution();
        AttackResolutionMetadata canceled = resolver.ResolveAttackMetadata(
            attacker,
            defender,
            new AttackCheckInput(
                isDisadvantage: true,
                isAdvantage: true,
                terrainAttackDisadvantage: contribution
            ),
            new AttackContext()
        );
        _test.False(canceled.IsDisadvantage, "advantage should cancel the final disadvantage.");
        _test.False(canceled.IsAdvantage, "advantage should also be consumed by cancellation.");
        _test.True(
            canceled.TerrainAttackDisadvantage?.IsValid == true,
            "terrain contribution should remain creditable when it actually cancels advantage."
        );

        AttackResolutionMetadata redundant = resolver.ResolveAttackMetadata(
            attacker,
            defender,
            new AttackCheckInput(
                isDisadvantage: true,
                hasNonTerrainDisadvantage: true,
                terrainAttackDisadvantage: contribution
            ),
            new AttackContext()
        );
        _test.True(redundant.IsDisadvantage, "combined sources should still resolve to one disadvantage.");
        _test.True(
            redundant.TerrainAttackDisadvantage == null,
            "preexisting nonfield disadvantage should suppress incremental terrain credit."
        );
        resolver.Dispose();
    }

    private void TestActualFactUsesLogicalAttackIdentity()
    {
        var resolver = new BattleDamageResolver();
        var sink = new FactSink();
        resolver.SetTerrainAttackDisadvantageSink(sink);
        BattleUnitState attacker = BuildUnit("actual_attacker", Vector2I.Zero);
        BattleUnitState defender = BuildUnit("actual_defender", Vector2I.One);
        var context = new AttackContext(new[] { 10, 4 })
        {
            Action = new BattleAttackActionContext(
                new BattleAttackActionId(17),
                9,
                BattleEffectOrigin.PlayerCommand(),
                BattleAttackDeliveryKind.RangedWeapon
            ),
            EventBatch = new BattleEventBatch(),
        };
        resolver.ResolveAttackEffects(
            attacker,
            defender,
            Array.Empty<CombatEffectDefinition>(),
            new AttackCheckInput(
                requiredRoll: 12,
                isDisadvantage: true,
                terrainAttackDisadvantage: BuildContribution()
            ),
            context
        );

        _test.Eq(sink.Count, 1, "one actual root attack check should publish one terrain fact.");
        _test.Eq(sink.Last.AttackActionId, new BattleAttackActionId(17), "fact should keep attack action identity.");
        _test.Eq(sink.Last.RootBoundaryId, 9L, "fact should keep reaction root identity.");
        _test.Eq(sink.Last.SourceSkillId, new StringName("mage_sandstorm"), "fact should keep source skill provenance.");
        resolver.SetTerrainAttackDisadvantageSink(null);
        resolver.Dispose();
    }

    private static BattleAttackRollModifierBundle BuildBundle(
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target,
        BattleAttackDeliveryKind delivery = BattleAttackDeliveryKind.RangedWeapon
    )
    {
        var policy = new BattleAttackCheckPolicyService();
        var context = new BattleAttackCheckPolicyContext
        {
            battle_state = state,
            attacker = attacker,
            target = target,
            delivery_kind = delivery,
            roll_kind = "spell_attack",
            source_coord = attacker.GetAnchorCoord(),
            target_coord = target.GetAnchorCoord(),
        };
        return policy.BuildModifierBundle(context);
    }

    private static BattleState BuildState(Vector2I size)
    {
        var state = new BattleState
        {
            map_size = size,
            timeline = new BattleTimelineState(),
        };
        for (int y = 0; y < size.Y; y++)
        for (int x = 0; x < size.X; x++)
        {
            Vector2I coord = new(x, y);
            var cell = new BattleCellState
            {
                coord = coord,
                passable = true,
                base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.Land),
            };
            cell.RecalculateRuntimeValues();
            state.SetCell(coord, cell);
        }
        return state;
    }

    private static BattleUnitState BuildUnit(StringName id, Vector2I coord)
    {
        var unit = new BattleUnitState
        {
            unit_id = id,
            faction_id = id.ToString().Contains("defender", StringComparison.Ordinal)
                ? "enemy"
                : "ally",
        };
        unit.SetAnchorCoord(coord);
        return unit;
    }

    private static void SetFootprint(
        BattleUnitState unit,
        Vector2I size,
        params Vector2I[] occupied
    )
    {
        unit.RestoreGeometryForMutationSnapshotExact(
            BattleUnitGeometrySnapshot.Present(
                unit.GetAnchorCoord(),
                BattleUnitState.BodySizeMedium,
                "medium",
                size,
                new Vector2IList(occupied)
            )
        );
    }

    private static BattleTerrainEffectState AddDust(
        BattleState state,
        Vector2I coord,
        StringName instanceId,
        long sequence
    )
    {
        var field = new BattleTerrainEffectState
        {
            field_instance_id = instanceId,
            effect_id = "sandstorm_field",
            effect_type = "none",
            source_unit_id = "sand_caster",
            source_skill_id = "mage_sandstorm",
            source_skill_level = 5,
            field_creation_sequence = sequence,
            field_created_tu = 0,
            field_lifetime_updated_tu = 0,
            remaining_tu = 80,
            accuracy_modifier_spec = new BattleAttackRollModifierSpec
            {
                label = "沙尘：攻击劣势",
                stack_key = "sand_ray_interference",
                stack_mode = "exclusive",
                target_team_filter = "any",
                coverage_mode = "attack_ray",
                attack_delivery_filter = "ranged_attack",
                applies_to = "attack_disadvantage",
            },
        };
        state.GetCell(coord).timed_terrain_effects.Add(field);
        return field;
    }

    private static BattleTerrainAttackDisadvantageContribution BuildContribution() =>
        new(
            "sand_caster",
            "mage_sandstorm",
            5,
            "sand_field",
            3,
            new[] { new Vector2I(1, 0) }
        );
}
