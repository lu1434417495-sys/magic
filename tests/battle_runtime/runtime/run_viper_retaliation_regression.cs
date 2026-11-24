using System;
using System.Collections.Generic;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_viper_retaliation_regression : LifecycleTestSceneTree
{
    private const string HeadBindingId = "viper_retaliation_head";
    private const string CloakBindingId = "viper_retaliation_cloak";
    private const string HeadInstanceId = "instance:viper_head";
    private const string CloakInstanceId = "instance:viper_cloak";
    private const string FullTraitId = "gear_set.vipers_kiss.10.one_with_all_venoms";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestHeadWinsDailyAndSynchronizesCloakCooldown();
            TestCloakCooldownSurvivesTransfer();
            TestTenPieceBypassesHalfButNotImmunity();
        }
        catch (Exception ex)
        {
            _test.Fail($"Viper retaliation regression crashed: {ex}");
        }
        RequestTestExit(_test.Finish("Viper retaliation regression"));
    }

    private void TestHeadWinsDailyAndSynchronizesCloakCooldown()
    {
        using var fixture = new Fixture(includeHead: true, includeFullTrait: false);
        fixture.Hit(fixture.Wearer);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 98, "头巾每日额度可用时应在同组胜出。" );
        EquipmentInstanceState head = fixture.Wearer.GetEquipmentView()
            .GetEquippedInstance("head");
        _test.Eq(head.ability_usage_periods.Count, 1, "头巾胜出后应写入现有装备每日账本。" );
        _test.Eq(head.ability_usage_periods[0].UsedCount, 1, "头巾每天只消费一次。" );

        fixture.Hit(fixture.Wearer);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 98,
            "同TU第二段不得在头巾耗尽后立刻补披风反击。" );
        fixture.State.timeline.current_tu = 60;
        fixture.Hit(fixture.Wearer);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 96, "60TU后应由披风承担反击。" );
    }

    private void TestCloakCooldownSurvivesTransfer()
    {
        using var fixture = new Fixture(includeHead: false, includeFullTrait: false);
        fixture.Hit(fixture.Wearer);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 98, "披风首次应结算2D1测试反击。" );

        BattleUnitState transferee = BattleTestFixture.BuildUnit(
            "viper_transferee",
            "ally",
            new Vector2I(2, 3),
            currentHp: 100
        );
        fixture.State.SetUnit(transferee);
        fixture.State.ally_unit_ids.Add(transferee.unit_id);
        fixture.Runtime.GetGridService().PlaceUnit(
            fixture.State,
            transferee,
            transferee.GetAnchorCoord(),
            ignore_height: true,
            notifyPosition: false
        );
        fixture.InstallProjection(transferee, includeHead: false);
        fixture.Hit(transferee);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 98,
            "同一披风实例转移后对同一攻击者仍应保留目标冷却。" );
    }

    private void TestTenPieceBypassesHalfButNotImmunity()
    {
        using (var half = new Fixture(includeHead: false, includeFullTrait: true))
        {
            half.Attacker.SetDamageResistanceTyped("poison", "half");
            half.Hit(half.Wearer);
            _test.Eq(half.Attacker.GetCurrentHp(), 98,
                "十件trait只应让本次反噬绕过poison half tier。" );
        }
        using (var immune = new Fixture(includeHead: false, includeFullTrait: true))
        {
            immune.Attacker.SetDamageResistanceTyped("poison", "immune");
            immune.Hit(immune.Wearer);
            _test.Eq(immune.Attacker.GetCurrentHp(), 100,
                "十件反噬增强不得绕过poison immunity。" );
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime;
        internal readonly BattleEquipmentAbilityRuntimeService Service;
        internal readonly BattleState State;
        internal readonly BattleUnitState Wearer;
        internal readonly BattleUnitState Attacker;

        internal Fixture(bool includeHead, bool includeFullTrait)
        {
            Runtime = new BattleRuntimeModule();
            Runtime.setup(
                equipment_ability_bindings:
                    new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                    {
                        [HeadBindingId] = new()
                        {
                            BindingId = HeadBindingId,
                            Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { HeadDefinition() }),
                        },
                        [CloakBindingId] = new()
                        {
                            BindingId = CloakBindingId,
                            Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { CloakDefinition() }),
                        },
                    }
            );
            Service = Runtime.GetEquipmentAbilityRuntimeService();
            Wearer = BattleTestFixture.BuildUnit(
                "viper_retaliation_wearer",
                "ally",
                new Vector2I(2, 2),
                currentHp: 100
            );
            Attacker = BattleTestFixture.BuildUnit(
                "viper_retaliation_attacker",
                "enemy",
                new Vector2I(3, 2),
                currentHp: 100
            );
            if (includeFullTrait)
            {
                Wearer.ReplaceEffectiveTraitsTyped(
                    TraitTestData.EffectiveTraits(
                        TraitTestData.EffectiveTrait(FullTraitId, FullTraitId, "", "", "")
                    )
                );
            }
            InstallEquipment(Wearer, includeHead);
            InstallProjection(Wearer, includeHead);
            State = BattleTestFixture.BuildFlatState("viper_retaliation", new Vector2I(8, 6));
            State.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = 3 }
                )
            );
            BattleTestFixture.InstallUnits(State, new[] { Wearer }, new[] { Attacker });
            Runtime.SetupStateForTests(State);
        }

        internal void Hit(BattleUnitState receiver)
        {
            using var batch = new BattleEventBatch();
            Service.ResolveRetaliations(
                new BattleEquipmentAbilityAfterHitContext
                {
                    SourceUnit = receiver,
                    TargetUnit = Attacker,
                    BattleState = State,
                    AttackSucceeded = true,
                    DeliveryKind = BattleAttackDeliveryKind.MeleeWeapon,
                    DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
                    Batch = batch,
                },
                new BattleEquipmentAbilityAfterHitResult()
            );
        }

        internal void InstallProjection(BattleUnitState unit, bool includeHead)
        {
            var sources = new List<BattleEquipmentAbilitySourceState>();
            if (includeHead)
            {
                sources.Add(Source(HeadInstanceId, "item.viper.head", HeadBindingId));
            }
            sources.Add(Source(CloakInstanceId, "item.viper.cloak", CloakBindingId));
            unit.ReplaceEquipmentAbilityProjectionTyped(sources, null);
        }

        private static void InstallEquipment(BattleUnitState unit, bool includeHead)
        {
            var equipment = new EquipmentState();
            if (includeHead)
            {
                equipment.SetEquippedEntry(
                    "head",
                    "item.viper.head",
                    new GStringNameArray { "head" },
                    EquipmentInstanceState.CreateInstance("item.viper.head", HeadInstanceId)
                );
            }
            equipment.SetEquippedEntry(
                "cloak",
                "item.viper.cloak",
                new GStringNameArray { "cloak" },
                EquipmentInstanceState.CreateInstance("item.viper.cloak", CloakInstanceId)
            );
            unit.SetEquipmentView(equipment);
        }

        private static BattleEquipmentAbilitySourceState Source(
            StringName instanceId,
            StringName itemId,
            StringName bindingId
        ) => new()
        {
            EffectiveInstanceKey = $"projected:{instanceId}",
            EquipmentDefId = itemId,
            SourceEquipmentInstanceId = instanceId,
            SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
            AbilityIds = new List<StringName> { bindingId },
        };

        private static EquipmentRetaliationDefinition HeadDefinition() => new()
        {
            ReactionId = "viper_head_retaliation",
            ReplacementGroupId = "viper_melee_retaliation",
            Priority = 200,
            RequiresMeleeHit = true,
            Radius = 1,
            TargetTeamFilter = "enemy",
            DamageDiceCount = 2,
            DamageDiceSides = 1,
            DamageTag = "poison",
            UsageKey = "viper_head_retaliation",
            UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay,
            MaxUsesPerPeriod = 1,
            MitigationBypassRequiredTraitId = FullTraitId,
        };

        private static EquipmentRetaliationDefinition CloakDefinition() => new()
        {
            ReactionId = "viper_cloak_retaliation",
            ReplacementGroupId = "viper_melee_retaliation",
            Priority = 100,
            RequiresMeleeHit = true,
            Radius = 1,
            TargetTeamFilter = "enemy",
            DamageDiceCount = 2,
            DamageDiceSides = 1,
            DamageTag = "poison",
            TargetCooldownTu = 60,
            MitigationBypassRequiredTraitId = FullTraitId,
        };

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
