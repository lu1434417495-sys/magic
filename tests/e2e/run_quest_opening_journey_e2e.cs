using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_quest_opening_journey_e2e : run_battle_round_trip_e2e
{
    private const int UiMaxFrames = 1800;
    private const ulong UiTimeoutMsec = 15000;
    private const int MoveMaxFrames = 600;
    private const ulong MoveTimeoutMsec = 5000;
    private static readonly StringName QuestId = "tutorial_first_blood";
    private static readonly StringName ObjectiveId = "defeat_wolves";
    private static readonly StringName WolfEncounterProfileId = "wolf_wilds";
    private static readonly StringName HeavyStrikeSkillId = "warrior_heavy_strike";

    private protected override string ScenarioLabel =>
        "Rendered E2E opening quest journey";

    private protected override async Task RunScenarioAsync()
    {
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException(
                "The opening quest journey is rendered acceptance and must run with tests/run_e2e_suite.py --native."
            );

        WorldMapSystem worldMap = await CreateTestGameThroughUiAsync("E2E 初阵旅人");
        GameRuntimeFacade runtime = worldMap._runtime;
        GameSession gameSession = worldMap._game_session;
        PartyState party = gameSession.GetPartyState();
        Vector2I villageCoord = runtime.GetPlayerCoord();
        string villageSettlementId = runtime.GetActiveWorldRuntimeData()?.PlayerStartSettlementId ?? "";
        Test.True(
            !string.IsNullOrEmpty(villageSettlementId),
            "The opening journey should resolve the generated starting-village ID."
        );

        Test.True(
            !party.HasActiveQuest(QuestId),
            "A fresh save should not start with the opening quest already active."
        );

        await OpenVillageChiefThroughUiAsync(worldMap, runtime);
        NpcQuestOfferWindowData initialOffer = runtime.GetActiveNpcQuestOfferData();
        Test.Eq(
            initialOffer?.SelectedQuestId ?? "",
            QuestId.ToString(),
            "The village chief should select tutorial_first_blood on a fresh save."
        );
        Test.True(
            worldMap.npc_quest_offer_dialog.dialogue_label.Text.Contains(
                "三只",
                StringComparison.Ordinal
            ),
            "The rendered village-chief dialogue should state the three-wolf objective."
        );
        await CaptureAsync(worldMap, "01-village-chief-first-blood-offer");

        await Input.ClickAsync(worldMap.npc_quest_offer_dialog.accept_button);
        await Wait.UntilAsync(
            () => gameSession.GetPartyState().HasActiveQuest(QuestId),
            UiMaxFrames,
            UiTimeoutMsec,
            "the real quest-offer button to accept tutorial_first_blood"
        );
        QuestState accepted = gameSession.GetPartyState().GetActiveQuestState(QuestId);
        Test.Eq(
            accepted?.GetObjectiveProgress(ObjectiveId) ?? -1,
            0,
            "Accepting the quest through the rendered NPC dialog should start at 0/3 wolves."
        );

        await Input.ClickAsync(worldMap.npc_quest_offer_dialog.return_button);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "settlement"
                && worldMap.settlement_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "closing the NPC offer back to the rendered settlement"
        );
        await Input.ClickAsync(worldMap.settlement_window.close_button);
        await Wait.UntilAsync(
            () => string.IsNullOrEmpty(runtime.GetActiveModalId()),
            UiMaxFrames,
            UiTimeoutMsec,
            "closing the rendered settlement after accepting tutorial_first_blood"
        );
        await OpenQuestJournalThroughUiAsync(worldMap, runtime);
        Test.Eq(
            worldMap.quest_journal_window.title_label.Text,
            "初阵",
            "The rendered quest journal should show the accepted opening quest."
        );
        Test.True(
            worldMap.quest_journal_window.objectives_label.Text.Contains(
                "0 / 3",
                StringComparison.Ordinal
            ),
            "The rendered quest journal should show the initial three-wolf progress."
        );
        await CaptureAsync(worldMap, "02-first-blood-active-journal");
        await CloseQuestJournalThroughUiAsync(worldMap, runtime);

        var outboundPath = new List<Vector2I> { villageCoord };
        Vector2I villageReturnCoord = villageCoord;
        QuestState claimable = null;
        int previousProgress = 0;
        for (int battleIndex = 1; battleIndex <= 3 && claimable == null; battleIndex++)
        {
            EnteredEncounterJourney journey = await EnterEncounterThroughUiAsync(
                worldMap,
                WolfEncounterProfileId
            );
            Test.True(journey != null, "The opening journey should enter a wolf_wilds encounter.");
            if (journey == null)
                return;
            Test.Eq(
                journey.Target.encounter_profile_id,
                WolfEncounterProfileId,
                "Each naturally entered battle must be the production wolf_wilds profile."
            );
            outboundPath.Clear();
            outboundPath.Add(villageReturnCoord);
            if (journey.StartCoord != villageReturnCoord)
                outboundPath.Add(journey.StartCoord);
            outboundPath.AddRange(journey.Steps);
            await CaptureAsync(worldMap, $"03-wolf-wilds-battle-{battleIndex}-ready");

            await CompleteActiveBattleAndReturnThroughUiAsync(worldMap);
            party = gameSession.GetPartyState();
            claimable = party.GetClaimableQuestState(QuestId);
            QuestState currentState = claimable ?? party.GetActiveQuestState(QuestId);
            int currentProgress = currentState?.GetObjectiveProgress(ObjectiveId) ?? -1;
            Test.True(
                currentProgress > previousProgress && currentProgress <= 3,
                "Each natural wolf battle should advance the cumulative objective without exceeding 3/3."
            );
            previousProgress = currentProgress;

            await OpenQuestJournalThroughUiAsync(worldMap, runtime);
            Test.True(
                worldMap.quest_journal_window.objectives_label.Text.Contains(
                    $"{currentProgress} / 3",
                    StringComparison.Ordinal
                ),
                "The rendered journal should show cumulative wolf progress after each battle."
            );
            await CaptureAsync(
                worldMap,
                $"04-first-blood-progress-{currentProgress}-of-3"
            );
            await CloseQuestJournalThroughUiAsync(worldMap, runtime);

            if (claimable == null)
            {
                villageReturnCoord = await RetraceJourneyThroughUiAsync(
                    worldMap,
                    outboundPath,
                    villageSettlementId
                );
                Test.True(
                    IsSettlementEntryAt(runtime, villageReturnCoord, villageSettlementId),
                    "After each incomplete victory, keyboard movement should enter the starting village."
                );
                await RestActivePartyAtVillageThroughUiAsync(worldMap, runtime, gameSession);
            }
        }

        Test.True(
            claimable != null,
            "Consecutive production wolf battles should make tutorial_first_blood claimable."
        );
        Test.Eq(
            claimable?.GetObjectiveProgress(ObjectiveId) ?? -1,
            3,
            "The natural wolf battle should advance the cumulative objective to exactly 3/3."
        );
        if (claimable == null)
            return;

        villageReturnCoord = await RetraceJourneyThroughUiAsync(
            worldMap,
            outboundPath,
            villageSettlementId
        );
        Test.True(
            IsSettlementEntryAt(runtime, villageReturnCoord, villageSettlementId),
            "Keyboard movement should enter the starting village before claiming the quest."
        );

        await OpenVillageChiefThroughUiAsync(worldMap, runtime);
        Test.Eq(
            runtime.GetActiveNpcQuestOfferData()?.SelectedQuestId ?? "",
            QuestId.ToString(),
            "The village chief should select the claimable opening quest after the return trip."
        );
        Test.Eq(
            worldMap.npc_quest_offer_dialog.accept_button.Text,
            "谢谢。",
            "The rendered NPC dialog should expose the claim action for the completed quest."
        );
        await CaptureAsync(worldMap, "05-village-chief-first-blood-claim");

        party = gameSession.GetPartyState();
        int goldBeforeClaim = party.GetGold();
        UnitSkillProgress heavyStrikeBefore = GetHeavyStrikeProgress(party);
        int masteryBeforeReward = heavyStrikeBefore?.total_mastery_earned ?? -1;
        int expectedMasteryGain = ResolveExpectedMasteryGain(
            runtime.GetCharacterManagement(),
            gameSession.GetTraitDefsTyped(),
            party.GetMemberState(party.main_character_member_id),
            80
        );
        Test.True(
            heavyStrikeBefore != null,
            "The opening character should own warrior_heavy_strike before its quest reward."
        );

        await Input.ClickAsync(worldMap.npc_quest_offer_dialog.accept_button);
        await Wait.UntilAsync(
            () =>
                gameSession.GetPartyState().HasCompletedQuest(QuestId)
                && runtime.GetActiveModalId() == "npc_quest_offer",
            UiMaxFrames,
            UiTimeoutMsec,
            "the village-chief claim to complete tutorial_first_blood"
        );
        party = gameSession.GetPartyState();
        Test.Eq(
            party.GetGold(),
            goldBeforeClaim + 50,
            "Claiming tutorial_first_blood through the village chief should grant 50 gold."
        );

        await Input.ClickAsync(worldMap.npc_quest_offer_dialog.return_button);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "settlement"
                && worldMap.settlement_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "closing the completed NPC conversation back to the settlement"
        );
        await Input.ClickAsync(worldMap.settlement_window.close_button);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "reward"
                && worldMap.character_reward_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "closing the settlement to present the queued character reward"
        );

        RichTextLabel rewardDetails = worldMap.character_reward_window.GetNode<RichTextLabel>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsLabel"
        );
        Test.True(
            rewardDetails.Text.Contains("80", StringComparison.Ordinal)
                && rewardDetails.Text.Contains("重击", StringComparison.Ordinal),
            "The rendered character-reward window should show 80 heavy-strike mastery."
        );
        await CaptureAsync(worldMap, "06-heavy-strike-mastery-reward");

        Button rewardConfirm = worldMap.character_reward_window.GetNode<Button>(
            "%ConfirmButton"
        );
        await Input.ClickAsync(rewardConfirm);
        await Wait.UntilAsync(
            () =>
                runtime.GetPendingRewardCount() == 0
                && runtime.GetActiveModalId() != "reward",
            UiMaxFrames,
            UiTimeoutMsec,
            "the real reward confirmation to settle the mastery reward"
        );

        UnitSkillProgress heavyStrikeAfter = GetHeavyStrikeProgress(gameSession.GetPartyState());
        Test.Eq(
            heavyStrikeAfter?.total_mastery_earned ?? -1,
            masteryBeforeReward + expectedMasteryGain,
            "Confirming the rendered reward should apply the effective trait-adjusted mastery gain to heavy strike."
        );
        Test.True(
            gameSession.GetPartyState().HasCompletedQuest(QuestId),
            "The completed quest should remain in rewarded history after reward confirmation."
        );

        await OpenQuestJournalThroughUiAsync(worldMap, runtime);
        Test.Eq(
            worldMap.quest_journal_window.title_label.Text,
            "初阵",
            "The final rendered journal should retain the completed opening quest."
        );
        await CaptureAsync(worldMap, "07-first-blood-completed-journal");
    }

    private async Task OpenVillageChiefThroughUiAsync(
        WorldMapSystem worldMap,
        GameRuntimeFacade runtime
    )
    {
        if (runtime.GetActiveModalId() != "settlement")
            await Input.TapKeyAsync(Key.Enter);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "settlement"
                && worldMap.settlement_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "Enter input to open the starting settlement"
        );
        Button chiefButton = await Wait.UntilValueAsync(
            () => FindVillageChiefButton(worldMap.settlement_window),
            button => button != null && button.IsVisibleInTree() && !button.Disabled,
            UiMaxFrames,
            UiTimeoutMsec,
            "the village-chief service button"
        );
        await Input.ClickAsync(chiefButton);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "npc_quest_offer"
                && worldMap.npc_quest_offer_dialog.IsVisibleInTree()
                && worldMap.npc_quest_offer_dialog.accept_button.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "the rendered village-chief quest offer"
        );
    }

    private static Button FindVillageChiefButton(SettlementWindow window)
    {
        if (window?.services_container == null)
            return null;
        return window.services_container
            .GetChildren()
            .OfType<Button>()
            .FirstOrDefault(button => button.Text.Contains("村长", StringComparison.Ordinal));
    }

    private async Task RestActivePartyAtVillageThroughUiAsync(
        WorldMapSystem worldMap,
        GameRuntimeFacade runtime,
        GameSession gameSession
    )
    {
        if (runtime.GetActiveModalId() != "settlement")
            await Input.TapKeyAsync(Key.Enter);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "settlement"
                && worldMap.settlement_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "Enter input to reopen the starting village for basic rest"
        );

        SettlementServiceEntryData basicRest = runtime
            .GetSettlementOverviewWindowData()
            .Services.FirstOrDefault(service => service.InteractionScriptId == "service_rest_basic");
        Test.True(
            basicRest != null && basicRest.IsEnabled,
            "The starting village should expose an enabled production basic-rest service."
        );
        Test.Eq(
            basicRest?.NpcName ?? "",
            "守灶人",
            "The starting village basic-rest service should be provided by the hearth keeper."
        );
        Test.Eq(
            basicRest?.CostLabel ?? "",
            "免费",
            "The starting village basic-rest service should be free."
        );
        if (basicRest == null)
            return;

        const int maxRestClicks = 5;
        int goldBeforeRest = gameSession.GetPartyState()?.GetGold() ?? -1;
        int restClicks = 0;
        while (!AreActivePartyMembersAtFullHealth(runtime, gameSession.GetPartyState()))
        {
            Test.True(
                restClicks < maxRestClicks,
                $"Village basic rest should fill the active party within {maxRestClicks} real clicks."
            );
            if (restClicks >= maxRestClicks)
                break;

            int healthBeforeRest = GetActivePartyHealthTotal(gameSession.GetPartyState());
            Button restButton = await Wait.UntilValueAsync(
                () => FindVillageRestButton(worldMap.settlement_window, basicRest),
                button =>
                    button != null
                    && GodotObject.IsInstanceValid(button)
                    && button.IsVisibleInTree()
                    && !button.Disabled,
                UiMaxFrames,
                UiTimeoutMsec,
                "the rendered hearth-keeper basic-rest service button"
            );
            await ScrollVillageRestServiceIntoViewThroughUiAsync(
                worldMap.settlement_window,
                restButton
            );
            await Input.ClickAsync(restButton);
            await Wait.UntilAsync(
                () =>
                    GetActivePartyHealthTotal(gameSession.GetPartyState()) > healthBeforeRest,
                UiMaxFrames,
                UiTimeoutMsec,
                "the real village basic-rest click to increase active-party HP"
            );
            int healthAfterRest = GetActivePartyHealthTotal(gameSession.GetPartyState());
            Test.True(
                healthAfterRest > healthBeforeRest,
                "Every basic-rest click before full health should increase active-party HP."
            );
            Test.Eq(
                runtime.GetActiveModalId(),
                "settlement",
                "Basic rest should keep the rendered settlement open for another real click."
            );
            restClicks++;
        }

        AssertActivePartyAtFullHealth(runtime, gameSession.GetPartyState());
        Test.Eq(
            gameSession.GetPartyState()?.GetGold() ?? -1,
            goldBeforeRest,
            "The production village basic-rest service should not spend gold."
        );

        await Input.TapKeyAsync(Key.Escape);
        await Wait.UntilAsync(
            () => runtime.GetActiveModalId() != "settlement"
                && !worldMap.settlement_window.Visible,
            UiMaxFrames,
            UiTimeoutMsec,
            "closing the rendered village after restoring the active party"
        );
        await CompleteKnownPostBattleModalsAsync(worldMap, runtime);
    }

    private static Button FindVillageRestButton(
        SettlementWindow window,
        SettlementServiceEntryData basicRest
    )
    {
        if (window?.services_container == null || basicRest == null)
            return null;
        return window.services_container
            .GetChildren()
            .OfType<Button>()
            .FirstOrDefault(button =>
                button.Text.Contains(basicRest.NpcName, StringComparison.Ordinal)
                && button.Text.Contains(basicRest.CostLabel, StringComparison.Ordinal)
            );
    }

    private async Task ScrollVillageRestServiceIntoViewThroughUiAsync(
        SettlementWindow settlementWindow,
        Button serviceButton
    )
    {
        ScrollContainer scroll =
            settlementWindow?.services_container?.GetParentOrNull<ScrollContainer>();
        if (scroll == null)
            throw new InvalidOperationException(
                "The rendered village service list has no ScrollContainer."
            );

        VScrollBar verticalScrollBar = scroll.GetVScrollBar();
        Control panel = settlementWindow.GetNodeOrNull<Control>("CenterContainer/Panel");
        var trace = new List<string> { DescribeSettlementScroll("initial") };

        if (IsServiceButtonInsideViewport())
            return;

        MouseButton wheel = serviceButton.GetGlobalRect().GetCenter().Y
                < scroll.GetGlobalRect().Position.Y
            ? MouseButton.WheelUp
            : MouseButton.WheelDown;
        await Input.ClickAsync(scroll, wheel);
        trace.Add(DescribeSettlementScroll("after_wheel"));
        if (IsServiceButtonInsideViewport())
            return;

        if (
            verticalScrollBar != null
            && verticalScrollBar.IsVisibleInTree()
            && verticalScrollBar.Size.X > 0.0f
            && verticalScrollBar.Size.Y > 0.0f
        )
        {
            double scrollableRange = Math.Max(
                verticalScrollBar.MaxValue - verticalScrollBar.Page,
                0.0
            );
            int pageClicks = Math.Max(
                1,
                (int)Math.Ceiling(
                    scrollableRange / Math.Max(verticalScrollBar.Page, 1.0)
                ) + 1
            );
            for (int attempt = 0; attempt < pageClicks; attempt++)
            {
                bool serviceIsAbove = serviceButton.GetGlobalRect().GetCenter().Y
                    < scroll.GetGlobalRect().Position.Y;
                float pageTrackY = serviceIsAbove
                    ? 2.0f
                    : Math.Max(verticalScrollBar.Size.Y - 2.0f, 0.0f);
                double beforeValue = verticalScrollBar.Value;
                await Input.ClickAtAsync(
                    verticalScrollBar,
                    new Vector2(verticalScrollBar.Size.X * 0.5f, pageTrackY)
                );
                trace.Add(DescribeSettlementScroll($"after_scrollbar_click_{attempt + 1}"));
                if (IsServiceButtonInsideViewport())
                    return;
                if (Math.Abs(verticalScrollBar.Value - beforeValue) < 0.01)
                    break;
            }
        }

        throw new InvalidOperationException(
            $"Real scroll input could not reveal the village basic-rest service. {string.Join(" | ", trace)}"
        );

        bool IsServiceButtonInsideViewport()
        {
            Rect2 viewportRect = scroll.GetGlobalRect();
            return viewportRect.HasPoint(serviceButton.GetGlobalRect().GetCenter());
        }

        string DescribeSettlementScroll(string stage)
        {
            return $"{stage}:scroll_vertical={scroll.ScrollVertical},button={serviceButton.GetGlobalRect()},viewport={scroll.GetGlobalRect()},container={settlementWindow.services_container.GetGlobalRect()},panel={panel?.GetGlobalRect()},scroll_mouse_filter={scroll.MouseFilter},button_mouse_filter={serviceButton.MouseFilter},vbar_visible={verticalScrollBar?.IsVisibleInTree()},vbar_rect={verticalScrollBar?.GetGlobalRect()},vbar_mouse_filter={verticalScrollBar?.MouseFilter},vbar_value={verticalScrollBar?.Value},vbar_max={verticalScrollBar?.MaxValue},vbar_page={verticalScrollBar?.Page}";
        }
    }

    private static int GetActivePartyHealthTotal(PartyState party)
    {
        if (party == null)
            return 0;
        int total = 0;
        foreach (StringName memberId in party.active_member_ids)
            total += party.GetMemberState(memberId)?.current_hp ?? 0;
        return total;
    }

    private static bool AreActivePartyMembersAtFullHealth(
        GameRuntimeFacade runtime,
        PartyState party
    )
    {
        if (runtime == null || party?.active_member_ids == null || party.active_member_ids.Count == 0)
            return false;
        foreach (StringName memberId in party.active_member_ids)
        {
            PartyMemberState member = party.GetMemberState(memberId);
            int maxHealth = runtime.GetMemberAttributeSnapshot(memberId)?.GetValue("hp_max") ?? 0;
            if (member == null || member.current_hp <= 0 || maxHealth <= 0 || member.current_hp != maxHealth)
                return false;
        }
        return true;
    }

    private void AssertActivePartyAtFullHealth(GameRuntimeFacade runtime, PartyState party)
    {
        Test.True(
            party?.active_member_ids != null && party.active_member_ids.Count > 0,
            "The opening journey should retain at least one active party member."
        );
        if (party?.active_member_ids == null)
            return;
        foreach (StringName memberId in party.active_member_ids)
        {
            PartyMemberState member = party.GetMemberState(memberId);
            int maxHealth = runtime.GetMemberAttributeSnapshot(memberId)?.GetValue("hp_max") ?? -1;
            Test.True(member != null, $"Active member {memberId} should resolve after village rest.");
            Test.True(maxHealth > 0, $"Active member {memberId} should have a positive HP maximum.");
            Test.Eq(
                member?.current_hp ?? -1,
                maxHealth,
                $"Active member {memberId} should leave the village at full HP."
            );
        }
    }

    private async Task OpenQuestJournalThroughUiAsync(
        WorldMapSystem worldMap,
        GameRuntimeFacade runtime
    )
    {
        await Input.TapKeyAsync(Key.J);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "quest_journal"
                && worldMap.quest_journal_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "J input to open the rendered quest journal"
        );
    }

    private async Task CloseQuestJournalThroughUiAsync(
        WorldMapSystem worldMap,
        GameRuntimeFacade runtime
    )
    {
        await Input.TapKeyAsync(Key.J);
        await Wait.UntilAsync(
            () =>
                string.IsNullOrEmpty(runtime.GetActiveModalId())
                && !worldMap.quest_journal_window.Visible,
            UiMaxFrames,
            UiTimeoutMsec,
            "J input to close the rendered quest journal"
        );
    }

    private async Task<Vector2I> RetraceJourneyThroughUiAsync(
        WorldMapSystem worldMap,
        IReadOnlyList<Vector2I> outboundPath,
        string destinationSettlementId
    )
    {
        GameRuntimeFacade runtime = worldMap._runtime;
        for (int index = outboundPath.Count - 2; index >= 0; index--)
        {
            Vector2I nextCoord = outboundPath[index];
            bool enteredSettlement = await MoveWorldStepThroughUiAsync(runtime, nextCoord);
            if (!enteredSettlement)
                continue;
            if (!IsSettlementEntryAt(runtime, nextCoord, destinationSettlementId))
            {
                throw new InvalidOperationException(
                    $"Return path entered the wrong settlement. expected={destinationSettlementId}; {DescribeReturnState(runtime, nextCoord)}"
                );
            }
            return nextCoord;
        }

        throw new InvalidOperationException(
            $"Return path ended without entering the starting village. expected={destinationSettlementId}; path=[{string.Join(",", outboundPath)}]; {DescribeReturnState(runtime, outboundPath.Count > 0 ? outboundPath[0] : runtime.GetPlayerCoord())}"
        );
    }

    private async Task<bool> MoveWorldStepThroughUiAsync(
        GameRuntimeFacade runtime,
        Vector2I nextCoord
    )
    {
        Vector2I currentCoord = runtime.GetPlayerCoord();
        if (currentCoord == nextCoord)
            return false;
        Vector2I direction = nextCoord - currentCoord;
        if (Math.Abs(direction.X) + Math.Abs(direction.Y) != 1)
        {
            throw new InvalidOperationException(
                $"Return path contains a non-cardinal step. direction={direction}; {DescribeReturnState(runtime, nextCoord)}"
            );
        }
        await Input.TapKeyAsync(KeyForDirection(direction));
        try
        {
            await Wait.UntilAsync(
                () =>
                    runtime.GetPlayerCoord() == nextCoord
                    || IsSettlementEntryAt(runtime, nextCoord),
                MoveMaxFrames,
                MoveTimeoutMsec,
                $"keyboard return movement to {nextCoord}"
            );
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException(
                $"Keyboard return movement did not reach {nextCoord}. direction={direction}; {DescribeReturnState(runtime, nextCoord)}",
                exception
            );
        }

        bool enteredSettlement = IsSettlementEntryAt(runtime, nextCoord);
        Test.True(
            !runtime.IsBattleActive()
                && (string.IsNullOrEmpty(runtime.GetActiveModalId()) || enteredSettlement),
            $"The cleared outbound route should avoid incidental encounters and modals. {DescribeReturnState(runtime, nextCoord)}"
        );
        return enteredSettlement;
    }

    private static bool IsSettlementEntryAt(
        GameRuntimeFacade runtime,
        Vector2I targetCoord,
        string settlementId = ""
    )
    {
        return runtime != null
            && runtime.GetActiveModalId() == "settlement"
            && runtime._settlement_entry_active
            && runtime._settlement_entry_target_coord == targetCoord
            && (
                string.IsNullOrEmpty(settlementId)
                || runtime.GetActiveSettlementId() == settlementId
            );
    }

    private static string DescribeReturnState(
        GameRuntimeFacade runtime,
        Vector2I expectedCoord
    )
    {
        if (runtime == null)
            return $"expected={expectedCoord}; runtime=null";
        return $"expected={expectedCoord}; current={runtime.GetPlayerCoord()}; modal={runtime.GetActiveModalId()}; active_settlement={runtime.GetActiveSettlementId()}; entry_active={runtime._settlement_entry_active}; entry_source={runtime._settlement_entry_source_coord}; entry_target={runtime._settlement_entry_target_coord}; battle_active={runtime.IsBattleActive()}; status={runtime.GetStatusText()}";
    }

    private static UnitSkillProgress GetHeavyStrikeProgress(PartyState party)
    {
        PartyMemberState member = party?.GetMemberState("player_sword_01");
        return member?.progression?.GetSkillProgress(HeavyStrikeSkillId);
    }

    private static int ResolveExpectedMasteryGain(
        CharacterManagementModule manager,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions,
        PartyMemberState member,
        int baseAmount
    )
    {
        int multiplier = 1;
        BattleEffectiveTraitProjection projection =
            manager.BuildEffectiveTraitProjectionForEquipmentView(
                member.member_id,
                member.equipment_state
            );
        foreach (BattleEffectiveTraitInstanceReadView instance in projection.GetInstancesReadView())
        {
            if (
                !instance.IsPresent
                || instance.EffectKind != TraitEffectKind.SkillMasteryGainMultiplier
                || !traitDefinitions.TryGetValue(instance.TraitId, out TraitDefinition definition)
            )
            {
                continue;
            }

            multiplier = Math.Max(multiplier, definition.MasteryGainMultiplier);
        }

        return (int)Math.Min(int.MaxValue, (long)baseAmount * multiplier);
    }

    private async Task CaptureAsync(WorldMapSystem worldMap, string stem)
    {
        string directory = OS.GetEnvironment("MAGIC_QUEST_CAPTURE_DIR").Trim();
        if (directory.Length == 0)
            return;
        if (!Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException(
                "MAGIC_QUEST_CAPTURE_DIR must be an absolute path."
            );

        string captureDirectory = Path.GetFullPath(directory);
        string projectDirectory = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        string projectPrefix =
            projectDirectory.TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (
            string.Equals(captureDirectory, projectDirectory, comparison)
            || captureDirectory.StartsWith(projectPrefix, comparison)
        )
            throw new InvalidOperationException(
                "MAGIC_QUEST_CAPTURE_DIR must be outside the repository."
            );

        Directory.CreateDirectory(captureDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = worldMap.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(
            captureDirectory,
            $"{stem}-{image.GetWidth()}x{image.GetHeight()}.png"
        );
        Test.Eq(image.SavePng(path), Error.Ok, $"Capture rendered quest journey: {stem}.");
        ConsoleProcessOutput.WriteStandard($"QUEST_E2E_SCREENSHOT={path}");
    }

    private static Key KeyForDirection(Vector2I direction)
    {
        if (direction == Vector2I.Left)
            return Key.A;
        if (direction == Vector2I.Right)
            return Key.D;
        if (direction == Vector2I.Up)
            return Key.W;
        if (direction == Vector2I.Down)
            return Key.S;
        throw new InvalidOperationException(
            $"Quest journey route contains a non-cardinal step: {direction}."
        );
    }
}
