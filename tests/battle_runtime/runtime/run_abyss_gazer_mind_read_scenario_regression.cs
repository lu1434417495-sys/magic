using System;
using System.Linq;
using Godot;

public partial class run_abyss_gazer_mind_read_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName TouchSkillId = "equipment_abyss_gazer_abyssal_touch";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            VerifyMindReadCommandAndDailyUsage();
        }
        catch (Exception exception)
        {
            _test.Fail($"Mind read scenario: {exception}");
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
            RequestTestExit(_test.Finish("Abyss Gazer mind read scenario regression"));
        }
    }

    private void VerifyMindReadCommandAndDailyUsage()
    {
        using var fixture = new AbyssGazerCommandFixture();
        BattleUnitState reader = fixture.Wearer;
        BattleUnitState target = fixture.Enemy;
        reader.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 4);
        reader.SetCurrentAp(4);
        reader.SetActionThresholdTyped(20);
        target.SetActionThresholdTyped(300);
        fixture.SecondEnemy.SetActionThresholdTyped(300);
        var move = new BattleCommand
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = reader.unit_id,
            target_coord = new Vector2I(4, 3),
        };
        try
        {
            using BattleEventBatch movement = fixture.Runtime.IssueCommand(move);
            _test.Eq(reader.GetAnchorCoord(), move.target_coord, "A player move brings the gloves into touch range.");
            _test.True(movement.ChangedUnitIdsTyped.Contains(reader.unit_id), "The movement updates the active reader.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(move);
        }

        BattleCommand touch = fixture.UnitCommand(TouchSkillId, target);
        AssertPreview(fixture, touch, allowed: false);
        using (BattleEventBatch rejected = fixture.Runtime.IssueCommand(touch))
        {
            _test.True(rejected.LogLinesTyped.Any(line => line.Contains("已授权信息", StringComparison.Ordinal)),
                "A reachable target with no authored information explains why the command was rejected.");
            _test.Eq(reader.GetCurrentAp(), 4, "Rejecting a target without facts preserves AP.");
            _test.Eq(GloveUses(reader), 0, "Rejecting a target without facts preserves daily uses.");
        }

        const string emotion = "警觉";
        const string intent = "守住石桥";
        const string memory = "见过红色信标";
        target.MindReadFacts = new AuthoredMindReadFactsDefinition(emotion, intent, new[] { memory });
        AssertPreview(fixture, touch, allowed: true, memory);
        _test.Eq(reader.GetCurrentAp(), 4, "A valid preview preserves live AP.");
        _test.Eq(GloveUses(reader), 0, "A valid preview preserves persistent item uses.");

        // These seeds give the first save a roll of 2 and 20, respectively.
        foreach ((long seed, bool saved, int use) in new[] { (15L, false, 1), (17L, true, 2), (15L, false, 3) })
        {
            AssertPreview(fixture, touch, allowed: true, memory);
            TrueRandomSeedService.ConfigureDeterministicForTests(seed);
            using BattleEventBatch committed = fixture.Runtime.IssueCommand(touch);
            string log = string.Join(" | ", committed.LogLinesTyped);
            _test.Eq(log.Contains($"{emotion}；{intent}；{memory}", StringComparison.Ordinal), !saved,
                $"Only a failed Will save releases the three authored fields: {log}");
            _test.Eq(log.Contains("目标抵抗了读心", StringComparison.Ordinal), saved,
                $"A successful Will save publishes only the resistance result: {log}");
            _test.Eq(reader.GetCurrentAp(), 3, "A committed read pays 1 AP even if resisted.");
            _test.Eq(GloveUses(reader), use, "Each committed read writes exactly one use to the gloves.");
            _test.Eq(target.GetCurrentHp(), 300, "Reading is an information action and does no damage.");
            AssertPreview(fixture, touch, allowed: false, memory);
            AdvanceToReaderNextTurn(fixture);
        }

        AssertPreview(fixture, touch, allowed: false, memory);
        using BattleEventBatch exhausted = fixture.Runtime.IssueCommand(touch);
        _test.False(exhausted.LogLinesTyped.Any(line => line.Contains(memory, StringComparison.Ordinal)),
            "An exhausted glove never discloses target information.");
        _test.Eq(reader.GetCurrentAp(), 4, "An exhausted grant is rejected on a fresh activation with full AP.");
        _test.Eq(GloveUses(reader), 3, "An exhausted grant cannot add a fourth persistent use.");
    }

    private void AdvanceToReaderNextTurn(AbyssGazerCommandFixture fixture)
    {
        var command = new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = fixture.Wearer.unit_id };
        try
        {
            using (BattleEventBatch waiting = fixture.Runtime.IssueCommand(command))
                _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "End the activation through the facing prompt.");

            command.CommandKind = BattleCommandKind.ConfirmFacing;
            command.Facing = BattleFacing.East;
            using (BattleEventBatch ended = fixture.Runtime.IssueCommand(command))
                _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, "Facing confirmation resumes the timeline.");

            using BattleEventBatch advanced = fixture.Runtime.advance(4);
            _test.Eq(fixture.State.active_unit_id, fixture.Wearer.unit_id, "The fast reader receives a new activation.");
            _test.Eq(fixture.Wearer.GetCurrentAp(), 4, "A new activation replenishes AP.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void AssertPreview(AbyssGazerCommandFixture fixture, BattleCommand command, bool allowed,
        string privateMemory = "")
    {
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.Eq(preview.allowed, allowed, string.Join(" | ", preview.LogLinesTyped));
            if (privateMemory.Length > 0)
                _test.False(preview.LogLinesTyped.Any(line => line.Contains(privateMemory, StringComparison.Ordinal)),
                    "Canonical preview never reveals an authored memory.");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
    }

    private static int GloveUses(BattleUnitState wearer) => wearer.GetEquipmentView().GetEquippedInstance("hands")
        .ability_usage_periods.Sum(usage => usage.UsedCount);
}
