using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_viper_redirect_packet_fact_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestReceiverShieldRemovesPoisonFactBeforePhysicalHpLoss();
            TestActualPoisonHpLossStillTriggersInjection();
            TestRedirectedPoisonDoesNotUnlockOriginalTargetStatus();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Viper redirected packet fact regression"));
    }

    private void TestReceiverShieldRemovesPoisonFactBeforePhysicalHpLoss()
    {
        using var fixture = new Fixture(receiverShield: 5);
        AttackEffectResolutionResult result = fixture.ResolveMixedPacket();
        DamageEventResult redirected = result.DamageEvents.Single(value =>
            value.RedirectedToUnitId == fixture.Protector.unit_id);

        _test.Eq(fixture.Protector.GetCurrentHp(), 94,
            "The receiver shield absorbs poison 1 and the first physical 4 before physical HP loses 6.");
        _test.False(fixture.Protector.HasStatusEffect("poisoned"),
            "A poison component fully absorbed by the receiver shield cannot trigger Viper injection from later physical HP loss.");
        _test.Eq(OriginalHpDamage(redirected, "poison"), 0,
            "Packet segments preserve that redirected poison caused no original-type HP damage.");
        _test.Eq(OriginalHpDamage(redirected, "physical_blunt"), 6,
            "Packet segments attribute the surviving redirected HP damage to physical damage.");
    }

    private void TestActualPoisonHpLossStillTriggersInjection()
    {
        using var fixture = new Fixture(receiverShield: 0);
        AttackEffectResolutionResult result = fixture.ResolveMixedPacket();
        DamageEventResult redirected = result.DamageEvents.Single(value =>
            value.RedirectedToUnitId == fixture.Protector.unit_id);

        _test.True(fixture.Protector.HasStatusEffect("poisoned"),
            "A redirected poison component that causes actual HP loss still triggers Viper injection.");
        _test.Eq(OriginalHpDamage(redirected, "poison"), 1,
            "Packet segments retain the poison component's actual original-type HP loss.");
        _test.Eq(OriginalHpDamage(redirected, "physical_blunt"), 10,
            "The following physical component retains its own actual original-type HP loss.");
    }

    private void TestRedirectedPoisonDoesNotUnlockOriginalTargetStatus()
    {
        using var fixture = new Fixture(receiverShield: 0);
        fixture.ResolveMixedPacket(includeOriginalTargetStatus: true);

        _test.False(fixture.Protected.HasStatusEffect("poisoned"),
            "The receiver's redirected poison HP loss cannot unlock a poison-gated status on the untouched original target.");
        _test.True(fixture.Protector.HasStatusEffect("poisoned"),
            "The same redirected poison HP loss remains visible to Viper's receiver-targeted command reaction.");
    }

    private static int OriginalHpDamage(DamageEventResult damage, StringName tag) =>
        (damage.PacketSegments ?? Array.Empty<BattleDamagePacketSegment>())
            .Where(segment => segment.DamageTag == tag)
            .Sum(segment => segment.OriginalTypeHpDamage);

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Attacker = Unit("viper_attacker", "player", new(1, 1));
        internal readonly BattleUnitState Protected = Unit("protected_target", "enemy", new(3, 1));
        internal readonly BattleUnitState Protector = Unit("redirect_receiver", "enemy", new(3, 2));

        internal Fixture(int receiverShield)
        {
            Runtime.setup(equipment_ability_bindings:
                new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                {
                    ["test.viper.redirect_injection"] = InjectionBinding(),
                    ["test.redirect_binding"] = RedirectBinding(),
                });
            Attacker.ReplaceEquipmentAbilityProjectionTyped(new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "test:viper_badge",
                    SourceEquipmentInstanceId = "viper_badge",
                    EquipmentDefId = "test_viper_badge",
                    SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
                    AbilityIds = new List<StringName> { "test.viper.redirect_injection" },
                },
            }, Array.Empty<BattleTemporalProgressModifierState>());
            Protector.ReplaceEquipmentAbilityProjectionTyped(new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "test:redirect_receiver",
                    SourceEquipmentInstanceId = "redirect_receiver_item",
                    EquipmentDefId = "test_redirect_item",
                    SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
                    AbilityIds = new List<StringName> { "test.redirect_binding" },
                },
            }, Array.Empty<BattleTemporalProgressModifierState>());

            State = BattleTestFixture.BuildFlatState("viper_redirect_packet", new Vector2I(6, 6));
            BattleTestFixture.InstallUnits(State, new[] { Attacker }, new[] { Protected, Protector });
            Runtime.SetupStateForTests(State);
            BattleEquipmentDefenseSource redirect = Protector.EquipmentDefenseState.Sources.Single(source =>
                source.BindingId == new StringName("test.redirect_binding"));
            Protector.EquipmentDefenseState.Preparations[redirect.Key] =
                new BattleEquipmentDefensePreparation("test.redirect_prepare", Protected.unit_id);
            if (receiverShield > 0)
                Protector.ReplaceShieldStateTyped(receiverShield, receiverShield, 300,
                    "receiver_shield", Protector.unit_id, "test");
        }

        internal AttackEffectResolutionResult ResolveMixedPacket(bool includeOriginalTargetStatus = false)
        {
            using var physical = new CombatDamageSegmentDef
            {
                damage_tag = "physical_blunt",
                power = 10,
            };
            using var resource = new CombatEffectDef
            {
                effect_type = "damage",
                damage_tag = "poison",
                power = 1,
            };
            resource.extra_damage_segments.Add(physical);
            CombatEffectDefinition effect = CombatEffectDefinition.FromDiagnosticFixture(
                resource,
                "test://viper_redirect_packet"
            );
            var root = new BattleRootDamageCommandState(State);
            var action = new BattleAttackActionContext(
                new BattleAttackActionId(1),
                1,
                BattleEffectOrigin.PlayerCommand(),
                BattleAttackDeliveryKind.MeleeWeapon,
                root
            );
            IReadOnlyList<CombatEffectDefinition> effects = includeOriginalTargetStatus
                ? new[]
                {
                    effect,
                    BattleRuntimeEffectDefinitions.Create(
                        effectType: "status",
                        statusId: "poisoned",
                        durationTu: 120,
                        requiredActualHpLossDamageTag: "poison"
                    ),
                }
                : new[] { effect };
            return Runtime.GetDamageResolver().ResolveEffects(
                Attacker,
                Protected,
                effects,
                DamageResolutionContext.ForSkill("test_viper_melee")
                    .WithBattleState(State)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithAttackAction(action)
            );
        }

        private static EquipmentAbilityBindingDefinition InjectionBinding() => new()
        {
            BindingId = "test.viper.redirect_injection",
            Reactions = new[]
            {
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = "test.viper.redirect_poison",
                    Trigger = EquipmentAbilityTriggerKind.OnQualifiedCommandDamage,
                    Timing = EquipmentAbilityTimingKind.AfterDamage,
                    OnceScope = "root_command",
                    ConditionGroup = new EquipmentConditionGroupDefinition
                    {
                        Mode = "all",
                        Conditions = new[]
                        {
                            StringFact("damage_tag", "eq", "poison"),
                            IntFact("original_type_hp_damage", "gt", 0),
                        },
                    },
                    Actions = new[]
                    {
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "test.viper.apply_poison",
                            Kind = EquipmentAbilityActionKind.ApplyStatus,
                            PayloadDefinition = new ApplyStatusActionPayloadDefinition
                            {
                                TargetSelector = "attack_target",
                                StatusId = "poisoned",
                                DurationTu = 120,
                                StackDelta = 1,
                                StackLimit = 1,
                                StackBehavior = "refresh",
                            },
                        },
                    },
                },
            },
        };

        private static EquipmentAbilityBindingDefinition RedirectBinding() => new()
        {
            BindingId = "test.redirect_binding",
            Profiles = EquipmentAbilityBindingProfileSet.Of(new EquipmentDefenseProfileDefinition[]
            {
                new EquipmentDamageRedirectDefenseDefinition
                {
                    ProfileId = "test.redirect_profile",
                    ReplacementGroupId = "test.redirect_group",
                    ActivationSkillId = "test.redirect_prepare",
                    TargetRadius = 1,
                },
            }),
        };

        private static EquipmentAbilityConditionDefinition StringFact(
            StringName factId,
            StringName compare,
            StringName value
        ) => new()
        {
            ConditionId = $"condition.test.{factId}.{compare}.{value}",
            Kind = EquipmentAbilityConditionKind.CompareFact,
            PayloadDefinition = new CompareFactConditionPayloadDefinition
            {
                Left = new EquipmentAbilityFactQueryDefinition
                    { QueryKind = "fact", FactId = ParseTestFact(factId) },
                Compare = compare,
                Right = new EquipmentAbilityFactQueryDefinition
                    { QueryKind = "literal", StringNameLiteral = value },
            },
        };

        private static EquipmentAbilityConditionDefinition IntFact(
            StringName factId,
            StringName compare,
            int value
        ) => new()
        {
            ConditionId = $"condition.test.{factId}.{compare}.{value}",
            Kind = EquipmentAbilityConditionKind.CompareFact,
            PayloadDefinition = new CompareFactConditionPayloadDefinition
            {
                Left = new EquipmentAbilityFactQueryDefinition
                    { QueryKind = "fact", FactId = ParseTestFact(factId) },
                Compare = compare,
                Right = new EquipmentAbilityFactQueryDefinition
                    { QueryKind = "literal", IntLiteral = value },
            },
        };

        private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 100);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
            unit.SetEquipmentView(new EquipmentState());
            return unit;
        }

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }

    private static EquipmentAbilityFactKind ParseTestFact(string factId) =>
        EquipmentAbilityKindWire.TryParseFact(factId, out EquipmentAbilityFactKind fact)
            ? fact
            : throw new ArgumentException($"Unknown fact '{factId}'.");
}
