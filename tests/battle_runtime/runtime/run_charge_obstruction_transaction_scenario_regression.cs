using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Formal charge commands through three physical obstruction transactions. Preview and
// execution must agree while execution alone commits movement, damage, costs, and dirty facts.
public partial class run_charge_obstruction_transaction_scenario_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            CheckOpenSidePush();
            CheckForwardPushWhenSidesAreClosed();
            CheckCollisionWhenEveryPushDestinationIsClosed();
        }
        catch (Exception exception)
        {
            _test.Fail($"Charge obstruction transaction: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Charge obstruction transaction scenario regression"));
        }
    }

    private void CheckOpenSidePush()
    {
        using var fixture = new Fixture();
        BattleCommand command = fixture.Command(new(2, 2));
        int apBefore = fixture.Charger.GetCurrentAp();
        int staminaBefore = fixture.Charger.GetCurrentStamina();
        int hpBefore = fixture.Blocker.GetCurrentHp();

        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview.allowed, $"Side-push charge is legal: {string.Join(" | ", preview.LogLinesTyped)}");
            _test.Eq(preview.resolved_anchor_coord, new Vector2I(1, 2),
                "Preview conservatively stops before an occupied destination even when execution can side-push.");
            _test.True(preview.TargetCoordsTyped.Contains(new Vector2I(2, 2)),
                "Preview retains the requested occupied destination as the command target.");
            AssertPreviewDidNotMutate(fixture, apBefore, staminaBefore, hpBefore);
        }
        finally { BattleTestFixture.DisposeBattlePreview(preview); }

        using BattleEventBatch result = fixture.Runtime.IssueCommand(command);
        _test.Eq(fixture.Charger.GetAnchorCoord(), new Vector2I(2, 2),
            "Execution commits the charger into the occupied destination.");
        _test.Eq(fixture.Blocker.GetAnchorCoord(), new Vector2I(2, 1),
            "The deterministic first open side lane receives the blocker.");
        _test.Eq(fixture.Blocker.GetCurrentHp(), hpBefore, "A level side push deals no collision damage.");
        AssertCommittedCost(fixture, apBefore, staminaBefore, "side push");
        AssertDirty(result, fixture.Charger.unit_id, fixture.Blocker.unit_id,
            new[] { new Vector2I(1, 2), new Vector2I(2, 2), new Vector2I(2, 1) }, "side push");
        _test.True(result.LogLinesTyped.Any(line => line.Contains("顶向侧面")),
            "The command result records the side-push outcome.");
    }

    private void CheckForwardPushWhenSidesAreClosed()
    {
        using var fixture = new Fixture();
        fixture.BlockSideLanes();
        BattleCommand command = fixture.Command(new(2, 2));
        int apBefore = fixture.Charger.GetCurrentAp();
        int staminaBefore = fixture.Charger.GetCurrentStamina();
        int hpBefore = fixture.Blocker.GetCurrentHp();

        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview.allowed, $"Forward-push charge is legal: {string.Join(" | ", preview.LogLinesTyped)}");
            _test.Eq(preview.resolved_anchor_coord, new Vector2I(1, 2),
                "Preview conservatively stops before an occupied destination even when execution can push forward.");
            _test.True(preview.TargetCoordsTyped.Contains(new Vector2I(2, 2)),
                "Preview retains the requested occupied destination for forward-push execution.");
            AssertPreviewDidNotMutate(fixture, apBefore, staminaBefore, hpBefore);
        }
        finally { BattleTestFixture.DisposeBattlePreview(preview); }

        using BattleEventBatch result = fixture.Runtime.IssueCommand(command);
        _test.Eq(fixture.Charger.GetAnchorCoord(), new Vector2I(2, 2),
            "The charger advances after the blocker is moved forward.");
        _test.Eq(fixture.Blocker.GetAnchorCoord(), new Vector2I(3, 2),
            "Closed side lanes force the blocker one cell forward.");
        _test.Eq(fixture.Blocker.GetCurrentHp(), hpBefore, "An open level forward cell deals no damage.");
        AssertCommittedCost(fixture, apBefore, staminaBefore, "forward push");
        AssertDirty(result, fixture.Charger.unit_id, fixture.Blocker.unit_id,
            new[] { new Vector2I(1, 2), new Vector2I(2, 2), new Vector2I(3, 2) }, "forward push");
        _test.True(result.LogLinesTyped.Any(line => line.Contains("向前顶开")),
            "The command result records the forward-push fallback.");
    }

    private void CheckCollisionWhenEveryPushDestinationIsClosed()
    {
        using var fixture = new Fixture();
        fixture.BlockSideLanes();
        fixture.RaiseForwardWall();
        BattleCommand command = fixture.Command(new(2, 2));
        int apBefore = fixture.Charger.GetCurrentAp();
        int staminaBefore = fixture.Charger.GetCurrentStamina();
        int hpBefore = fixture.Blocker.GetCurrentHp();

        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview.allowed, $"A physically blocked charge remains a resolvable command: {string.Join(" | ", preview.LogLinesTyped)}");
            _test.Eq(preview.resolved_anchor_coord, new Vector2I(1, 2),
                "Preview conservatively stops before the occupied collision destination.");
            _test.True(preview.TargetCoordsTyped.Contains(new Vector2I(2, 2)),
                "Preview retains the requested occupied destination for collision resolution.");
            AssertPreviewDidNotMutate(fixture, apBefore, staminaBefore, hpBefore);
        }
        finally { BattleTestFixture.DisposeBattlePreview(preview); }

        using BattleEventBatch result = fixture.Runtime.IssueCommand(command);
        _test.Eq(fixture.Charger.GetAnchorCoord(), new Vector2I(1, 2),
            "Collision leaves the charger at its original anchor.");
        _test.Eq(fixture.Blocker.GetAnchorCoord(), new Vector2I(2, 2),
            "Collision leaves the blocker against the raised wall.");
        _test.True(fixture.Blocker.GetCurrentHp() < hpBefore,
            "The immovable blocker receives real environment collision damage.");
        AssertCommittedCost(fixture, apBefore, staminaBefore, "collision");
        _test.True(result.ChangedUnitIdsTyped.Contains(fixture.Blocker.unit_id),
            "Collision damage dirties the blocker in the command result.");
        _test.True(result.ChangedUnitIdsTyped.Contains(fixture.Charger.unit_id),
            "Committed AP, stamina, and cooldown dirty the zero-step charger.");
        _test.True(result.LogLinesTyped.Any(line => line.Contains("撞向高地"))
            && result.LogLinesTyped.Any(line => line.Contains("起步时被拦下")),
            "The result preserves both collision damage and zero-step stop facts.");
    }

    private void AssertPreviewDidNotMutate(Fixture fixture, int ap, int stamina, int blockerHp)
    {
        _test.Eq(fixture.Charger.GetAnchorCoord(), new Vector2I(1, 2),
            "Preview leaves charger placement untouched.");
        _test.Eq(fixture.Blocker.GetAnchorCoord(), new Vector2I(2, 2),
            "Preview leaves blocker placement untouched.");
        _test.Eq(fixture.Charger.GetCurrentAp(), ap, "Preview spends no AP.");
        _test.Eq(fixture.Charger.GetCurrentStamina(), stamina, "Preview spends no stamina.");
        _test.Eq(fixture.Blocker.GetCurrentHp(), blockerHp, "Preview applies no collision damage.");
    }

    private void AssertCommittedCost(Fixture fixture, int ap, int stamina, string phase)
    {
        _test.Eq(fixture.Charger.GetCurrentAp(), ap - 1, $"{phase}: AP is committed exactly once.");
        _test.Eq(fixture.Charger.GetCurrentStamina(), stamina - 50,
            $"{phase}: authored stamina cost is committed exactly once.");
        _test.Eq(fixture.Charger.GetCooldownTyped("charge"), 50,
            $"{phase}: authored cooldown is committed.");
    }

    private void AssertDirty(BattleEventBatch result, StringName chargerId, StringName blockerId,
        IReadOnlyList<Vector2I> coords, string phase)
    {
        _test.True(result.ChangedUnitIdsTyped.Contains(chargerId)
            && result.ChangedUnitIdsTyped.Contains(blockerId),
            $"{phase}: both moved units are dirty.");
        foreach (Vector2I coord in coords)
            _test.True(result.ContainsChangedCoord(coord), $"{phase}: changed coords include {coord}.");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Charger;
        internal readonly BattleUnitState Blocker;
        private readonly SkillDefinition _charge;

        internal Fixture()
        {
            _charge = TestSkillDefinitionProjection.LoadSkillDefinition("charge");
            Runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition>
            {
                [_charge.SkillId] = _charge,
            });
            State = BattleTestFixture.BuildFlatState("charge-obstruction", new(6, 5));
            Charger = Unit("charger", "ally", new(1, 2), "冲锋者");
            Blocker = Unit("blocker", "enemy", new(2, 2), "阻挡者");
            Charger.AddKnownActiveSkill(_charge.SkillId);
            Charger.SetKnownSkillLevelTyped(_charge.SkillId, 1);
            Charger.SetCurrentAp(3);
            Charger.SetCurrentStamina(100);
            Charger.SetCurrentMovePoints(12);
            BattleTestFixture.InstallUnits(State, new[] { Charger }, new[] { Blocker });
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = Charger.unit_id;
            State.timeline.frozen = false;
            Runtime.SetupStateForTests(State);
        }

        internal BattleCommand Command(Vector2I targetCoord)
        {
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = Charger.unit_id,
                skill_id = _charge.SkillId,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(_charge.SkillId),
                skill_variant_id = "charge_line",
                target_coord = targetCoord,
            };
            command.AddTargetCoord(targetCoord);
            return command;
        }

        internal void BlockSideLanes()
        {
            foreach (Vector2I coord in new[] { new Vector2I(2, 1), new Vector2I(2, 3) })
                State.GetCell(coord).SetPassable(false);
            State.RebuildCellColumns();
            State.MarkRuntimeEdgesDirty();
        }

        internal void RaiseForwardWall()
        {
            State.GetCell(new Vector2I(3, 2)).SetBaseHeight(8);
            State.RebuildCellColumns();
            State.MarkRuntimeEdgesDirty();
        }

        private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord, string name)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
            unit.display_name = name;
            unit.ControlModeKind = BattleUnitControlMode.Manual;
            unit.attribute_snapshot.SetValue("stamina_max", 100);
            unit.attribute_snapshot.SetValue("armor_class", 10);
            unit.SetUnarmedWeaponProjectionTyped();
            return unit;
        }

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
