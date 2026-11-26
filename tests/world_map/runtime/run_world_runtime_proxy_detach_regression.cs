using System;
using Godot;

public partial class run_world_runtime_proxy_detach_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var proxy = new WorldMapRuntimeProxy();
            using var previousRuntime = new GameRuntimeFacade();
            previousRuntime.UpdateStatus("previous world");
            proxy.Setup(previousRuntime);
            proxy.Dispose();

            _test.Eq(proxy.GetStatusText(), "", "Detach must not expose the prior runtime status.");
            _test.Eq(proxy.BuildHeadlessSnapshotPlain().Count, 0,
                "Detach must not expose the prior structured snapshot.");
            RuntimeCommandResult result = proxy.CommandWorldMove(Vector2I.Right);
            _test.False(result.Ok, "Commands cannot succeed after proxy detachment.");
            _test.Eq(result.Code, RuntimeCommandCode.RuntimeUnavailable,
                "Detached commands explain that no runtime is attached.");
            _test.Eq(previousRuntime.GetStatusText(), "previous world",
                "A detached proxy cannot mutate the previous runtime.");
        }
        catch (Exception exception) { _test.Fail($"Detached world runtime proxy regression threw: {exception}"); }
        finally { RequestTestExit(_test.Finish("World runtime proxy detach regression")); }
    }
}
