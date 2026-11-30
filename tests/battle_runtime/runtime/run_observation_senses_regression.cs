using System;
using System.Collections.Generic;
using Godot;

public partial class run_observation_senses_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestInvisibleObservationRangeAndPersonalAttackBenefit();
            TestHiddenDarknessSmokeAndWallRemainIndependent();
            TestSmokeUsesCompleteClearRaySet();
            TestKeyedLifecycleCloneCodecAndMutationProjection();
            TestAmbushQualificationFreezesByActualTarget();
            RequestTestExit(_test.Finish("Observation senses regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure($"Observation senses regression crashed: {exception}");
            RequestTestExit(_test.Finish("Observation senses regression", 1));
        }
    }

    private void TestSmokeUsesCompleteClearRaySet()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var observer = Unit(state, "ray_observer", "allies", new(0, 1));
        var target = Unit(state, "ray_target", "enemies", new(4, 0));
        SetFootprint(target, new Vector2I(1, 2), new Vector2I(4, 0), new Vector2I(4, 1));
        observer.ConcealmentState.SmokeFields.Add(Smoke("upper_ray", new Vector2I(3, 0)));

        var rays = BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, observer, target);
        _test.Eq(rays.Count, 2, "the observation fixture retains both complete clear rays");
        _test.False(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, observer, target),
            "one smoke-free ray prevents visual attack disadvantage when another open ray is smoky");
        _test.True(BattleObservationRules.CanPersonallyObserve(state, grid, observer, target),
            "one smoke-free ray preserves actual personal observation");

        observer.ConcealmentState.SmokeFields.Add(Smoke("lower_ray", new Vector2I(3, 1)));
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, observer, target),
            "smoke across every open ray imposes visual attack disadvantage");
        _test.False(BattleObservationRules.CanPersonallyObserve(state, grid, observer, target),
            "smoke across every open ray blocks actual personal observation");

        var cornerState = Board();
        var cornerObserver = Unit(cornerState, "corner_observer", "allies", Vector2I.Zero);
        var cornerTarget = Unit(cornerState, "corner_target", "enemies", new(2, 2));
        cornerObserver.ConcealmentState.SmokeFields.Add(Smoke("corner", new Vector2I(1, 0)));
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(
                cornerState, grid, cornerObserver, cornerTarget),
            "smoke in a diagonal corner-adjacent supercover cell obscures the actual attack");
        _test.False(BattleObservationRules.CanPersonallyObserve(
                cornerState, grid, cornerObserver, cornerTarget),
            "the same diagonal corner smoke blocks actual personal observation");
    }

    private void TestInvisibleObservationRangeAndPersonalAttackBenefit()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var wearer = Unit(state, "wearer", "allies", new(1, 1));
        var teammate = Unit(state, "teammate", "allies", new(1, 2));
        var target = Unit(state, "invisible_target", "enemies", new(7, 1));
        target.ConcealmentState.Invisible = new() { SourceKey = "veil", ExpiresAtTu = 200 };
        var service = new BattleConcealmentService(state, grid, () => 10);

        _test.False(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "baseline invisible target is not targetable at range");
        _test.True(service.GrantObservationSense(wearer, "ritual:one", 100, 6,
                seeInvisible: true, ignoreMagicalDarkness: true),
            "living owner receives a keyed observation sense");
        _test.Eq(BattleObservationRules.ResolveForFaction(state, grid, wearer.faction_id, target).Kind,
            BattleObservationKind.Visible, "wearer reveals an in-range invisible target to faction observation");
        _test.True(BattleObservationRules.CanTarget(state, grid, teammate, target),
            "same-faction target selection shares the wearer's observed position");
        _test.False(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, wearer, target),
            "only the wearer ignores invisibility attack disadvantage");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, teammate, target),
            "shared position does not grant a teammate the personal invisibility benefit");

        target.SetAnchorCoord(new(8, 1));
        _test.False(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "target at distance seven is outside the radius-six sense");
        target.SetAnchorCoord(new(7, 1));
        _test.True(service.RemoveObservationSense(wearer, "ritual:one"), "keyed removal reports the removed source");
        _test.False(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "removal immediately restores invisible concealment");
    }

    private void TestHiddenDarknessSmokeAndWallRemainIndependent()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var wearer = Unit(state, "wearer", "allies", new(1, 1));
        var target = Unit(state, "hidden_target", "enemies", new(6, 1));
        // Ordinary hiding needs independent concealment. An exposed daylight target
        // is automatically discovered by the existing passive-observation rule,
        // regardless of HideTotal. Ordinary night is not magical darkness.
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        target.ConcealmentState.Invisible = new() { SourceKey = "veil", ExpiresAtTu = 200 };
        target.ConcealmentState.Hidden = new() { SourceKey = "hide", ExpiresAtTu = 200 };
        target.ConcealmentState.HideTotal = 100;
        var service = new BattleConcealmentService(state, grid, () => 10);
        service.GrantObservationSense(wearer, "ritual:two", 100, 6,
            seeInvisible: true, ignoreMagicalDarkness: true);

        _test.False(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "seeing invisibility does not clear independent ordinary hiding");
        _test.False(target.ConcealmentState.ForFaction(wearer.faction_id).DiscoveredHidden,
            "granting the observation sense does not independently discover ordinary hiding in dim light");
        target.ConcealmentState.ForFaction(wearer.faction_id).DiscoveredHidden = true;
        _test.True(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "the target becomes visible after ordinary hiding is independently discovered");

        target.ConcealmentState.SmokeFields.Add(new()
        {
            SourceKey = "smoke", ExpiresAtTu = 100, Cells = new() { target.GetAnchorCoord() },
        });
        _test.False(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "smoke still blocks the observation sense");
        target.ConcealmentState.SmokeFields.Clear();
        // Walls are formal edge features. A cell's passable flag alone is not an
        // authored wall and is not the canonical unit-target sight contract.
        _test.True(state.PutTemporaryEdgeFeature(new BattleTemporaryEdgeFeatureState
        {
            OriginCoord = new(3, 1), Direction = Vector2I.Right,
            SourceUnitId = wearer.unit_id, BindingId = "test_wall", ActionId = "test_wall",
            CreatedAtTu = 0, ExpiresAtTu = 200,
            Feature = new BattleEdgeFeatureState
            {
                feature_kind = "wall", render_kind = "wall", render_layers = 1,
                blocks_move = true, blocks_occupancy = true, blocks_los = true,
            },
        }, refreshExisting: false, maxActiveEdges: 1), "the fixture installs a formal entity-blocking wall");
        _test.False(BattleObservationRules.HasObservablePath(state, grid, wearer, target),
            "the wall blocks the canonical observation path before sense capabilities are considered");
        _test.False(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "an entity-blocking wall still blocks the observation sense");
        state.ReplaceTemporaryEdgeFeaturesTyped(Array.Empty<BattleTemporaryEdgeFeatureState>());
        _test.True(BattleObservationRules.CanTarget(state, grid, wearer, target),
            "removing the actual wall restores the existing observation sense");

        target.ConcealmentState.Invisible = null;
        target.ConcealmentState.Hidden = null;
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" }));
        target.ConcealmentState.DarknessFields.Add(new()
        {
            SourceKey = "magical_darkness", ExpiresAtTu = 100, Cells = new() { target.GetAnchorCoord() },
        });
        _test.False(BattleObservationRules.IsEnvironmentObscuredForObserver(state, grid, wearer, target),
            "the personal sense ignores magical darkness without changing global illumination");
        _test.Eq(BattleObservationRules.GetIllumination(state, grid, target.GetAnchorCoord()),
            BattleIlluminationKind.Dark, "global illumination remains magical darkness");
        target.ConcealmentState.SmokeFields.Add(new()
        {
            SourceKey = "smoke", ExpiresAtTu = 100, Cells = new() { target.GetAnchorCoord() },
        });
        _test.True(BattleObservationRules.IsEnvironmentObscuredForObserver(state, grid, wearer, target),
            "ignoring magical darkness does not ignore smoke");
        target.ConcealmentState.SmokeFields.Clear();
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        _test.True(BattleObservationRules.IsEnvironmentObscuredForObserver(state, grid, wearer, target),
            "ignoring magical darkness does not convert ordinary night dimness into bright light");
    }

    private void TestKeyedLifecycleCloneCodecAndMutationProjection()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var wearer = Unit(state, "wearer", "allies", new(1, 1));
        Unit(state, "target", "enemies", new(2, 1));
        var service = new BattleConcealmentService(state, grid, () => 10);
        service.GrantObservationSense(wearer, "ritual:replace", 80, 4,
            seeInvisible: true, ignoreMagicalDarkness: false);
        service.GrantObservationSense(wearer, "ritual:replace", 120, 6,
            seeInvisible: true, ignoreMagicalDarkness: true);
        _test.Eq(wearer.ConcealmentState.ObservationSenses.Count, 1,
            "grant replaces the matching source key instead of stacking it");
        var source = wearer.ConcealmentState.ObservationSenses[0];
        _test.True(source.OwnerUnitId == wearer.unit_id && source.ExpiresAtTu == 120 && source.Radius == 6
            && source.SeeInvisible && source.IgnoreMagicalDarkness,
            "typed source preserves owner, absolute expiry, radius and capabilities");

        var clone = wearer.ConcealmentState.Clone();
        clone.ObservationSenses.Clear();
        _test.Eq(wearer.ConcealmentState.ObservationSenses.Count, 1,
            "concealment clone owns an independent observation source collection");
        var detached = BattleUnitStatePlainSnapshot.Build(wearer);
        var concealment = (Dictionary<string, object>)detached["concealment_state"];
        var senses = (List<object>)concealment["observation_senses"];
        var encoded = (Dictionary<string, object>)senses[0];
        _test.True((string)encoded["source_key"] == "ritual:replace"
            && (StringName)encoded["owner_unit_id"] == wearer.unit_id
            && (bool)encoded["ignore_magical_darkness"],
            "detached codec and mutation-exact concealment projection carry the typed source");
        encoded["radius"] = 1;
        _test.Eq(wearer.ConcealmentState.ObservationSenses[0].Radius, 6,
            "mutating the detached payload cannot alter live observation state");

        var beforeMutation = BattleUnitFieldsSnapshot.Capture(wearer).ToStableMap();
        service.GrantObservationSense(wearer, "ritual:replace", 120, 5,
            seeInvisible: true, ignoreMagicalDarkness: true);
        var afterMutation = BattleUnitFieldsSnapshot.Capture(wearer).ToStableMap();
        var mutationDiffs = new List<StableDiff>();
        BattleAiMutationGuard.CollectDiffs(beforeMutation, afterMutation, "unit", mutationDiffs);
        _test.True(mutationDiffs.Exists(diff => diff.Path.Contains("concealment_state.observation_senses", StringComparison.Ordinal)),
            "mutation-exact projection detects an observation source field change");

        state.timeline.current_tu = 120;
        service.AdvanceTime();
        _test.Eq(wearer.ConcealmentState.ObservationSenses.Count, 0,
            "absolute expiry removes the observation source at its exact TU");
    }

    private void TestAmbushQualificationFreezesByActualTarget()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var attacker = Unit(state, "invisible_attacker", "enemies", new(5, 1));
        var wearer = Unit(state, "wearer", "allies", new(1, 1));
        var teammate = Unit(state, "teammate", "allies", new(1, 2));
        attacker.ConcealmentState.Invisible = new() { SourceKey = "veil", ExpiresAtTu = 200 };
        var service = new BattleConcealmentService(state, grid, () => 10);
        service.GrantObservationSense(wearer, "ritual:ambush", 100, 6,
            seeInvisible: true, ignoreMagicalDarkness: true);
        _test.False(BattleConcealmentRules.CaptureQualification(state, grid, attacker, wearer).Invisible,
            "an invisible attacker is observed by the actual wearer target");
        _test.True(BattleConcealmentRules.CaptureQualification(state, grid, attacker, teammate).Invisible,
            "the same attacker remains unseen by a teammate who only shares position information");

        var ambush = new EquipmentAbilityAmbushDefinition { AllowRear = false };
        var candidate = new BattleAmbushCandidate("source", "binding", "reaction", "action",
            "group", 1, 1, 6, 0, "negative_energy", Array.Empty<StringName>(),
            Array.Empty<StringName>(), Array.Empty<StringName>(), ambush);
        var frozen = new Dictionary<StringName, bool>
        {
            [wearer.unit_id] = false,
            [teammate.unit_id] = true,
        };
        var plan = new BattleAmbushCommandPlan(frozen, true, new[] { candidate });
        _test.True(plan.ToPlainSnapshot().ContainsKey("unseen_by_target"),
            "ambush detached codec names the actual-target qualification map");
        _test.Eq(CollectAmbush(attacker, wearer, plan.Clone()).Count, 0,
            "actual wearer target does not grant invisibility ambush eligibility");
        _test.Eq(CollectAmbush(attacker, teammate, plan.Clone()).Count, 1,
            "same-faction teammate independently preserves invisibility ambush eligibility");
    }

    private static List<BattleEquipmentAbilityBonusDamageDiceResult> CollectAmbush(
        BattleUnitState attacker, BattleUnitState target, BattleAmbushCommandPlan plan)
    {
        var action = new BattleAttackActionContext(new BattleAttackActionId(1), 1,
            BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon,
            new BattleRootDamageCommandState(ambushActorId: attacker.unit_id, ambushPlan: plan));
        var result = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
        BattleEquipmentAmbushRules.Collect(new BattleEquipmentAbilityDirectDamageContext
        {
            SourceUnit = attacker,
            TargetUnit = target,
            DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
            IsMainDirectEffect = true,
            HasAttackCheck = true,
            AttackSucceeded = true,
            DeliveryKind = BattleAttackDeliveryKind.MeleeWeapon,
            AttackAction = action,
        }, result);
        return result;
    }

    private static BattleState Board()
    {
        var state = BattleTestFixture.BuildFlatState("observation_senses", new(10, 5));
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" }));
        return state;
    }

    private static BattleUnitState Unit(BattleState state, string id, string faction, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = id }
            .WithCombatResourcesForTest(hp: 100, ap: 3, isAlive: true);
        unit.SetAnchorCoord(coord);
        state.SetUnit(unit);
        return unit;
    }

    private static BattleConcealmentField Smoke(string source, params Vector2I[] cells) => new()
    {
        SourceKey = source,
        CreatorUnitId = "foreign_smoke_creator",
        ExpiresAtTu = 100,
        Cells = new List<Vector2I>(cells),
    };

    private static void SetFootprint(BattleUnitState unit, Vector2I size, params Vector2I[] occupied)
    {
        unit.RestoreGeometryForMutationSnapshotExact(BattleUnitGeometrySnapshot.Present(
            unit.GetAnchorCoord(), BattleUnitState.BodySizeMedium, "medium", size,
            new Vector2IList(occupied)));
    }
}
