using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_movement_attack_preparation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            TestSchemaValidation();
            TestBleedTimeline();
            TestBleedRefreshAndImmunity();
            var actor = Unit("actor", "allies", new(1, 1));
            var target = Unit("target", "enemies", new(2, 1));
            state = BattleTestFixture.BuildFlatState("movement_attack", new(6, 6));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target });
            state.active_unit_id = actor.unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            runtime = new BattleRuntimeModule();
            runtime.setup();
            runtime.SetupStateForTests(state);
            var p = Profile();
            actor.MovementAttackState.Sources = new[] { new BattleMovementAttackSource("source", "binding", p) };
            actor.MovementAttackState.BeginNormalAction(1);
            Step(actor, new(2, 1)); Step(actor, new(2, 2));
            _test.Eq(actor.MovementAttackState.Steps, 2, "two actual adjacent ordinary steps prepare the attack");
            _test.Eq(actor.MovementAttackState.StraightSteps, 1, "turning resets only the straight run");
            actor.CharacterLevel = 17;
            actor.attribute_snapshot.SetValue("agility_modifier", 4);
            var plan = BattleEquipmentMovementAttackRules.CapturePlan(state, actor, true);
            _test.Eq(plan.Candidates.Count, 1, "ordinary own action can freeze the prepared package");
            _test.Eq(plan.Candidates[0].DiceCount, 4, "level 17 selects the authored ninth-piece growth");
            _test.Eq(plan.Candidates[0].FlatBonus, 4, "nonnegative agility is captured separately");
            actor.CharacterLevel = 1;
            actor.attribute_snapshot.SetValue("agility_modifier", -2);
            actor.MovementAttackState.ClearPreparation();
            _test.Eq(plan.Candidates[0].DiceCount, 4, "submitted package survives later level changes");
            _test.Eq(plan.Candidates[0].FlatBonus, 4, "submitted package survives later agility changes");
            var root = new BattleRootDamageCommandState();
            root.RegisterMovementAttackPlan(actor.unit_id, plan);
            var action = new BattleAttackActionContext(new(1), 1, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon, root);
            var query = new BattleEquipmentAbilityDirectDamageContext
            {
                SourceUnit = actor, TargetUnit = target, BattleState = state, AttackAction = action,
                DamageOriginKind = BattleDamageOriginKind.MainDirectEffect, IsMainDirectEffect = true,
                IncludesWeaponDamage = true, HasAttackCheck = true, AttackSucceeded = true,
                DeliveryKind = BattleAttackDeliveryKind.MeleeWeapon,
            };
            var results = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
            BattleEquipmentMovementAttackRules.Collect(query, results);
            _test.Eq(results.Count, 1, "pure query offers the frozen package");
            _test.False(actor.MovementAttackState.IsConsumed(p.GroupId), "query leaves the real action allowance intact");
            _test.True(plan.TryReserve(actor, target.unit_id, 1, 0, plan.Candidates[0]), "first successful hit reserves the package");
            _test.False(plan.TryReserve(actor, target.unit_id, 1, 1, plan.Candidates[0]), "another effect cannot duplicate the package");
            plan.ObserveHpDamage(target.unit_id, 1, 1, 1, "source", p.GroupId);
            _test.False(plan.Hits[0].QualifiedHpDamage, "another direct effect cannot qualify the pounce HP fact");
            plan.ObserveHpDamage(target.unit_id, 1, 0, 1, "source", "other_group");
            _test.False(plan.Hits[0].QualifiedHpDamage, "another equipment bundle cannot qualify the pounce HP fact");
            plan.ObserveHpDamage(target.unit_id, 1, 0, 1, "source", p.GroupId);
            _test.True(plan.Hits[0].QualifiedHpDamage, "the matching pounce bundle records actual HP loss");
            var clone = actor.DuplicateForPreview();
            clone.MovementAttackState.BeginNormalAction(2);
            Step(clone, clone.GetAnchorCoord() + Vector2I.Right);
            _test.Eq(actor.MovementAttackState.Steps, 0, "detached movement does not change live preparation");
            _test.True(actor.MovementAttackState.IsConsumed(p.GroupId), "detached new action cannot reset the real allowance");
            actor.MovementAttackState.BeginNormalAction(2);
            Step(actor, actor.GetAnchorCoord() + Vector2I.Right);
            Step(actor, actor.GetAnchorCoord() + Vector2I.Right);
            _test.False(actor.MovementAttackState.IsConsumed(p.GroupId), "only the next normal action renews the success budget");
            actor.SetAnchorCoord(actor.GetAnchorCoord() + Vector2I.Down);
            _test.Eq(actor.MovementAttackState.Steps, 0, "nonordinary displacement clears preparation");
            actor.MovementAttackState.BleedReadyAtTu[p.GroupId.ToString()] = 120;
            actor.EquipmentTemporalState.ClearTransient();
            _test.Eq(actor.MovementAttackState.BleedReadyAtTu[p.GroupId.ToString()], 120, "source cleanup preserves the battle cooldown");
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); RequestTestExit(_test.Finish("movement attack preparation")); }
    }

    private void TestSchemaValidation()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        var context = new EquipmentAbilityContentValidationContext
        {
            KnownTraitIds = new HashSet<StringName> { "trait.movement" },
            KnownStatusIds = new HashSet<StringName>(), WindupSkillIds = new HashSet<StringName>(),
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
        };
        EquipmentMovementAttackProfileImportModel P(int firstLevel = 1, int tick = 60, int duration = 120,
            bool damage = true) => new()
        {
            profile_id = "pounce", group_id = "pounce_group", min_steps = damage ? 2 : 0,
            dice_sides = damage ? 6 : 0, damage_tag = damage ? "physical_slash" : "",
            level_dice_steps = damage ? new[] { new EquipmentAbilityAmbushLevelStepImportModel(firstLevel, 2),
                new EquipmentAbilityAmbushLevelStepImportModel(17, 4) } : Array.Empty<EquipmentAbilityAmbushLevelStepImportModel>(),
            bleed_status_id = damage ? "test_wound" : "", bleed_straight_steps = damage ? 3 : 0,
            bleed_duration_tu = damage ? duration : 0, bleed_tick_interval_tu = damage ? tick : 0,
            bleed_dice_count = damage ? 1 : 0, bleed_dice_sides = damage ? 6 : 0, bleed_cooldown_tu = damage ? 120 : 0,
        };
        foreach (var test in new[] { (P(), true), (P(firstLevel: 5), false), (P(firstLevel: 17), false),
            (P(tick: 0), false), (P(duration: 125), false), (P(damage: false), false),
            (P(tick: 61, duration: 122), false) })
        {
            var pack = new EquipmentAbilityContentPackImportModel { pack_id = "movement_test", schema_version = 1,
                bindings = new[] { new EquipmentAbilityBindingImportModel { binding_id = "movement", trait_id = "trait.movement",
                    override_mode = "add", allowed_source_kinds = new[] { "equipment_fixed" },
                    movement_attack_profiles = new[] { test.Item1 } } } };
            var result = registry.Rebuild(new[] { pack }, context);
            _test.Eq(result.Success, test.Item2, "movement profile strict validation: " + string.Join(" | ", result.Errors));
            if (!test.Item2) _test.True(result.Errors.Any(e => e.Contains("EQA_MOVEMENT_ATTACK_INVALID", StringComparison.Ordinal)),
                "malformed movement profile is rejected by its own validator");
        }
    }

    private void TestBleedTimeline()
    {
        using var f = new BleedFixture();
        f.Pounce(f.Actor);
        var wound = f.Target.GetStatusEffect("test_wound");
        _test.True(wound != null, "matching actual pounce HP requests the canonical timeline status");
        if (wound == null) return;
        _test.Eq(wound.timeline_damage_dice_count, 1, "applied wound carries typed timeline damage dice");
        _test.Eq(wound.next_tick_at_tu, 60, "the first tick is anchored sixty TU after application");
        _test.Eq(f.Target.GetCurrentHp(), 100, "status application has no immediate damage tick");
        _test.Eq(f.Actor.MovementAttackState.BleedReadyAtTu["pounce_group"], 120, "successful application starts the source cooldown");
        f.Advance(55);
        _test.Eq(f.Target.GetCurrentHp(), 100, "no damage occurs before the first due tick");
        f.Advance(5);
        _test.Eq(f.Target.GetCurrentHp(), 94, "the actual timeline owner applies one D6 at sixty TU");
        f.RemoveSource(f.Actor);
        _test.True(f.Target.HasStatusEffect("test_wound"), "removing the attacker source leaves an existing wound active");
        _test.Eq(f.Actor.MovementAttackState.BleedReadyAtTu["pounce_group"], 120, "source loss preserves the battle cooldown");
        f.Advance(60);
        _test.Eq(f.Target.GetCurrentHp(), 88, "the tick at exact expiry applies before status removal");
        _test.False(f.Target.HasStatusEffect("test_wound"), "the two-tick wound expires at one hundred twenty TU");
    }

    private void TestBleedRefreshAndImmunity()
    {
        using (var f = new BleedFixture())
        {
            f.Pounce(f.Actor);
            f.Advance(30);
            f.Pounce(f.Other);
            var refreshed = f.Target.GetStatusEffect("test_wound");
            _test.Eq(refreshed?.next_tick_at_tu ?? 0, 60, "another source refresh preserves the not-yet-due tick clock");
            _test.Eq(refreshed?.source_unit_id ?? new StringName(""), f.Actor.unit_id, "equal-power refresh preserves the original damage owner");
            _test.Eq(refreshed?.duration ?? 0, 120, "refresh extends the lifetime from the current TU");
            _test.Eq(f.Target.GetCurrentHp(), 100, "refresh does not add an immediate tick");
            f.Pounce(f.Other);
            _test.Eq(refreshed?.next_tick_at_tu ?? 0, 60, "cooldown prevents repeated refresh from moving the clock");
            f.Advance(30);
            _test.Eq(f.Target.GetCurrentHp(), 94, "refresh does not postpone the original sixty-TU tick");
            f.Advance(60);
            _test.Eq(f.Target.GetCurrentHp(), 88, "refreshed contribution retains its second due tick");
            f.Advance(30);
            _test.False(f.Target.HasStatusEffect("test_wound"), "refreshed lifetime ends without an extra immediate tick");
        }
        using (var immune = new BleedFixture("frightened"))
        {
            immune.Target.AddSaveImmunityTagTyped("frightened");
            immune.Pounce(immune.Actor);
            _test.False(immune.Target.HasStatusEffect("frightened"), "canonical status immunity rejects the wound request");
            _test.False(immune.Actor.MovementAttackState.BleedReadyAtTu.ContainsKey("pounce_group"),
                "a rejected status request never starts the bleed cooldown");
        }
    }

    private sealed class BleedFixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime;
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Other;
        internal readonly BattleUnitState Target;
        private long _serial;
        internal BleedFixture(string status = "test_wound")
        {
            var profile = new EquipmentMovementAttackProfileDefinition { ProfileId = "pounce", GroupId = "pounce_group",
                MinSteps = 2, DiceSides = 6, DamageTag = "physical_slash", LevelDiceSteps = new[] { new EquipmentAbilityAmbushLevelStep(1, 2) },
                BleedStatusId = status, BleedStraightSteps = 3, BleedDurationTu = 120, BleedTickIntervalTu = 60,
                BleedDiceCount = 1, BleedDiceSides = 6, BleedCooldownTu = 120 };
            Runtime = new BattleRuntimeModule();
            Runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                { ["movement"] = new() { BindingId = "movement", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { profile })} });
            State = BattleTestFixture.BuildFlatState("movement_bleed", new(6, 6));
            Actor = Unit("bleed_actor", "allies", new(1, 1));
            Other = Unit("bleed_other", "allies", new(1, 3));
            Target = Unit("bleed_target", "enemies", new(4, 1));
            Attach(Actor); Attach(Other);
            BattleTestFixture.InstallUnits(State, new[] { Actor, Other }, new[] { Target });
            Runtime.SetupStateForTests(State);
            Runtime.ConfigureDamageResolverForTests(new FixedRollDamageResolver());
            foreach (var unit in State.GetUnitsTyped()) unit.SetActionThresholdTyped(1000000);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.ReconcileEquipmentTemporalState();
        }
        private static void Attach(BattleUnitState actor) => actor.ReplaceEquipmentAbilityProjectionTyped(
            new[] { new BattleEquipmentAbilitySourceState { EffectiveInstanceKey = actor.unit_id, SourceEquipmentInstanceId = actor.unit_id,
                EquipmentDefId = "movement", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new StringNameList(new StringName[] { "movement" }) } }, null);
        internal void RemoveSource(BattleUnitState actor)
        {
            actor.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
            Runtime.ReconcileEquipmentTemporalState();
        }
        internal void Pounce(BattleUnitState actor)
        {
            actor.MovementAttackState.BeginNormalAction(++_serial);
            var source = actor.MovementAttackState.Sources.Single();
            var candidate = new BattleMovementAttackCandidate(source, 1, 0, 2, 0, 3, actor.MovementAttackState.NormalActionSerial);
            var plan = new BattleMovementAttackCommandPlan(new[] { candidate });
            using var batch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(Runtime, batch, () =>
            {
                var root = Runtime._attackActionCoordinator.CurrentRootDamageState;
                root.RegisterMovementAttackPlan(actor.unit_id, plan);
                plan.TryReserve(actor, Target.unit_id, _serial, 0, candidate);
                plan.ObserveHpDamage(Target.unit_id, _serial, 0, 1, source.SourceKey, source.Profile.GroupId);
            });
        }
        internal void Advance(int delta)
        {
            using var batch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(Runtime, batch, BattleEffectOrigin.Timeline("timeline_tick"),
                () => Runtime._timeline_driver.ApplyTimelineStep(batch, delta));
        }
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }

    private static void Step(BattleUnitState actor, Vector2I to)
    { actor.MovementAttackState.ExpectOrdinaryStep(actor.GetAnchorCoord(), to); actor.SetAnchorCoord(to); }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = id, CharacterLevel = 1 };
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.SetCombatResources(100, 0, 0, 0, 2, 4);
        unit.SetAnchorCoord(coord);
        unit.SetUnarmedWeaponProjectionTyped();
        return unit;
    }
    private static EquipmentMovementAttackProfileDefinition Profile() => new()
    {
        ProfileId = "pounce", GroupId = "movement_attack", MinSteps = 2, DiceSides = 6,
        DamageTag = "physical_slash", AgilityModifierMultiplier = 1,
        LevelDiceSteps = new[] { new EquipmentAbilityAmbushLevelStep(1, 2), new EquipmentAbilityAmbushLevelStep(5, 3),
            new EquipmentAbilityAmbushLevelStep(11, 3), new EquipmentAbilityAmbushLevelStep(17, 4) },
    };
}
