using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_aura_rescue_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try { TestRescueImmediatelyEntersPreviouslyScannedAura(); }
        catch (Exception ex) { _test.Fail($"Aura rescue regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Equipment aura rescue regression"));
    }

    private void TestRescueImmediatelyEntersPreviouslyScannedAura()
    {
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            ["aura_a"] = Aura("aura_a", 1),
            ["aura_b"] = Aura("aura_b", 6),
            ["rescue"] = new()
            {
                BindingId = "rescue",
                FatalIntercepts = new[] { new EquipmentFatalInterceptDefinition
                {
                    InterceptId = "recover", ResolutionOrder = 100, ProtectionPriority = 100,
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                    MaxAttemptsPerPeriod = 1, ConsumeOnAttempt = true,
                    RecoveryKind = EquipmentFatalInterceptRecoveryKind.HpDice,
                    RecoveryDice = new DiceExpressionDefinition { FlatBonus = 20 },
                } },
                Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { new EquipmentRescueRelocationDefinition
                {
                    RelocationId = "escape", DamageTag = "fire", Radius = 1,
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                    MaxUsesPerPeriod = 1, UsageKey = "escape",
                } }),
            },
        };
        var runtime = new BattleRuntimeModule();
        var state = BattleTestFixture.BuildFlatState("aura_rescue", new(5, 5));
        try
        {
            runtime.setup(equipment_ability_bindings: bindings);
            // A is visited before B. The deterministic rescue landing (north) enters A,
            // while the initial position is outside A and inside B.
            var a = Unit("a_source", "ally", new(2, 0), "aura_a");
            var b = Unit("b_source", "ally", new(3, 2), "aura_b");
            var target = Unit("target", "enemy", new(2, 2), "rescue");
            target.SetCurrentHp(5);
            BattleTestFixture.InstallUnits(state, new[] { a, b }, new[] { target });
            runtime.SetupStateForTests(state);
            var batch = new BattleEventBatch();
            using var boundary = runtime.BeginReactionBoundary(batch);
            runtime.ProcessTimedEquipmentEffects(batch);
            _test.Eq(target.GetAnchorCoord(), new Vector2I(2, 1), "Fatal aura damage uses the real safe rescue relocation.");
            _test.Eq(target.GetCurrentHp(), 19, "Previously scanned A hits immediately after B rescues target to 20 HP.");
            _test.True(target.IsAlive(), "Rescue survivor remains alive after the newly entered aura.");
            _test.Eq(a.EquipmentTemporalState.Auras.Values.Single().NextTargetTu[target.unit_id.ToString()], 120,
                "A claims exactly one pulse at the current root boundary.");
            _test.Eq(b.EquipmentTemporalState.Auras.Values.Single().NextTargetTu[target.unit_id.ToString()], 120,
                "B claims its pulse before rescue can reenter aura processing.");
            runtime.ProcessTimedEquipmentEffects(batch);
            _test.Eq(target.GetCurrentHp(), 19, "Repeated processing at the same TU does not repeat either aura.");
            boundary.Complete();
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private static EquipmentAbilityBindingDefinition Aura(StringName id, int damage) => new()
    {
        BindingId = id,
        Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { new EquipmentTemporalProfileDefinition
        {
            ProfileId = "pulse", DamageAuraRadius = 1, DamageAuraDiceCount = damage,
            DamageAuraDiceSides = 1, DamageAuraTag = "fire", DamageAuraIntervalTu = 120,
        } }),
    };

    private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord, StringName binding)
    {
        var unit = new BattleUnitState { unit_id = id, display_name = id.ToString(), faction_id = faction };
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCombatResources(100, 0, 0, 0, 2, 2);
        unit.SetAnchorCoord(coord);
        unit.SetEquipmentView(new());
        unit.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = "instance:" + id, EquipmentDefId = "test_aura_item",
            SourceEquipmentInstanceId = id.ToString(), SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
            AbilityIds = new() { binding },
        } }, Array.Empty<BattleTemporalProgressModifierState>());
        return unit;
    }
}
