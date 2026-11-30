using System;
using System.Collections.Generic;
using Godot;

public partial class run_charge_side_push_fall_regression : LifecycleTestSceneTree
{
    private static readonly Vector2I Start = new(1, 2);
    private static readonly Vector2I Blocked = new(2, 2);
    private static readonly Vector2I Drop = new(2, 3);
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            CheckFall("unshielded blocker", hp: 100, shield: 0, reduction: 0, expectedHp: 90, expectedShield: 0);
            CheckFall("persistent shield", hp: 100, shield: 20, reduction: 0, expectedHp: 100, expectedShield: 10);
            CheckFall("broken shield", hp: 100, shield: 4, reduction: 0, expectedHp: 94, expectedShield: 0);
            CheckFall("fall protection", hp: 100, shield: 0, reduction: 2, expectedHp: 100, expectedShield: 0);
            CheckFall("fatal fall", hp: 5, shield: 0, reduction: 0, expectedHp: 0, expectedShield: 0);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected charge side-push failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Charge side-push fall regression"));
        }
    }

    private void CheckFall(string scenario, int hp, int shield, int reduction, int expectedHp, int expectedShield)
    {
        SkillDefinition charge = TestSkillDefinitionProjection.LoadSkillDefinition("charge");
        var charger = BattleTestFixture.BuildUnit("charger", "ally", Start, currentAp: 3, currentHp: 100);
        charger.ControlModeKind = BattleUnitControlMode.Manual;
        charger.SetUnarmedWeaponProjectionTyped();
        charger.attribute_snapshot.SetValue("stamina_max", 100);
        charger.AddKnownActiveSkill(charge.SkillId);
        charger.SetKnownSkillLevelTyped(charge.SkillId, 1);
        charger.SetCurrentStamina(100);
        var blocker = BattleTestFixture.BuildUnit("blocker", "enemy", Blocked, currentHp: 100);
        blocker.SetCurrentHp(hp);
        if (shield > 0)
            blocker.ReplaceShieldStateTyped(shield, shield, 100, "physical", "blocker", "shield_spell");
        if (reduction > 0)
            blocker.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = BattleInnateTraitRules.FallDamageLayerStatusId,
                stacks = 1,
                power = reduction,
            });

        BattleState state = BattleTestFixture.BuildFlatState("charge-side-push-fall", new Vector2I(6, 5));
        var dropCell = state.GetCell(Drop);
        dropCell.SetBaseHeight(state.GetCell(Blocked).base_height - 2);
        state.RebuildCellColumns();
        state.MarkRuntimeEdgesDirty();
        var enemyOnlooker = BattleTestFixture.BuildUnit("onlooker", "enemy", new Vector2I(5, 4));
        BattleTestFixture.InstallUnits(state, new[] { charger }, new[] { blocker, enemyOnlooker });

        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [charge.SkillId] = charge });
            runtime.SetupStateForTests(state);
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = charger.unit_id,
                skill_id = charge.SkillId,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(charge.SkillId),
                skill_variant_id = "charge_line",
                target_coord = Blocked,
            };
            command.AddTargetCoord(Blocked);

            var preview = runtime.PreviewCommand(command);
            try
            {
                _test.True(preview.allowed, $"{scenario}: the charge can resolve against the occupied cell.");
                _test.Eq(blocker.GetCurrentHp(), hp, $"{scenario}: the preview cannot apply falling damage.");
                _test.Eq(blocker.GetAnchorCoord(), Blocked, $"{scenario}: the preview cannot displace the blocker.");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
            }

            using var batch = runtime.IssueCommand(command);
            _test.Eq(charger.GetAnchorCoord(), Blocked, $"{scenario}: charger advances into the vacated cell.");
            _test.Eq(blocker.GetAnchorCoord(), Drop, $"{scenario}: the lower side takes priority over the level side.");
            _test.Eq(blocker.GetCurrentHp(), expectedHp, $"{scenario}: fall damage changes HP once.");
            _test.Eq(blocker.GetShieldStateTyped().CurrentHp, expectedShield, $"{scenario}: fall reduces only the applicable shield.");
            _test.True(batch.ContainsChangedCoord(Drop), $"{scenario}: event batch marks the destination for presentation.");
            _test.Eq(blocker.IsAlive(), expectedHp > 0, $"{scenario}: a fatal landing ends the blocker's participation.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleFixture(runtime, state);
        }
    }
}
