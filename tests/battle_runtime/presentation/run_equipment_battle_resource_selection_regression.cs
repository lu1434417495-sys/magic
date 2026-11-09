using System;
using Godot;

public partial class run_equipment_battle_resource_selection_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            OldDisplayedCostRejectsRebuiltClick();
            ReselectingSameEntryDiscardsOldQuote();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Equipment battle-resource selection quote regression")); }
    }
    private void OldDisplayedCostRejectsRebuiltClick()
    {
        using var fixture = PreparedForm();
        var port = new RustedGearSelectionPort(fixture);
        using var selection = new GameRuntimeBattleSelection(); selection.Setup(port);
        _test.True(port.Select(selection, "pressure_guard").Ok, "The production guard slot can be selected during overdrive.");
        BattlePreview displayed = selection.PreviewSelectedBattleSkillAtCoord(fixture.Ally.GetAnchorCoord());
        _test.True(displayed.allowed, "The displayed one-pressure ally guard is a legal canonical preview.");
        _test.Eq(fixture.Entry("pressure_guard").BattleResourceAction.EffectiveCost, 1, "Displayed guard price is discounted.");
        fixture.Advance(240);
        int ap = fixture.Source.GetCurrentAp();
        _test.Eq(fixture.Entry("pressure_guard").BattleResourceAction.EffectiveCost, 2, "Expiry changes the live guard price to two pressure.");
        selection.AttemptBattleMoveTo(fixture.Ally.GetAnchorCoord());
        _test.Eq(port.IssuedCommands, 1, "The real selection path submits its rebuilt click command.");
        _test.Eq(fixture.Source.GetCurrentAp(), ap, "The final transaction rejects the old displayed quote before charging AP.");
        _test.Eq(fixture.Entry("pressure_guard").BattleResourceAction.Amount, 2, "Rejecting the stale quote does not pay pressure.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Ally, 240).Remaining, 0, "The stale quote grants no ally protection.");
        BattlePreview renewed = selection.PreviewSelectedBattleSkillAtCoord(fixture.Ally.GetAnchorCoord());
        _test.True(renewed.allowed, "A newly displayed canonical quote reflects the current ordinary cost.");
        selection.AttemptBattleMoveTo(fixture.Ally.GetAnchorCoord());
        _test.Eq(fixture.Source.GetCurrentAp(), ap - 1, "Confirming the fresh quote pays exactly one AP.");
        _test.Eq(fixture.Entry("pressure_guard").BattleResourceAction.Amount, 0, "The fresh guard pays the actual two-pressure cost.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Ally, 240).Remaining, 24, "The fresh quote grants the actual upgraded guard.");
    }
    private void ReselectingSameEntryDiscardsOldQuote()
    {
        using var fixture = PreparedForm();
        var port = new RustedGearSelectionPort(fixture);
        using var selection = new GameRuntimeBattleSelection(); selection.Setup(port);
        port.Select(selection, "pressure_guard");
        selection.PreviewSelectedBattleSkillAtCoord(fixture.Ally.GetAnchorCoord());
        fixture.Advance(240);
        port.Select(selection, "pressure_guard"); // Toggle off, then deliberately begin a new selection.
        _test.True(port.Select(selection, "pressure_guard").Ok, "The same entry can start a fresh selection after its former quote expires.");
        int ap = fixture.Source.GetCurrentAp();
        selection.AttemptBattleMoveTo(fixture.Ally.GetAnchorCoord());
        _test.Eq(fixture.Source.GetCurrentAp(), ap - 1, "A fresh immediate click without a stored displayed quote remains legal.");
        _test.Eq(fixture.Entry("pressure_guard").BattleResourceAction.Amount, 0, "Reselection cannot inherit an old quote for the same target and entry.");
    }
    private static RustedGearRuntimeFixture PreparedForm()
    {
        var fixture = new RustedGearRuntimeFixture();
        try
        {
            fixture.Execute("prime"); fixture.Advance(60); fixture.Execute("prime"); fixture.Prime();
            fixture.Execute("overdrive"); fixture.Prime(); return fixture;
        }
        catch { fixture.Dispose(); throw; }
    }
}
