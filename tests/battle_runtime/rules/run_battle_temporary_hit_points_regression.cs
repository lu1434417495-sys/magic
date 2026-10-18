using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_temporary_hit_points_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestSinglePoolReplacementContract();
            TestShieldThenTemporaryHpThenHpOrder();
            TestEquipmentChargeAbsorptionPrecedesTemporaryHp();
            TestPreviewIsDetachedAndReportsTemporaryHpAbsorption();
            TestAbsoluteExpiryAndDeathCleanup();
            TestReadOnlyExpiryQueriesDoNotMutateRawState();
            TestSourceDeathOrUnequipDoesNotClearGrantedPool();
            TestBattleExitClearsGrantedPool();
            TestClonePreservesBattleOnlyPoolAndSourceIdentity();
        }
        catch (Exception ex)
        {
            _test.Fail($"Temporary hit point regression crashed: {ex}");
        }
        RequestTestExit(_test.Finish("Battle temporary hit point regression"));
    }

    private void TestSinglePoolReplacementContract()
    {
        BattleUnitState target = Unit("replacement_target", 20);
        BattleTemporaryHitPointSourceIdentity first = Source("first");
        BattleTemporaryHitPointSourceIdentity second = Source("second");

        _test.True(
            BattleTemporaryHitPointService.Grant(target, 8, 100, first, 10),
            "An empty pool should accept a positive grant with a future expiry."
        );
        _test.False(
            BattleTemporaryHitPointService.CanImprove(target, 7, 200, second, 10),
            "A weaker grant must not replace the pool even when it lasts longer."
        );
        _test.False(
            BattleTemporaryHitPointService.Grant(target, 7, 200, second, 10),
            "Rejected weaker grants must leave amount, expiry, and source unchanged."
        );
        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 10),
            new BattleUnitTemporaryHitPointSnapshot(8, 100, first),
            "A rejected weaker grant must preserve the complete existing pool."
        );

        _test.True(
            BattleTemporaryHitPointService.Grant(target, 8, 150, second, 10),
            "An equal grant should only improve the pool by extending its expiry."
        );
        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 10),
            new BattleUnitTemporaryHitPointSnapshot(8, 150, second),
            "An equal longer grant should atomically refresh expiry and provenance."
        );
        _test.False(
            BattleTemporaryHitPointService.Grant(target, 8, 140, first, 10),
            "An equal grant with an earlier expiry must be ignored."
        );
        _test.True(
            BattleTemporaryHitPointService.Grant(target, 12, 80, first, 10),
            "A stronger grant should replace the pool even when it expires earlier."
        );
        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 10),
            new BattleUnitTemporaryHitPointSnapshot(12, 80, first),
            "A stronger replacement should atomically replace all pool fields."
        );
    }

    private void TestShieldThenTemporaryHpThenHpOrder()
    {
        BattleDamageResolver resolver = new();
        BattleUnitState target = Unit("ordered_target", 20);
        target.ReplaceShieldStateTyped(3, 3, 50, "test_shield", target.unit_id, "shield_skill");
        BattleTemporaryHitPointService.Grant(target, 5, 100, Source("ordered"), 0);

        int hpDamage = resolver.ApplyDirectDamageToTargetTyped(
            target,
            10,
            Unit("ordered_source", 20),
            StateAt(0)
        );

        _test.Eq(hpDamage, 2, "Damage should reach HP only after shield and temporary HP are exhausted.");
        _test.Eq(target.GetCurrentHp(), 18, "Only the remainder after both absorption layers should reduce HP.");
        _test.Eq(target.GetShieldStateTyped().CurrentHp, 0, "The shield layer should drain first.");
        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 0).Remaining,
            0,
            "The temporary HP layer should drain after shield and clear when exhausted."
        );
    }

    private void TestPreviewIsDetachedAndReportsTemporaryHpAbsorption()
    {
        BattleDamageResolver resolver = new();
        BattleUnitState source = Unit("preview_source", 20);
        BattleUnitState target = Unit("preview_target", 20);
        BattleTemporaryHitPointService.Grant(target, 5, 100, Source("preview"), 0);
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "physical_slash",
            power: 8
        );

        BattleDamagePreviewResult preview = resolver.PreviewDamageEffectTyped(
            source,
            target,
            effect,
            DamageResolutionContext.Empty().WithBattleState(StateAt(0)),
            BattleDamagePreviewRollMode.Average,
            BattleDamagePreviewSaveMode.Expected
        );

        _test.Eq(preview.TemporaryHpAbsorbed, 5, "Preview should expose temporary HP absorption separately.");
        _test.True(preview.Applied, "Temporary HP absorption should count as effective damage contact.");
        _test.True(
            preview.DamageResult.TryGetValue("temporary_hp_absorbed", out object projectedAbsorb)
                && Convert.ToInt32(projectedAbsorb) == 5,
            "Preview diagnostic payload should preserve the separate temporary HP absorption field."
        );
        _test.Eq(preview.HpDamage, 3, "Preview HP damage should exclude the temporary HP absorption.");
        _test.Eq(target.GetCurrentHp(), 20, "Preview must not mutate live HP.");
        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 0).Remaining,
            5,
            "Preview must consume only the detached clone's temporary HP pool."
        );
        _test.Eq(
            BattleTemporaryHitPointService.Read(preview.TargetPreviewAfter, 0).Remaining,
            0,
            "Preview-after state should contain the exact drained pool."
        );
    }

    private void TestEquipmentChargeAbsorptionPrecedesTemporaryHp()
    {
        BattleDamageResolver resolver = new();
        var charge = new FullChargeAbsorptionProbe();
        resolver.SetEquipmentAbilityPorts(charge, null);
        BattleUnitState target = Unit("charge_order_target", 20);
        BattleTemporaryHitPointService.Grant(target, 5, 100, Source("charge"), 0);

        int hpDamage = resolver.ApplyDirectDamageToTargetTyped(
            target,
            10,
            Unit("charge_order_source", 20),
            StateAt(0)
        );

        _test.Eq(hpDamage, 0, "Equipment charge absorption should consume the HP-bound packet first.");
        _test.Eq(charge.AbsorbedDamage, 10, "The charge layer should observe the full post-shield damage.");
        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 0).Remaining,
            5,
            "A charge-absorbed packet must not consume the later temporary HP layer."
        );
    }

    private void TestAbsoluteExpiryAndDeathCleanup()
    {
        BattleUnitState expired = Unit("expired_target", 20);
        BattleTemporaryHitPointService.Grant(expired, 6, 100, Source("expiry"), 0);
        int hpDamage = new BattleDamageResolver().ApplyDirectDamageToTargetTyped(
            expired,
            4,
            Unit("expiry_source", 20),
            StateAt(100)
        );
        _test.Eq(hpDamage, 4, "A pool is inactive at its exact absolute expiry TU.");
        _test.Eq(expired.GetCurrentHp(), 16, "Expired temporary HP must not absorb damage.");
        _test.Eq(
            BattleTemporaryHitPointService.Read(expired, 100),
            BattleUnitTemporaryHitPointSnapshot.Empty,
            "Using an expired pool should clear its amount, expiry, and provenance."
        );

        BattleUnitState dead = Unit("death_cleanup_target", 20);
        BattleTemporaryHitPointService.Grant(dead, 6, 100, Source("death"), 0);
        dead.MarkDead();
        _test.Eq(
            dead.GetTemporaryHitPointStateRawTyped(),
            BattleUnitTemporaryHitPointSnapshot.Empty,
            "Death should clear the battle-only temporary HP pool immediately."
        );
    }

    private void TestClonePreservesBattleOnlyPoolAndSourceIdentity()
    {
        BattleUnitState target = Unit("clone_target", 20);
        BattleTemporaryHitPointSourceIdentity source = Source("clone");
        BattleTemporaryHitPointService.Grant(target, 9, 120, source, 0);

        BattleUnitState preview = target.DuplicateForPreview();
        _test.Eq(
            preview.GetTemporaryHitPointStateRawTyped(),
            new BattleUnitTemporaryHitPointSnapshot(9, 120, source),
            "Detached preview clone should preserve the exact pool and provenance."
        );
        BattleTemporaryHitPointService.Absorb(preview, 4, 0);
        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 0).Remaining,
            9,
            "Mutating the detached clone must not mutate the live pool."
        );
    }

    private void TestReadOnlyExpiryQueriesDoNotMutateRawState()
    {
        BattleUnitState target = Unit("readonly_expiry_target", 20);
        BattleTemporaryHitPointSourceIdentity source = Source("readonly_expiry");
        BattleTemporaryHitPointService.Grant(target, 6, 100, source, 0);
        BattleUnitTemporaryHitPointSnapshot raw = new(6, 100, source);

        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 100),
            BattleUnitTemporaryHitPointSnapshot.Empty,
            "A read at expiry should expose an inactive pool."
        );
        _test.Eq(
            target.GetTemporaryHitPointStateRawTyped(),
            raw,
            "Reading an expired pool must not mutate battle state."
        );
        _test.True(
            BattleTemporaryHitPointService.CanImprove(
                target,
                4,
                130,
                Source("replacement"),
                100
            ),
            "An expired pool should be treated as empty by improvement queries."
        );
        _test.Eq(
            target.GetTemporaryHitPointStateRawTyped(),
            raw,
            "CanImprove must remain a read-only query even when the stored pool is expired."
        );
    }

    private void TestSourceDeathOrUnequipDoesNotClearGrantedPool()
    {
        BattleUnitState sourceUnit = Unit("independent_source", 20);
        BattleUnitState target = Unit("independent_target", 20);
        sourceUnit.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "instance:independent",
                    EquipmentDefId = "test_independent_item",
                    SourceEquipmentInstanceId = "source_equipment_instance",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new() { "test_independent_grant" },
                },
            },
            Array.Empty<BattleTemporalProgressModifierState>()
        );
        BattleTemporaryHitPointSourceIdentity source = new(
            sourceUnit.unit_id,
            "source_equipment_instance",
            "source_ability"
        );
        BattleTemporaryHitPointService.Grant(target, 7, 100, source, 0);

        sourceUnit.MarkDead();
        sourceUnit.ReplaceEquipmentAbilityProjectionTyped(
            Array.Empty<BattleEquipmentAbilitySourceState>(),
            Array.Empty<BattleTemporalProgressModifierState>()
        );

        _test.Eq(
            BattleTemporaryHitPointService.Read(target, 0),
            new BattleUnitTemporaryHitPointSnapshot(7, 100, source),
            "The granted pool must outlive source death and unequip because it is target-owned."
        );
    }

    private void TestBattleExitClearsGrantedPool()
    {
        BattleRuntimeModule runtime = new();
        BattleState state = BattleTestFixture.BuildFlatState(
            "temporary_hp_battle_exit",
            new Vector2I(3, 3)
        );
        BattleUnitState target = Unit("battle_exit_target", 20);
        BattleTestFixture.InstallUnits(state, new[] { target }, Array.Empty<BattleUnitState>());
        runtime.setup();
        runtime.SetupStateForTests(state);
        BattleTemporaryHitPointService.Grant(target, 7, 100, Source("battle_exit"), 0);

        runtime.SetupStateForTests(null);

        _test.Eq(
            target.GetTemporaryHitPointStateRawTyped(),
            BattleUnitTemporaryHitPointSnapshot.Empty,
            "Unbinding the battle runtime should clear the battle-only temporary HP pool."
        );
        BattleTestFixture.DisposeBattleFixture(runtime, state);
    }

    private static BattleTemporaryHitPointSourceIdentity Source(string suffix) =>
        new($"unit_{suffix}", $"instance_{suffix}", $"ability_{suffix}");

    private static BattleState StateAt(int currentTu) =>
        new()
        {
            timeline = new BattleTimelineState { current_tu = currentTu },
        };

    private static BattleUnitState Unit(StringName unitId, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, "player", Vector2I.Zero);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
        unit.SetCurrentHp(hp);
        unit.ClearShield();
        return unit;
    }

    private sealed class FullChargeAbsorptionProbe :
        IBattleEquipmentDamageQuery,
        IBattleEquipmentChargeDamagePort
    {
        internal int AbsorbedDamage { get; private set; }

        public bool HasAbsorptionSource(BattleUnitState target) => true;
        public bool HasSequentialDamageSource(BattleUnitState source) => false;
        public bool TryAbsorb(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context,
            StringName damageTag,
            int hpDamage
        )
        {
            AbsorbedDamage = hpDamage;
            return true;
        }

        public void OnPrimaryHpDamage(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context,
            StringName damageTag,
            int hpDamage
        ) { }

        public BattleEquipmentDamagePacket TryDischarge(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context,
            int primaryHpDamage
        ) => null;

        public BattleEquipmentDamagePacket TryMeleeBurst(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context
        ) => null;

        public IReadOnlyList<BattleEquipmentDamagePacket> CollectResonances(
            BattleUnitState source,
            BattleState state,
            IReadOnlySet<StringName> submittedTags
        ) => Array.Empty<BattleEquipmentDamagePacket>();

        public bool IsPacketSourceActive(BattleUnitState source, string sourceKey) => false;

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult>
            CollectBonusDamageDiceOnHit(BattleEquipmentAbilityBonusDamageDiceContext context) =>
                Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>();

        public StringName ResolveDamageRollModeOverride(
            BattleEquipmentAbilityDamageRollModeContext context
        ) => context?.CurrentRollMode ?? "";

        public IReadOnlyList<BattleEquipmentAbilityDamageReductionResult>
            CollectDamageReductions(BattleEquipmentAbilityDamageReductionContext context) =>
                Array.Empty<BattleEquipmentAbilityDamageReductionResult>();

        public IReadOnlyList<BattleEquipmentAbilityMitigationAuraResult>
            CollectMitigationAuras(BattleEquipmentAbilityMitigationAuraContext context) =>
                Array.Empty<BattleEquipmentAbilityMitigationAuraResult>();

        public IReadOnlyList<BattleEquipmentAbilityMitigationTierResult>
            CollectMitigationTiers(BattleEquipmentAbilityMitigationTierContext context) =>
                Array.Empty<BattleEquipmentAbilityMitigationTierResult>();

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult>
            CollectBonusDamageDiceForEffect(BattleEquipmentAbilityDirectDamageContext context) =>
                Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>();
    }
}
