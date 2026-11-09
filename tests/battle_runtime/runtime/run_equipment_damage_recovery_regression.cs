using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_damage_recovery_regression : LifecycleTestSceneTree
{
    private static readonly StringName BindingId = "binding.test.damage_recovery";
    private static readonly StringName PreparedStatusId = "test_damage_recovery_prepared";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestOpposingFactionFactIsClosedVocabulary();
            TestEnemyDamageHealsHalfAndConsumesPreparation();
            TestOneDamageConsumesEvenWhenHealRoundsToZero();
            TestShieldAllyAndSelfDamageDoNotConsume();
            TestCanonicalHealingModifierApplies();
            TestFatalRecoveryUsesSufferedHpDamageAfterArbitration();
            TestUnpreventedDeathCannotRecover();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment damage recovery regression"));
    }

    private void TestOpposingFactionFactIsClosedVocabulary()
    {
        _test.True(
            EquipmentAbilityClosedVocabulary.IsKnownFactId("is_opposing_faction"),
            "is_opposing_faction should be a generic closed-vocabulary fact."
        );
    }

    private void TestEnemyDamageHealsHalfAndConsumesPreparation()
    {
        using Fixture fixture = Fixture.Create(includeFatalIntercept: false);
        fixture.Wearer.SetCurrentHp(50);
        fixture.Prepare();

        AttackEffectResolutionResult result = fixture.Damage(
            fixture.Enemy,
            fixture.Wearer,
            10
        );

        _test.Eq(result.HpDamage, 10, "the damage result should retain 10 suffered HP damage.");
        _test.Eq(
            fixture.Wearer.GetCurrentHp(),
            45,
            "10 enemy HP damage should resolve first, then canonically heal floor(10 * 0.5)."
        );
        _test.False(
            fixture.Wearer.HasStatusEffect(PreparedStatusId),
            "a qualifying enemy HP-damage event should consume the prepared status."
        );
    }

    private void TestOneDamageConsumesEvenWhenHealRoundsToZero()
    {
        using Fixture fixture = Fixture.Create(includeFatalIntercept: false);
        fixture.Wearer.SetCurrentHp(50);
        fixture.Prepare();

        fixture.Damage(fixture.Enemy, fixture.Wearer, 1);

        _test.Eq(
            fixture.Wearer.GetCurrentHp(),
            49,
            "one HP damage should produce a zero recovery after floor division."
        );
        _test.False(
            fixture.Wearer.HasStatusEffect(PreparedStatusId),
            "one positive HP damage should still consume preparation when recovery is zero."
        );
    }

    private void TestShieldAllyAndSelfDamageDoNotConsume()
    {
        using Fixture fixture = Fixture.Create(includeFatalIntercept: false);
        fixture.Wearer.SetCurrentHp(50);
        fixture.Prepare();
        fixture.Wearer.ReplaceShieldStateTyped(
            10,
            10,
            120,
            "test_damage_recovery_shield",
            fixture.Wearer.unit_id,
            "test_damage_recovery_prepare"
        );

        fixture.Damage(fixture.Enemy, fixture.Wearer, 5);
        _test.Eq(fixture.Wearer.GetCurrentHp(), 50, "fully shielded damage should not touch HP.");
        _test.True(
            fixture.Wearer.HasStatusEffect(PreparedStatusId),
            "fully shielded damage should not consume preparation."
        );

        fixture.Wearer.ReplaceShieldStateTyped(0, 0, -1, "", "", "");
        fixture.Damage(fixture.Ally, fixture.Wearer, 4);
        _test.Eq(fixture.Wearer.GetCurrentHp(), 46, "ally damage should apply without ring recovery.");
        _test.True(
            fixture.Wearer.HasStatusEffect(PreparedStatusId),
            "same-faction damage should not consume preparation."
        );

        fixture.Damage(fixture.Wearer, fixture.Wearer, 4);
        _test.Eq(fixture.Wearer.GetCurrentHp(), 42, "self damage should apply without ring recovery.");
        _test.True(
            fixture.Wearer.HasStatusEffect(PreparedStatusId),
            "self damage should not consume preparation."
        );
    }

    private void TestCanonicalHealingModifierApplies()
    {
        using Fixture fixture = Fixture.Create(includeFatalIntercept: false);
        fixture.Wearer.SetCurrentHp(40);
        fixture.Wearer.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = "test_half_healing",
                duration = 120,
                heal_multiplier_percent = 50,
            }
        );
        fixture.Prepare();

        fixture.Damage(fixture.Enemy, fixture.Wearer, 10);

        _test.Eq(
            fixture.Wearer.GetCurrentHp(),
            32,
            "the five-point conversion recovery should pass through canonical 50% healing reduction."
        );
        _test.False(
            fixture.Wearer.HasStatusEffect(PreparedStatusId),
            "healing reduction should not prevent preparation consumption."
        );
    }

    private void TestFatalRecoveryUsesSufferedHpDamageAfterArbitration()
    {
        using Fixture fixture = Fixture.Create(includeFatalIntercept: true);
        fixture.Wearer.SetCurrentHp(10);
        fixture.Prepare();

        AttackEffectResolutionResult result = fixture.Damage(
            fixture.Enemy,
            fixture.Wearer,
            20
        );

        _test.True(fixture.Wearer.IsAlive(), "fatal arbitration should recover the wearer first.");
        _test.Eq(
            result.HpDamage,
            10,
            "fatal recovery must not reduce the frozen actual HP-loss fact from 10 to the net HP delta."
        );
        _test.Eq(
            fixture.Wearer.GetCurrentHp(),
            9,
            "recovery to 4 HP should be followed by floor(10 * 0.5) canonical healing."
        );
        _test.False(
            fixture.Wearer.HasStatusEffect(PreparedStatusId),
            "a survived fatal hit should consume preparation after its recovery."
        );
    }

    private void TestUnpreventedDeathCannotRecover()
    {
        using Fixture fixture = Fixture.Create(includeFatalIntercept: false);
        fixture.Wearer.SetCurrentHp(10);
        fixture.Prepare();

        AttackEffectResolutionResult result = fixture.Damage(
            fixture.Enemy,
            fixture.Wearer,
            20
        );

        _test.False(fixture.Wearer.IsAlive(), "an unprotected fatal hit should leave the wearer dead.");
        _test.Eq(fixture.Wearer.GetCurrentHp(), 0, "dead wearers cannot receive conversion healing.");
        _test.Eq(result.HpDamage, 10, "fatal HP damage should be capped by HP before damage.");
    }

    private static EquipmentAbilityBindingDefinition BuildBinding(bool includeFatalIntercept)
    {
        var reaction = new EquipmentAbilityReactionDefinition
        {
            ReactionId = "reaction.test.damage_recovery",
            Trigger = EquipmentAbilityTriggerKind.OnDamageTakenFinalized,
            Timing = EquipmentAbilityTimingKind.AfterDamage,
            ConditionGroup = new EquipmentConditionGroupDefinition
            {
                Mode = "all",
                Conditions = new[]
                {
                    HasPreparedStatus(),
                    IntFact("hp_damage", "gt", 0),
                    IntFact("is_opposing_faction", "eq", 1),
                    IntFact("is_self_damage", "eq", 0),
                },
            },
            Actions = new[]
            {
                new EquipmentAbilityActionDefinition
                {
                    ActionId = "action.test.damage_recovery.heal",
                    Kind = EquipmentAbilityActionKind.HealFromFact,
                    PayloadDefinition = new HealFromFactActionPayloadDefinition
                    {
                        TargetSelector = "source",
                        AmountFact = new EquipmentAbilityFactQueryDefinition
                        {
                            QueryKind = "fact",
                            FactId = EquipmentAbilityFactKind.HpDamage,
                        },
                        MultiplierPercent = 50,
                    },
                },
                new EquipmentAbilityActionDefinition
                {
                    ActionId = "action.test.damage_recovery.consume",
                    Kind = EquipmentAbilityActionKind.ClearStatus,
                    PayloadDefinition = new ClearStatusActionPayloadDefinition
                    {
                        TargetSelector = "source",
                        StatusId = PreparedStatusId,
                    },
                },
            },
        };
        return new EquipmentAbilityBindingDefinition
        {
            BindingId = BindingId,
            TraitId = "trait.test.damage_recovery",
            ActivationStatusId = PreparedStatusId,
            Reactions = new[] { reaction },
            FatalIntercepts = includeFatalIntercept
                ? new[]
                {
                    new EquipmentFatalInterceptDefinition
                    {
                        InterceptId = "test_damage_recovery_fatal_guard",
                        ResolutionOrder = 10,
                        ProtectionPriority = 100,
                        UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                        MaxAttemptsPerPeriod = 1,
                        ConsumeOnAttempt = true,
                        RecoveryKind = EquipmentFatalInterceptRecoveryKind.MaxHpPercent,
                        RecoveryPercentBasisPoints = 400,
                    },
                }
                : Array.Empty<EquipmentFatalInterceptDefinition>(),
        };
    }

    private static EquipmentAbilityConditionDefinition HasPreparedStatus() => new()
    {
        ConditionId = "condition.test.damage_recovery.prepared",
        Kind = EquipmentAbilityConditionKind.HasStatus,
        PayloadDefinition = new HasStatusConditionPayloadDefinition
        {
            Subject = "source",
            StatusId = PreparedStatusId,
        },
    };

    private static EquipmentAbilityConditionDefinition IntFact(
        StringName factId,
        StringName compare,
        int value
    ) => new()
    {
        ConditionId = $"condition.test.damage_recovery.{factId}",
        Kind = EquipmentAbilityConditionKind.CompareFact,
        PayloadDefinition = new CompareFactConditionPayloadDefinition
        {
            Left = new EquipmentAbilityFactQueryDefinition
            {
                QueryKind = "fact",
                FactId = ParseTestFact(factId),
            },
            Compare = compare,
            Right = new EquipmentAbilityFactQueryDefinition
            {
                QueryKind = "literal",
                IntLiteral = value,
            },
        },
    };

    private sealed class Fixture : IDisposable
    {
        private Fixture(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState wearer,
            BattleUnitState enemy,
            BattleUnitState ally
        )
        {
            Runtime = runtime;
            State = state;
            Wearer = wearer;
            Enemy = enemy;
            Ally = ally;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Wearer { get; }
        internal BattleUnitState Enemy { get; }
        internal BattleUnitState Ally { get; }

        internal static Fixture Create(bool includeFatalIntercept)
        {
            EquipmentAbilityBindingDefinition binding = BuildBinding(includeFatalIntercept);
            var runtime = new BattleRuntimeModule();
            runtime.setup(
                equipment_ability_bindings:
                    new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                    {
                        [BindingId] = binding,
                    }
            );
            BattleUnitState wearer = Unit("damage_recovery_wearer", "heroes");
            BattleUnitState enemy = Unit("damage_recovery_enemy", "enemies");
            BattleUnitState ally = Unit("damage_recovery_ally", "heroes");
            wearer.SetAnchorCoord(Vector2I.Zero);
            enemy.SetAnchorCoord(new Vector2I(1, 0));
            ally.SetAnchorCoord(new Vector2I(0, 1));
            var state = new BattleState { battle_id = "equipment_damage_recovery_test" };
            state.SetUnit(wearer);
            state.SetUnit(enemy);
            state.SetUnit(ally);
            return new Fixture(runtime, state, wearer, enemy, ally);
        }

        internal void Prepare()
        {
            Wearer.SetStatusEffect(
                new BattleStatusEffectState
                {
                    status_id = PreparedStatusId,
                    source_unit_id = Wearer.unit_id,
                    duration = 120,
                    stacks = 1,
                }
            );
        }

        internal AttackEffectResolutionResult Damage(
            BattleUnitState source,
            BattleUnitState target,
            int amount
        )
        {
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                power: amount,
                damageTag: "force"
            );
            return Runtime.GetDamageResolver().ResolveEffects(
                source,
                target,
                new[] { effect },
                DamageResolutionContext
                    .Create(
                        criticalHit: false,
                        attackSuccess: true,
                        secondaryHitSuccess: false,
                        skillId: "test_damage_recovery_hit"
                    )
                    .WithBattleState(State)
            );
        }

        private static BattleUnitState Unit(StringName unitId, StringName factionId)
        {
            BattleUnitState unit = new BattleUnitState
            {
                unit_id = unitId,
                display_name = unitId.ToString(),
                faction_id = factionId,
            }.WithCombatResourcesForTest(hp: 100, isAlive: true);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
            return unit;
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
        }
    }

    private static EquipmentAbilityFactKind ParseTestFact(string factId) =>
        EquipmentAbilityKindWire.TryParseFact(factId, out EquipmentAbilityFactKind fact)
            ? fact
            : throw new ArgumentException($"Unknown fact '{factId}'.");
}
