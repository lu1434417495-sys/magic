using System;
using System.Collections.Generic;
using Godot;

// Covers the automation boundary for the full production submap journey. Typed owner
// regressions protect the state machine; this runner protects command parsing/dispatch and
// the snapshots consumed by text automation.
public partial class run_submap_transaction_text_regression : LifecycleTestSceneTree
{
    private const string PresetId = "ashen_intersection";
    private const string SubmapId = "ashen_ashlands";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameTextCommandRunner runner = new();
        try
        {
            runner.initialize();
            AssertOk(runner.ExecuteLine($"game new {PresetId}"), "Production ashen world should be created.");
            string saveId = runner.GetSession().GetGameSessionTyped().GetActiveSaveId();
            _test.True(!string.IsNullOrEmpty(saveId), "New production world should have an active save id.");
            if (string.IsNullOrEmpty(saveId))
                return;

            AssertPromptCancellationLeavesPortalStateUnchanged(runner);
            AssertConfirmMoveReloadReturnAndRejectRepeat(runner, saveId);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            runner.Dispose(true);
            RequestTestExit(_test.Finish("Submap transaction text regression"));
        }
    }

    private void AssertPromptCancellationLeavesPortalStateUnchanged(GameTextCommandRunner runner)
    {
        AssertOk(runner.ExecuteLine("world move right 3"), "Walking to the ashen portal should open its prompt.");
        IReadOnlyDictionary<string, object> prompted = runner.GetSession().BuildSnapshotPlain();
        AssertPrompt(prompted, true, "Prompt should be projected after walking onto the portal.");
        Vector2I portalCoord = SnapshotCoord(prompted, "world", "player_coord");
        bool pendingBeforeCancel = runner.GetSession().GetGameSessionTyped().HasPendingSave();

        AssertOk(runner.ExecuteLine("submap cancel"), "Text submap cancel should dispatch to the production prompt owner.");
        IReadOnlyDictionary<string, object> cancelled = runner.GetSession().BuildSnapshotPlain();
        AssertPrompt(cancelled, false, "Cancellation should clear only the confirmation prompt.");
        _test.False(PlainBool(PlainDict(cancelled, "submap"), "active"), "Cancellation must leave the player in the root world.");
        _test.Eq(PlainString(PlainDict(cancelled, "world"), "map_id"), "", "Cancellation should retain the root active-map projection.");
        _test.Eq(SnapshotCoord(cancelled, "world", "player_coord"), portalCoord, "Cancellation must not move the player away from the portal.");
        _test.Eq(runner.GetSession().GetGameSessionTyped().HasPendingSave(), pendingBeforeCancel, "Cancellation must not create a new save mutation.");
        AssertMountedSubmapState(runner, generated: false, activeId: "", "Cancellation must not generate or activate the mounted map.");
    }

    private void AssertConfirmMoveReloadReturnAndRejectRepeat(GameTextCommandRunner runner, string saveId)
    {
        // West of the portal overlaps the nearby starting settlement footprint and opens
        // its modal. The northern plain cell is the deterministic field path back to it.
        AssertOk(runner.ExecuteLine("world move up 1"), "Leaving the portal through the northern plain cell should restore field movement.");
        AssertOk(runner.ExecuteLine("world move down 1"), "Re-entering the portal from the northern plain cell should reopen the submap confirmation.");
        AssertPrompt(runner.GetSession().BuildSnapshotPlain(), true, "Re-entering the portal should project a fresh confirmation prompt.");

        AssertOk(runner.ExecuteLine("submap confirm"), "Text submap confirm should enter the mounted production map.");
        IReadOnlyDictionary<string, object> entered = runner.GetSession().BuildSnapshotPlain();
        _test.True(PlainBool(PlainDict(entered, "submap"), "active"), "Confirmation should mark submap snapshot active.");
        _test.Eq(PlainString(PlainDict(entered, "world"), "map_id"), SubmapId, "Confirmation should project the mounted map id.");
        _test.Eq(SnapshotCoord(entered, "world", "player_coord"), new Vector2I(15, 15), "Confirmation should use the configured submap entry coordinate.");
        AssertMountedSubmapState(runner, generated: true, activeId: SubmapId, "Confirmation should generate and activate the mounted map.");

        AssertOk(runner.ExecuteLine("world move left 1"), "Text world movement should work inside the mounted map.");
        _test.Eq(SnapshotCoord(runner.GetSession().BuildSnapshotPlain(), "world", "player_coord"), new Vector2I(14, 15), "Submap movement should update the text snapshot coordinate.");

        AssertOk(runner.ExecuteLine($"game load {saveId}"), "Text load should rebuild the canonical runtime while inside the mounted map.");
        IReadOnlyDictionary<string, object> reloaded = runner.GetSession().BuildSnapshotPlain();
        _test.True(PlainBool(PlainDict(reloaded, "submap"), "active"), "Reload should retain the active mounted map.");
        _test.Eq(SnapshotCoord(reloaded, "world", "player_coord"), new Vector2I(14, 15), "Reload should retain the in-submap player coordinate.");

        AssertOk(runner.ExecuteLine("submap return"), "Text submap return should restore the root world.");
        IReadOnlyDictionary<string, object> returned = runner.GetSession().BuildSnapshotPlain();
        _test.False(PlainBool(PlainDict(returned, "submap"), "active"), "Return should clear the active submap projection.");
        _test.Eq(PlainString(PlainDict(returned, "world"), "map_id"), "", "Return should restore root active-map projection.");
        _test.Eq(SnapshotCoord(returned, "world", "player_coord"), new Vector2I(52, 49), "Return should restore the portal coordinate.");
        AssertMountedSubmapState(runner, generated: true, activeId: "", "Return should preserve generated navigation data while clearing active map state.");

        AssertOk(runner.ExecuteLine($"game load {saveId}"), "Root-state reload should succeed after text return.");
        IReadOnlyDictionary<string, object> durableRoot = runner.GetSession().BuildSnapshotPlain();
        _test.False(PlainBool(PlainDict(durableRoot, "submap"), "active"), "Returned root state should be durable after reload.");
        _test.Eq(SnapshotCoord(durableRoot, "world", "player_coord"), new Vector2I(52, 49), "Durable root state should retain the portal coordinate.");

        using GameTextCommandResult repeatedReturn = runner.ExecuteLine("submap return");
        _test.False(repeatedReturn.ok, "Second text submap return must reject outside a mounted map.");
        _test.Eq(repeatedReturn.code, RuntimeCommandCode.Failed, "Second return should expose the formal command failure code.");
        IReadOnlyDictionary<string, object> rejected = repeatedReturn.SnapshotTyped;
        _test.False(PlainBool(PlainDict(rejected, "submap"), "active"), "Rejected second return must retain root map state.");
        _test.Eq(SnapshotCoord(rejected, "world", "player_coord"), new Vector2I(52, 49), "Rejected second return must not drift the durable root coordinate.");
    }

    private void AssertMountedSubmapState(GameTextCommandRunner runner, bool generated, string activeId, string message)
    {
        GameSession session = runner.GetSession().GetGameSessionTyped();
        IReadOnlyDictionary<string, object> world = session.GetWorldDataSnapshotPlain();
        _test.Eq(PlainString(world, "active_submap_id"), activeId, message + " active_submap_id mismatch.");
        IReadOnlyDictionary<string, object> entry = PlainDict(PlainDict(world, "mounted_submaps"), SubmapId);
        _test.True(entry.Count > 0, message + " mounted entry should exist.");
        _test.True(entry.TryGetValue("is_generated", out object flag) && flag is bool,
            message + " is_generated should be a boolean.");
        _test.Eq(flag is true, generated, message + " is_generated mismatch.");
    }

    private void AssertPrompt(IReadOnlyDictionary<string, object> snapshot, bool visible, string message)
    {
        IReadOnlyDictionary<string, object> submap = PlainDict(snapshot, "submap");
        _test.Eq(PlainBool(submap, "confirm_visible"), visible, message);
        if (visible)
        {
            _test.Eq(PlainString(PlainDict(submap, "prompt"), "target_submap_id"), SubmapId, "Prompt should name the production mounted map.");
            _test.Eq(PlainString(PlainDict(submap, "prompt"), "target_display_name"), "灰烬地图", "Prompt should project its player-visible destination name.");
        }
    }

    private void AssertOk(GameTextCommandResult result, string message)
    {
        using (result)
            _test.True(!result.skipped && result.ok, $"{message} actual={result.message}");
    }

    private static Vector2I SnapshotCoord(IReadOnlyDictionary<string, object> snapshot, string section, string field) =>
        new(PlainInt(PlainDict(PlainDict(snapshot, section), field), "x"), PlainInt(PlainDict(PlainDict(snapshot, section), field), "y"));

    private static IReadOnlyDictionary<string, object> PlainDict(IReadOnlyDictionary<string, object> source, string key) =>
        source != null && source.TryGetValue(key, out object value) && value is IReadOnlyDictionary<string, object> dictionary
            ? dictionary : new Dictionary<string, object>();

    private static string PlainString(IReadOnlyDictionary<string, object> source, string key) =>
        source != null && source.TryGetValue(key, out object value) ? value as string ?? "" : "";

    private static bool PlainBool(IReadOnlyDictionary<string, object> source, string key) =>
        source != null && source.TryGetValue(key, out object value) && value is bool result && result;

    private static int PlainInt(IReadOnlyDictionary<string, object> source, string key) =>
        source != null && source.TryGetValue(key, out object value) ? value switch { int number => number, long number => (int)number, _ => int.MinValue } : int.MinValue;

}
