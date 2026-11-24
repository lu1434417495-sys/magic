using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_party_management_refresh_regression : LifecycleTestSceneTree
{
    private const string PersistenceOwner = "party-management-refresh";
    private static readonly StringName CompanionId = "refresh_companion";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        ApplicationLifetimeCoordinator coordinator = null;
        GameSession session = null;
        WorldMapSystem world = null;
        string directory = null;
        var wait = new E2eWait(this);
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(
                PersistenceOwner, out directory);
            session = GameSessionTestFactory.CreateForCoordinatorAttachment(options);
            Root.AddChild(session);
            Require((Error)session.StartNewGame("test") == Error.Ok,
                "Create a world using isolated temporary persistence.");

            world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(world);
            world.SetProcess(false);
            await wait.UntilAsync(() => world._runtime != null, 180, "world runtime readiness");
            GameRuntimeFacade runtime = world._runtime;
            WorldMapRuntimeProxy proxy = world._runtime_proxy;
            PrepareRoster(runtime);
            runtime.RefreshPromotionNotifications(invalidate: true);
            for (int attempt = 0; runtime.GetActiveModalKind() == RuntimeModalKind.Promotion
                && attempt < 8; attempt++)
                Require(proxy.CancelPromotionChoice(), "Dismiss initial promotion offers.");
            Require(runtime.GetActiveModalKind() == RuntimeModalKind.None,
                "The fixture starts with no modal open.");

            StringName heroId = runtime.GetPartyState().GetResolvedMainCharacterMemberId();
            TestSelectionFromClosedWindow(world, heroId);
            await TestOpenWindowSelection(world, heroId, wait);
            TestExplicitRefreshUsesFreshDetachedFacts(world, heroId);
            TestCloseAndReopen(world, heroId);
            TestRosterAndLeaderCommands(world, heroId);
            TestFailedSelectionRefreshesFacts(world, heroId);
            TestHiddenPartyWindowPublishesFreshFacts(world, heroId);
            TestMissingPublishedMemberFallsBackToFreshView(world, heroId);
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            try
            {
                if (world != null && GodotObject.IsInstanceValid(world))
                {
                    world.QueueFree();
                    await wait.FramesAsync(2);
                }
                if (session != null && GodotObject.IsInstanceValid(session))
                {
                    if (!session.IsClosed)
                        session.ClearPersistedGame();
                    await coordinator.CloseSessionAsync(session);
                }
                GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(
                    PersistenceOwner, directory);
            }
            catch (Exception error)
            {
                _test.Fail($"Fixture cleanup failed: {error}");
            }
            RequestTestExit(_test.Finish("Party management refresh regression"));
        }
    }

    private void PrepareRoster(GameRuntimeFacade runtime)
    {
        PartyState party = runtime.GetPartyState();
        StringName heroId = party.GetResolvedMainCharacterMemberId();
        PartyMemberState hero = party.GetMemberState(heroId);
        Require(hero != null, "The production fixture has a main character.");
        PartyMemberState companion = hero.DuplicateState();
        companion.member_id = CompanionId;
        companion.display_name = "刷新队友";
        companion.equipment_state = new EquipmentState();
        party.SetMemberState(companion);
        party.active_member_ids = new StringNameList { heroId };
        party.reserve_member_ids = new StringNameList(party.GetMemberStates()
            .Select(member => member.member_id).Where(id => id != heroId));
        party.leader_member_id = heroId;
        Require((Error)runtime.PersistPartyState() == Error.Ok,
            "Persist a bounded roster fixture through the production transaction.");
    }

    private void TestSelectionFromClosedWindow(WorldMapSystem world, StringName heroId)
    {
        _test.False(world.party_management_window.Visible, "The party window begins closed.");
        Require(world._runtime_proxy.CommandSelectPartyMember(CompanionId),
            "Selecting a member from the closed state opens party management.");
        PartyManagementWindow window = world.party_management_window;
        _test.True(window.Visible, "A selection from the world opens the actual party window.");
        _test.Eq(window.GetSelectedMemberId(), CompanionId,
            "First selection publishes a fresh view and selects the requested reserve member.");
        _test.True(window.title_label.Text.Contains("刷新队友"),
            "A previously hidden window receives the requested member's details.");
        _test.True(ContainsItem(window.active_list,
            world._runtime.GetPartyState().GetMemberState(heroId).display_name),
            "The first publication includes the active roster.");
    }

    private async Task TestOpenWindowSelection(WorldMapSystem world, StringName heroId, E2eWait wait)
    {
        PartyManagementWindow window = world.party_management_window;
        TabContainer tabs = window.GetNode<TabContainer>("%DetailsTabs");
        tabs.CurrentTab = 2;
        await wait.FramesAsync(2);
        Require(world._runtime_proxy.CommandSelectPartyMember(heroId), "Select the active hero.");
        _test.Eq(window.GetSelectedMemberId(), heroId, "An open-window command changes the selected member.");
        _test.True(window.title_label.Text.Contains(
            world._runtime.GetPartyState().GetMemberState(heroId).display_name),
            "Changing members displays the new member's details.");
        _test.Eq(tabs.CurrentTab, 2, "Changing members preserves the reader's tab.");
        Require(world._runtime_proxy.CommandSelectPartyMember(heroId), "Select the same hero again.");
        _test.Eq(tabs.CurrentTab, 2, "Repeated selection preserves the reader's tab.");
        Require(world._runtime_proxy.CommandSelectPartyMember(CompanionId), "Select the reserve companion.");
        _test.Eq(window.GetSelectedMemberId(), CompanionId, "Selection can move from active to reserve.");
        _test.True(window.title_label.Text.Contains("刷新队友"), "Reserve selection refreshes visible details.");
        _test.Eq(tabs.CurrentTab, 2, "Reserve selection preserves the reader's tab.");
    }

    private void TestExplicitRefreshUsesFreshDetachedFacts(WorldMapSystem world, StringName heroId)
    {
        Require(world._runtime_proxy.CommandSelectPartyMember(heroId), "Select the hero before refreshing facts.");
        PartyManagementWindow window = world.party_management_window;
        PartyMemberState hero = world._runtime.GetPartyState().GetMemberState(heroId);
        string previousName = hero.display_name;
        hero.display_name = "强制刷新后的主角";
        window.RefreshView();
        _test.True(window.title_label.Text.Contains(previousName),
            "Refreshing an already published view does not read later canonical mutations.");
        _test.False(window.title_label.Text.Contains(hero.display_name),
            "Canonical changes do not leak into a detached view before publication.");
        world.RenderFromRuntime(false);
        _test.True(window.title_label.Text.Contains(hero.display_name),
            "An explicit render publishes fresh facts even when world-map drawing is skipped.");
        _test.Eq(window.GetSelectedMemberId(), heroId, "Forced refresh retains runtime selection.");
    }

    private void TestCloseAndReopen(WorldMapSystem world, StringName heroId)
    {
        Require(world._runtime_proxy.CommandCloseActiveModal(), "Close party management.");
        _test.False(world.party_management_window.Visible, "Closing hides the actual window.");
        world._runtime.GetPartyState().GetMemberState(heroId).display_name = "重开后的主角";
        Require(world._runtime_proxy.CommandOpenParty(), "Reopen party management.");
        _test.True(world.party_management_window.title_label.Text.Contains("重开后的主角"),
            "Reopening publishes current facts after the earlier view was hidden.");
        _test.Eq(world.party_management_window.GetSelectedMemberId(), heroId,
            "Reopening restores the runtime's selected member.");
    }

    private void TestRosterAndLeaderCommands(WorldMapSystem world, StringName heroId)
    {
        PartyManagementWindow window = world.party_management_window;
        Require(world._runtime_proxy.CommandMoveMemberToActive(CompanionId), "Activate the companion.");
        _test.True(ContainsItem(window.active_list, "刷新队友"), "Roster submission refreshes the active list.");
        _test.False(ContainsItem(window.reserve_list, "刷新队友"), "Activated members leave the reserve list.");
        Require(world._runtime_proxy.CommandSetPartyLeader(CompanionId), "Make the companion party leader.");
        _test.True(ContainsItem(window.active_list, "队长 · 刷新队友"),
            "Leader submission refreshes the visible leader marker.");
        Require(world._runtime_proxy.CommandMoveMemberToReserve(CompanionId), "Move the companion back to reserve.");
        _test.True(ContainsItem(window.reserve_list, "刷新队友"), "The reserve list reflects the new roster.");
        _test.True(ContainsItem(window.active_list,
            "队长 · " + world._runtime.GetPartyState().GetMemberState(heroId).display_name),
            "Moving a leader to reserve displays the replacement leader.");
        _test.Eq(window.GetSelectedMemberId(), CompanionId,
            "Roster submission preserves the moved member as the selected member.");
    }

    private void TestFailedSelectionRefreshesFacts(WorldMapSystem world, StringName heroId)
    {
        Require(world._runtime_proxy.CommandSelectPartyMember(heroId), "Select the hero before a rejected request.");
        world._runtime.GetPartyState().GetMemberState(heroId).display_name = "失败命令后更新的主角";
        RuntimeCommandResult rejected = world._runtime_proxy.CommandSelectPartyMember("refresh_missing_member");
        _test.False(rejected.Ok, "An unknown member selection is rejected.");
        _test.Eq(world.party_management_window.GetSelectedMemberId(), heroId,
            "Rejected selection preserves the last valid selected member.");
        _test.True(world.party_management_window.title_label.Text.Contains("失败命令后更新的主角"),
            "Rejected commands use the safe refresh path and publish current facts.");
    }

    private void TestMissingPublishedMemberFallsBackToFreshView(WorldMapSystem world, StringName heroId)
    {
        PartyState party = world._runtime.GetPartyState();
        PartyMemberState added = party.GetMemberState(heroId).DuplicateState();
        added.member_id = "refresh_new_member";
        added.display_name = "新加入的队友";
        added.equipment_state = new EquipmentState();
        party.SetMemberState(added);
        party.reserve_member_ids.Add(added.member_id);
        Require(world._runtime_proxy.CommandSelectPartyMember(added.member_id),
            "Select a canonical member absent from the previously published view.");
        _test.Eq(world.party_management_window.GetSelectedMemberId(), added.member_id,
            "A missing published member falls back to a current snapshot.");
        _test.True(world.party_management_window.title_label.Text.Contains(added.display_name),
            "The fallback shows the newly joined member's details.");
    }

    private void TestHiddenPartyWindowPublishesFreshFacts(WorldMapSystem world, StringName heroId)
    {
        PartyManagementWindow window = world.party_management_window;
        window.HideWindow();
        _test.Eq(world._runtime.GetActiveModalKind(), RuntimeModalKind.Party,
            "Hiding presentation alone leaves the runtime party modal active.");
        world._runtime.GetPartyState().GetMemberState(heroId).display_name = "隐藏窗口后更新的主角";
        Require(world._runtime_proxy.CommandSelectPartyMember(heroId),
            "Select a member while party presentation is hidden.");
        _test.True(window.Visible, "A successful selection restores the hidden party window.");
        _test.Eq(window.GetSelectedMemberId(), heroId, "The restored window selects the requested member.");
        _test.True(window.title_label.Text.Contains("隐藏窗口后更新的主角"),
            "A hidden window receives fresh facts despite the already active party modal.");
    }

    private static bool ContainsItem(ItemList list, string fragment)
    {
        for (int index = 0; index < list.ItemCount; index++)
            if (list.GetItemText(index).Contains(fragment))
                return true;
        return false;
    }

    private static void Require(RuntimeCommandResult result, string message) =>
        Require(result?.Ok == true, $"{message} {result?.Message}");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
