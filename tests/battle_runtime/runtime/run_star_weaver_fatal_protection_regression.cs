using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_star_weaver_fatal_protection_regression : LifecycleTestSceneTree
{
    private static readonly StringName BindingId =
        "binding.gear_set.star_weaver_11.10.fate_veil";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionRecoveryTemporaryHpAndDailyUsage();
            TestMinimumRecovery();
            TestDetachedPreview();
            TestEarlierProtectionDoesNotConsumeFateVeil();
            TestUnblockableExecuteDoesNotConsumeOrGrant();
            TestLargerTemporaryHpPoolIsNotDowngraded();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        RequestTestExit(_test.Finish("Star Weaver fatal protection regression"));
    }

    private void TestProductionRecoveryTemporaryHpAndDailyUsage()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100);
        BattleFatalInterceptResult first = fixture.Resolve(worldStep: 12);
        _test.True(first.Intercepted, "Production full-set fatal protection intercepts once.");
        _test.Eq(fixture.Target.GetCurrentHp(), 35,
            "Fate Veil restores thirty-five percent of 100 maximum HP.");
        BattleUnitTemporaryHitPointSnapshot temporary =
            BattleTemporaryHitPointService.Read(fixture.Target, 0);
        _test.Eq(temporary.Remaining, 40,
            "A successful Fate Veil intercept grants forty temporary HP.");
        _test.Eq(temporary.ExpiresTu, 360,
            "Fatal temporary HP expires after exactly 360 TU.");

        fixture.Target.SetCurrentHp(5);
        BattleFatalInterceptResult sameDay = fixture.Resolve(worldStep: 12);
        _test.False(sameDay.Intercepted,
            "The production fatal protection is unavailable a second time that world day.");
        _test.Eq(fixture.Target.GetCurrentHp(), 5,
            "An exhausted fatal protection does not recover HP.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining, 40,
            "An exhausted attempt does not create or replace another temporary HP grant.");
    }

    private void TestMinimumRecovery()
    {
        using Fixture fixture = Fixture.Create(maxHp: 60);
        BattleFatalInterceptResult result = fixture.Resolve(worldStep: 20);
        _test.True(result.Intercepted, "Fate Veil intercepts at the minimum-recovery boundary.");
        _test.Eq(fixture.Target.GetCurrentHp(), 30,
            "Thirty-five percent below thirty uses the approved minimum of thirty HP.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining, 40,
            "Minimum recovery still grants the same forty temporary HP.");
    }

    private void TestDetachedPreview()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100);
        BattleFatalInterceptPreviewResult preview = fixture.Service.PreviewFatalIntercept(
            fixture.Context(worldStep: 30, detached: true)
        );
        _test.True(preview.GuaranteedIntercept,
            "Unused production Fate Veil is guaranteed in fatal preview.");
        _test.Eq(preview.ExpectedRecoveryHp, 35,
            "Fatal preview reports the same thirty-five HP recovery.");
        BattleEquipmentAbilityActionPreviewResult action = preview.SuccessActionPreviews.Single(
            value => value.ActionId == "star_weaver_11_fatal_protection"
        );
        BattleTemporaryHitPointGrantPreviewResult grant =
            action.TemporaryHitPointGrants.Single();
        _test.True(action.Guaranteed && action.Applied,
            "Typed preview reports a guaranteed applicable temporary HP grant.");
        _test.Eq(grant.GrantedAmount, 40, "Typed preview reports forty temporary HP.");
        _test.Eq(grant.ResultingAmount, 40, "Typed preview reports the resulting pool.");
        _test.Eq(grant.ExpiresTu, 360, "Typed preview reports the exact expiry TU.");
        BattleFatalInterceptPreviewBranch branch = preview.ContinuationBranches.Single(
            value => value.Intercepted
        );
        _test.Eq(branch.TargetUnit.GetCurrentHp(), 35,
            "Detached success branch applies the same recovery.");
        _test.Eq(BattleTemporaryHitPointService.Read(branch.TargetUnit, 0).Remaining, 40,
            "Detached success branch applies the same temporary HP.");
        _test.Eq(fixture.Target.GetCurrentHp(), 5,
            "Fatal preview leaves canonical HP unchanged.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining, 0,
            "Fatal preview leaves canonical temporary HP unchanged.");

        BattleFatalInterceptResult committed = fixture.Resolve(worldStep: 30);
        _test.True(committed.Intercepted,
            "Preview does not consume the persistent daily attempt.");
    }

    private void TestEarlierProtectionDoesNotConsumeFateVeil()
    {
        EquipmentAbilityBindingDefinition earlier = TestBinding(
            "binding.test.star_weaver.earlier",
            "earlier_guard",
            resolutionOrder: 100,
            protectionPriority: 200,
            recoveryBasisPoints: 1000
        );
        using Fixture fixture = Fixture.Create(maxHp: 100, earlier);
        BattleFatalInterceptResult first = fixture.Resolve(worldStep: 42);
        _test.Eq(first.WinningBindingId, earlier.BindingId,
            "Earlier successful protection wins before Fate Veil.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining, 0,
            "A protection that wins earlier does not grant Fate Veil temporary HP.");

        fixture.Target.SetCurrentHp(5);
        BattleFatalInterceptResult second = fixture.Resolve(worldStep: 42);
        _test.Eq(second.WinningBindingId, BindingId,
            "Fate Veil remains available after an earlier protection handled the first event.");
        _test.Eq(fixture.Target.GetCurrentHp(), 35,
            "The preserved Fate Veil daily use still restores thirty-five percent.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining, 40,
            "The preserved Fate Veil use grants temporary HP only when it later wins.");
    }

    private void TestUnblockableExecuteDoesNotConsumeOrGrant()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100);
        BattleFatalInterceptResult execute = fixture.Service.ResolveFatalIntercept(
            fixture.Context(
                worldStep: 55,
                deathContext: BattleDeathResolutionRules.PowerWordKillExecuteContext()
            )
        );
        _test.False(execute.Intercepted,
            "Normal-priority Fate Veil cannot block an unblockable execute.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining, 0,
            "Blocked execute protection grants no temporary HP.");

        BattleFatalInterceptResult normal = fixture.Resolve(worldStep: 55);
        _test.True(normal.Intercepted,
            "Blocked execute protection does not consume the daily Fate Veil use.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining, 40,
            "The later valid fatal event receives the temporary HP grant.");
    }

    private void TestLargerTemporaryHpPoolIsNotDowngraded()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100);
        BattleTemporaryHitPointService.Grant(
            fixture.Target,
            60,
            1000,
            new BattleTemporaryHitPointSourceIdentity(
                fixture.Target.unit_id,
                "external_source",
                "external_temporary_hp"
            ),
            0
        );
        BattleFatalInterceptResult result = fixture.Resolve(worldStep: 70);
        _test.True(result.Intercepted,
            "Fate Veil still performs HP recovery when a larger temporary pool exists.");
        BattleUnitTemporaryHitPointSnapshot temporary =
            BattleTemporaryHitPointService.Read(fixture.Target, 0);
        _test.Eq(temporary.Remaining, 60,
            "Forty Fate Veil temporary HP does not replace a larger remaining pool.");
        _test.Eq(temporary.ExpiresTu, 1000,
            "Rejected lower temporary HP does not shorten the existing expiry.");
    }

    private static EquipmentAbilityBindingDefinition TestBinding(
        StringName bindingId,
        StringName interceptId,
        int resolutionOrder,
        int protectionPriority,
        int recoveryBasisPoints
    ) => new()
    {
        BindingId = bindingId,
        TraitId = $"trait.{bindingId}",
        FatalIntercepts = new[]
        {
            new EquipmentFatalInterceptDefinition
            {
                InterceptId = interceptId,
                ResolutionOrder = resolutionOrder,
                ProtectionPriority = protectionPriority,
                UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay,
                MaxAttemptsPerPeriod = 1,
                ConsumeOnAttempt = false,
                RecoveryKind = EquipmentFatalInterceptRecoveryKind.MaxHpPercent,
                RecoveryPercentBasisPoints = recoveryBasisPoints,
            },
        },
    };

    private sealed class Fixture : IDisposable
    {
        private const string AnchorItemId = "acc_star_weaver_11_trinket";
        private const string AnchorInstanceId = "star_weaver_anchor_instance";

        private Fixture(
            BattleRuntimeModule runtime,
            BattleEquipmentAbilityRuntimeService service,
            BattleUnitState source,
            BattleUnitState target,
            BattleState state
        )
        {
            Runtime = runtime;
            Service = service;
            Source = source;
            Target = target;
            State = state;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleEquipmentAbilityRuntimeService Service { get; }
        internal BattleUnitState Source { get; }
        internal BattleUnitState Target { get; }
        internal BattleState State { get; }

        internal static Fixture Create(
            int maxHp,
            params EquipmentAbilityBindingDefinition[] additionalBindings
        )
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            EquipmentAbilityBindingDefinition production =
                content.EquipmentAbilityBindings[BindingId];
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [production.BindingId] = production,
            };
            foreach (EquipmentAbilityBindingDefinition binding in
                additionalBindings ?? Array.Empty<EquipmentAbilityBindingDefinition>())
                bindings[binding.BindingId] = binding;

            var runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: bindings);
            BattleUnitState source = Unit("star_weaver_fatal_source", "enemy", 100, 100);
            BattleUnitState target = Unit("star_weaver_fatal_target", "player", 5, maxHp);
            var equipment = new EquipmentState();
            equipment.SetEquippedEntry(
                "special_trinket",
                AnchorItemId,
                new[] { new StringName("special_trinket") },
                EquipmentInstanceState.CreateInstance(AnchorItemId, AnchorInstanceId)
            );
            target.SetEquipmentView(equipment);
            target.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = "gear_set:star_weaver_11_set:fate_veil",
                        EquipmentDefId = AnchorItemId,
                        SourceEquipmentInstanceId = AnchorInstanceId,
                        GearSetId = "star_weaver_11_set",
                        SourceKind =
                            EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold,
                        AbilityIds = bindings.Keys.ToList(),
                    },
                },
                temporalProgressModifiers: null
            );
            return new Fixture(
                runtime,
                runtime.GetEquipmentAbilityRuntimeService(),
                source,
                target,
                new BattleState { battle_id = "star_weaver_fatal_state" }
            );
        }

        internal BattleFatalInterceptResult Resolve(int worldStep) =>
            Service.ResolveFatalIntercept(Context(worldStep));

        internal BattleFatalInterceptContext Context(
            int worldStep,
            bool detached = false,
            DeathResolutionContext? deathContext = null
        ) => new()
        {
            SourceUnit = Source,
            TargetUnit = Target,
            BattleState = State,
            DeathContext = deathContext
                ?? BattleDeathResolutionRules.NormalFatalContext(),
            HpBefore = Target.GetCurrentHp(),
            HpDamage = Target.GetCurrentHp() + 1,
            ProjectedHp = -1,
            WorldStep = worldStep,
            IsDetachedPreview = detached,
        };

        public void Dispose()
        {
            Runtime?.dispose();
            BattleTestFixture.DisposeBattleUnit(Source);
            BattleTestFixture.DisposeBattleUnit(Target);
        }

        private static BattleUnitState Unit(
            StringName id,
            StringName faction,
            int hp,
            int maxHp
        )
        {
            BattleUnitState unit = new BattleUnitState
            {
                unit_id = id,
                display_name = id.ToString(),
                faction_id = faction,
            }.WithCombatResourcesForTest(hp: hp, isAlive: true);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
            return unit;
        }
    }
}
