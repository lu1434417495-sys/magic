using System;
using System.Threading.Tasks;
using Godot;

// Routine scene lifecycle coverage for the production login shell. It deliberately stays
// before save creation/loading and scene changes; those complete journeys belong to E2E.
public partial class run_login_shell_flow_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(RunAsync);

    private async void RunAsync()
    {
        LoginScreen login = null;
        E2eWait wait = new(this);
        E2eInputDriver input = new(this, wait);
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            GameSession session = Root.GetNodeOrNull<GameSession>("GameSession");
            _test.True(session != null && session.IsContentValidationOk(), "Login shell needs the canonical validated process GameSession.");
            if (session == null || !session.IsContentValidationOk())
                return;

            int savesBefore = session.ListSaveSlotsPlain().Count;
            string activeSaveBefore = session.GetActiveSaveId();
            using PackedScene scene = GD.Load<PackedScene>("res://scenes/main/login_screen.tscn");
            login = scene.Instantiate<LoginScreen>();
            Root.AddChild(login);
            await wait.UntilAsync(() => login.start_button != null && login.start_button.Size.X > 0, 120, "login scene readiness");

            AssertIdleShell(login);
            await AssertPresetPickerCancelAsync(login, input, wait);
            await AssertLoadListCancelAsync(login, input, wait);
            await AssertSettingsCancelAsync(login, input, wait);
            await AssertTestCharacterCreationCancelAsync(login, input, wait);
            _test.Eq(session.ListSaveSlotsPlain().Count, savesBefore, "Cancelling before confirmation must leave the save catalog intact.");
            _test.Eq(session.GetActiveSaveId(), activeSaveBefore, "Cancelling must preserve the active save selection.");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            try
            {
                await input.ReleaseAllAsync();
                if (GodotObject.IsInstanceValid(login))
                {
                    login.QueueFree();
                    await wait.NextFrameAsync();
                }
            }
            catch (Exception exception)
            {
                _test.Fail($"Login shell cleanup failed: {exception}");
            }
            RequestTestExit(_test.Finish("Login shell flow regression"));
        }
    }

    private void AssertIdleShell(LoginScreen login)
    {
        _test.True(login.IsVisibleInTree(), "Production login scene should be visible after attaching to the tree.");
        _test.True(login.start_button.HasFocus(), "Login shell should place initial keyboard focus on start.");
        _test.False(login._is_transitioning, "Routine modal paths must begin without a transition in progress.");
        _test.True(!login._is_modal_open(), "Login shell should begin with no modal visible.");
        _test.True(!string.IsNullOrWhiteSpace(login.status_label.Text), "Idle login shell should expose an actionable status message.");
        _test.True(!string.IsNullOrWhiteSpace(login.start_scene_path) && ResourceLoader.Exists(login.start_scene_path), "Login shell should keep its configured gameplay-scene destination.");
    }

    private async Task AssertPresetPickerCancelAsync(LoginScreen login, E2eInputDriver input, E2eWait wait)
    {
        await ActivateFocusedButtonAsync(login.start_button, input, wait, "start button");
        await wait.UntilAsync(() => login.world_preset_picker_window.Visible, 120, "world preset picker opens");
        _test.False(login.save_list_window.Visible, "Opening new-game picker must not open load list.");
        _test.False(login.character_creation_window.Visible, "Picker must wait for an explicit preset confirmation.");
        _test.True(login.world_preset_picker_window.GetSelectedItemId() != "", "Production picker should select a default formal preset.");

        await input.TapKeyAsync(Key.Escape);
        await wait.UntilAsync(() => !login.world_preset_picker_window.Visible, 120, "world preset picker closes");
        _test.True(login.status_label.Text.Contains("新建冒险"), "Cancelling world preset picker should restore idle guidance.");
        _test.False(login._is_transitioning, "Picker cancellation must not start a scene transition.");
    }

    private async Task AssertLoadListCancelAsync(LoginScreen login, E2eInputDriver input, E2eWait wait)
    {
        await ActivateFocusedButtonAsync(login.load_button, input, wait, "load button");
        await wait.UntilAsync(() => login.save_list_window.Visible, 120, "save list opens");
        _test.False(login.world_preset_picker_window.Visible, "Loading saves must not open the new-game picker.");
        _test.False(login.character_creation_window.Visible, "Loading saves must not open character creation.");
        _test.True(login.status_label.Text.Contains("存档"), "Save-list status should describe the load choice state.");

        await input.TapKeyAsync(Key.Escape);
        await wait.UntilAsync(() => !login.save_list_window.Visible, 120, "save list closes");
        _test.True(login.status_label.Text.Contains("新建冒险"), "Cancelling save list should restore idle guidance.");
    }

    private async Task AssertSettingsCancelAsync(LoginScreen login, E2eInputDriver input, E2eWait wait)
    {
        await ActivateFocusedButtonAsync(login.settings_button, input, wait, "settings button");
        await wait.UntilAsync(() => login.display_settings_window.Visible, 120, "display settings opens");
        _test.False(login.world_preset_picker_window.Visible, "Settings modal must remain mutually exclusive with preset picker.");
        _test.False(login.save_list_window.Visible, "Settings modal must remain mutually exclusive with save list.");

        await input.TapKeyAsync(Key.Escape);
        await wait.UntilAsync(() => !login.display_settings_window.Visible, 120, "display settings closes");
        _test.True(login.settings_button.HasFocus(), "Cancelling settings should restore settings-button focus.");
        _test.True(login.status_label.Text.Contains("新建冒险"), "Cancelling settings should restore idle guidance.");
    }

    private async Task AssertTestCharacterCreationCancelAsync(LoginScreen login, E2eInputDriver input, E2eWait wait)
    {
        await ActivateFocusedButtonAsync(login.test_button, input, wait, "test button");
        await wait.UntilAsync(() => login.character_creation_window.Visible, 120, "test-map character creation opens");
        _test.Eq(login._pending_start_type, login.PENDING_START_TYPE_PRESET, "Test-map entry should record the production preset start type.");
        _test.Eq(login._pending_preset_id, login.TEST_PRESET_ID, "Test-map entry should record the configured test preset.");
        _test.False(login._is_transitioning, "Opening character creation must not transition before confirmation.");

        await ActivateFocusedButtonAsync(
            login.character_creation_window.name_cancel_button,
            input,
            wait,
            "character-creation abandon button"
        );
        await wait.UntilAsync(() => !login.character_creation_window.Visible, 120, "character creation closes");
        _test.True(login.status_label.Text.Contains("新建冒险"), "Cancelling character creation should restore idle guidance.");
        _test.False(login._is_transitioning, "Character-creation cancellation must not transition scenes or create a save.");
    }

    private async Task ActivateFocusedButtonAsync(
        Button button,
        E2eInputDriver input,
        E2eWait wait,
        string label
    )
    {
        button.GrabFocus();
        await wait.NextFrameAsync();
        _test.True(button.HasFocus(), $"{label} should own focus before keyboard activation.");
        await input.TapKeyAsync(Key.Enter);
    }
}
