using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_highland_eagle_opening_precision_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            { ["precision"] = new EquipmentAbilityBindingDefinition { BindingId = "precision" } };
            runtime = new BattleRuntimeModule(); runtime.setup(equipment_ability_bindings: bindings);
            state = BattleTestFixture.BuildFlatState("eagle_precision", new(8, 5));
            var source = BattleTestFixture.BuildUnit("archer", "player", new(1, 1), currentHp: 100);
            var target = BattleTestFixture.BuildUnit("target", "enemy", new(3, 1), currentHp: 100);
            source.ApplyWeaponProjectionTyped(new WeaponProjection { weapon_profile_kind = "natural",
                weapon_profile_type_id = "test_ranged", weapon_range_type = "ranged", weapon_family = "bow",
                weapon_current_grip = "one_handed", weapon_attack_range = 8,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_physical_damage_tag = "physical_pierce" });
            source.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            { EffectiveInstanceKey = "precision:source", SourceEquipmentInstanceId = "", EquipmentDefId = "test_npc_equipment",
                SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment, AbilityIds = new() { "precision" } } }, null);
            BattleTestFixture.InstallUnits(state, new[] { source }, new[] { target });
            runtime.SetupStateForTests(state);
            source.EquipmentDefenseState.ActivationAccepted();
            Prepare(source);
            var service = runtime.GetEquipmentAbilityRuntimeService();
            using var hit = new BattleHitResolver();
            using var grid = new BattleGridService();
            var policy = new BattleAttackCheckPolicyService(); policy.Setup(hit, service.AttackCheckQuery, grid);
            var action = new BattleAttackActionContext(new(1), 1, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.RangedWeapon);
            var effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_pierce", power: 1);
            var skill = TestSkillDefinitionProjection.BuildSkill("precision_test", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("precision_test", effects: new[] { effect }, attackResolutionMode: "fate_attack"));
            var context = Context(source, target);
            _test.Eq(policy.BuildModifierBundle(context).TotalBonus, 2, "NPC typed source receives precision bonus");
            _test.Eq(policy.BuildModifierBundle(context).TotalBonus, 2, "repeated live queries do not consume preparation");
            context.has_repeat_stage_spec = true;
            context.repeat_stage_spec = BattleRepeatAttackStageSpec.FromRepeatAttackEffect(null, 1, 3, 1);
            _test.Eq(policy.BuildModifierBundle(context).TotalBonus, 0, "second independent repeat stage cannot receive precision");
            context.has_repeat_stage_spec = false;
            context.force_hit_no_crit = true;
            _test.Eq(policy.BuildModifierBundle(context).TotalBonus, 0, "forced success without a roll receives no attack modifier");
            var detached = source.DuplicateForPreview();
            detached.EquipmentRangedCommandState = new BattleEquipmentRangedCommandState { PreviewOnly = true, Qualified = true };
            var detachedContext = Context(detached, target);
            var firstPreview = policy.BuildAttackPreview(detachedContext);
            _test.True(firstPreview.AttackRollModifierBreakdownTyped.Any(x => x.source_id == "precision_preparation"), "first detached preview includes precision");
            var laterPreview = policy.BuildAttackPreview(Context(detached, target));
            _test.False(laterPreview.AttackRollModifierBreakdownTyped.Any(x => x.source_id == "precision_preparation"), "later detached target/check has no second precision bonus");
            _test.Eq(source.EquipmentTemporalState.CommandSupportPreparations.Count, 1, "detached preview cannot consume the live preparation");
            _test.True(BattleEquipmentCommandSupportRules.ConsumePrecisionOnAttackCheck(state, source, target,
                action, BattleAttackDeliveryKind.RangedWeapon), "submitted first check consumes preparation independently of hit result");
            _test.Eq(policy.BuildModifierBundle(Context(source, target)).TotalBonus, 0, "subsequent check receives no bonus");
            Prepare(source);
            _test.True(BattleEquipmentCommandSupportRules.ClearPrecisionOnCommandCompleted(state, source), "a ranged command completing without a check still clears preparation");
            Prepare(source);
            state.timeline.current_tu = 120;
            _test.Eq(policy.BuildModifierBundle(Context(source, target)).TotalBonus, 0, "expiry at exact TU is exclusive");
            BattleEquipmentCommandSupportRules.Reconcile(state);
            _test.Eq(source.EquipmentTemporalState.CommandSupportPreparations.Count, 0, "expired preparation is cleaned");
            state.timeline.current_tu = 0;
            Prepare(source);
            source.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
            _test.Eq(policy.BuildModifierBundle(Context(source, target)).TotalBonus, 0, "source removal immediately disables bonus");
            BattleEquipmentCommandSupportRules.Reconcile(state);
            _test.Eq(source.EquipmentTemporalState.CommandSupportPreparations.Count, 0, "source removal cleans preparation without restoring usage");
            policy.Dispose();
            var errors = new List<string>();
            EquipmentCommandSupportValidator.Validate(new PrepareCommandSupportActionPayloadImportModel
                { preparation_kind = "precision", duration_tu = 120, replacement_group_id = "test", attack_roll_bonus = 2 }, "test", errors);
            _test.Eq(errors.Count, 0, "precision content payload validates");
            EquipmentCommandSupportValidator.Validate(new PrepareCommandSupportActionPayloadImportModel
                { preparation_kind = "guard", duration_tu = 120, replacement_group_id = "test", attack_roll_bonus = 2 }, "test", errors);
            _test.True(errors.Any(e => e.Contains("EQA_COMMAND_SUPPORT_INVALID")), "existing guard payload cannot carry precision-only bonus");

            BattleAttackCheckPolicyContext Context(BattleUnitState actor, BattleUnitState defender) => new()
            { battle_state = state, attacker = actor, target = defender, skill_definition = skill,
                attack_action = action, delivery_kind = BattleAttackDeliveryKind.RangedWeapon };
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
        RequestTestExit(_test.Finish("Highland eagle opening precision regression"));
    }

    private static void Prepare(BattleUnitState source) => source.EquipmentTemporalState.CommandSupportPreparations["precision"] =
        new(EquipmentCommandSupportKind.Precision, source.unit_id, source.unit_id, "precision:source", "", "",
            "precision", "prepare", "precision", 120, 2);
}
