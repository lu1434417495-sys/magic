using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

internal sealed record ControlledQuestEncounterCase(
    string ScenarioName,
    StringName QuestId,
    string QuestDisplayName,
    StringName EncounterProfileId,
    StringName EncounterObjectiveId,
    string BattleObjectiveText,
    bool ExpectClaimableAfterEncounter,
    IReadOnlyList<StringName> CompletedPrerequisites,
    int ControlledWarriorRank,
    bool StageWolfAlphaGuardReward
);

internal static class ControlledQuestEncounterCases
{
    internal static ControlledQuestEncounterCase Current()
    {
        string scenario = OS.GetEnvironment("MAGIC_E2E_SCENARIO").Trim();
        return scenario switch
        {
            "controlled_boss_objective" => new ControlledQuestEncounterCase(
                scenario,
                "main_crack_seal",
                "裂隙封印",
                "main_crack_seal_boss",
                "seal_regional_rift",
                "裂隙织雾者",
                true,
                new StringName[] { "main_mist_investigation" },
                4,
                true
            ),
            "controlled_defense_objective" => new ControlledQuestEncounterCase(
                scenario,
                "main_border_patrol",
                "边境巡逻",
                "main_border_patrol_defense",
                "defend_border_scout",
                "边境斥候",
                true,
                new StringName[] { "tutorial_wolf_alpha" },
                2,
                true
            ),
            "controlled_rescue_objective" => new ControlledQuestEncounterCase(
                scenario,
                "folk_missing_child",
                "失踪的孩子",
                "folk_missing_child_rescue",
                "rescue_missing_child",
                "失踪的孩子",
                false,
                new StringName[] { "tutorial_wolf_alpha" },
                2,
                true
            ),
            _ => throw new InvalidOperationException(
                $"Unsupported controlled quest scenario '{scenario}'."
            ),
        };
    }
}

public abstract partial class ControlledQuestEncounterE2eSceneTree
    : run_battle_round_trip_e2e
{
    private const int UiMaxFrames = 1800;
    private const ulong UiTimeoutMsec = 15000;
    private const string ContractInteractionId = "service_contract_board";

    private protected static StringName StableAnchorId(ControlledQuestEncounterCase testCase) =>
        QuestEncounterIdentity.BuildStableAnchorId(testCase.QuestId);

    private protected WorldMapSettlementRecordData FindControlledContractSettlement(
        WorldRuntimeData worldData
    )
    {
        if (worldData == null || !worldData.HasPlayerStartCoord)
            return null;

        return worldData.Settlements
            .Where(settlement =>
                settlement != null
                && HasInteraction(settlement, ContractInteractionId)
                && IsOutsideStartingAreaCap(settlement, worldData.PlayerStartCoord)
            )
            .OrderBy(settlement =>
                Math.Abs(settlement.Origin.X - worldData.PlayerStartCoord.X)
                + Math.Abs(settlement.Origin.Y - worldData.PlayerStartCoord.Y)
            )
            .ThenBy(settlement => settlement.EntityId, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    private protected static Vector2I ResolveControlledSettlementCoord(
        WorldMapSettlementRecordData settlement
    )
    {
        int width = Math.Max(settlement?.FootprintSize.X ?? 0, 1);
        int height = Math.Max(settlement?.FootprintSize.Y ?? 0, 1);
        return new Vector2I(
            settlement.Origin.X + (width / 2),
            settlement.Origin.Y + height - 1
        );
    }

    private protected RecruitmentMutationResult RecruitControlledCompanion(
        GameSession gameSession,
        GameRuntimeFacade runtime,
        PartyState party
    )
    {
        GameContentCatalog catalog = gameSession.GetContentCatalogTyped();
        IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition> candidates =
            catalog.GetRecruitmentCandidates();
        if (!candidates.TryGetValue("first_companion", out RecruitmentCandidateDefinition candidate))
            return RecruitmentMutationResult.Failure(
                "Controlled fixture requires the production first_companion candidate."
            );

        int instanceSequence = 0;
        return new RecruitmentService().Recruit(
            candidate,
            party,
            gameSession.GetWorldGenerationId(),
            runtime.GetWorldStep(),
            gameSession.GetProgressionIdentityCatalogTyped(),
            gameSession.GetSkillDefinitionsTyped(),
            gameSession.GetProfessionDefsTyped(),
            gameSession.GetItemDefsTyped(),
            () => new StringName($"controlled_quest_gear_{++instanceSequence}")
        );
    }

    private protected void StageControlledPartyGrowth(
        ControlledQuestEncounterCase testCase,
        GameSession gameSession,
        GameRuntimeFacade runtime,
        PartyState party,
        string settlementId
    )
    {
        if (testCase.ControlledWarriorRank <= 0)
            return;

        CharacterManagementModule manager = runtime.GetCharacterManagement();
        StringName leaderId = party.main_character_member_id;
        Test.True(
            leaderId != "" && party.GetMemberState(leaderId) != null,
            "The controlled chapter fixture requires its formally created main character."
        );

        if (testCase.StageWolfAlphaGuardReward)
        {
            PendingCharacterReward guardReward = manager.BuildPendingCharacterReward(
                leaderId,
                "controlled_fixture_tutorial_wolf_alpha_guard",
                "quest",
                "tutorial_wolf_alpha",
                "狼群首领奖励",
                new[]
                {
                    new PendingCharacterRewardEntry
                    {
                        EntryKind = PendingCharacterRewardEntryKind.SkillUnlock,
                        target_id = "warrior_guard",
                        amount = 1,
                    },
                },
                "受控阶段存档：结算已完成的狼群首领任务技能奖励。"
            );
            Test.True(
                guardReward != null,
                "The controlled chapter fixture should materialize the prerequisite alpha quest's guard reward."
            );
            if (guardReward != null)
                manager.ApplyPendingCharacterReward(guardReward);
            Test.True(
                party.GetMemberState(leaderId)?.progression?.GetSkillProgress("warrior_guard")
                    ?.is_learned == true,
                "The controlled chapter fixture should formally learn warrior_guard from the staged alpha quest reward."
            );
        }

        foreach (StringName memberId in party.active_member_ids)
        {
            PartyMemberState member = party.GetMemberState(memberId);
            Test.True(
                member?.progression != null,
                $"Controlled chapter growth requires progression for {memberId}."
            );
            if (member?.progression == null)
                continue;

            string equipmentBefore = DescribeEquipment(member.equipment_state);
            int hpMaxBefore = runtime.GetMemberAttributeSnapshot(memberId)?.GetValue("hp_max") ?? 0;
            IReadOnlyList<StringName> triggers = new StringName[]
            {
                "warrior_heavy_strike",
                "warrior_guard",
                "warrior_shield_bash",
                "warrior_taunt",
            };

            IReadOnlyList<StringName> stagedTriggers = triggers
                .Take(testCase.ControlledWarriorRank)
                .ToArray();
            IReadOnlyList<StringName> requiredLearnedSkills = stagedTriggers
                .Append(new StringName("warrior_shield_bash"))
                .Distinct()
                .Take(Math.Max(testCase.ControlledWarriorRank, 3))
                .ToArray();

            foreach (StringName skillId in requiredLearnedSkills)
            {
                Test.True(
                    gameSession.GetSkillDefinitionsTyped().TryGetValue(
                        skillId,
                        out SkillDefinition requiredSkillDefinition
                    ),
                    $"Controlled chapter growth requires production skill {skillId}."
                );
                Test.True(
                    requiredSkillDefinition?.AttributeRequirements.Count == 0,
                    $"Controlled chapter skill {skillId} should remain learnable without unmet attribute requirements."
                );
                UnitSkillProgress skill = member.progression.GetSkillProgress(skillId);
                if (skill?.is_learned != true)
                {
                    Test.True(
                        manager.LearnSkill(memberId, skillId),
                        $"Controlled chapter growth should formally learn required melee qualification {skillId} for {memberId}."
                    );
                }
            }

            for (int rank = 1; rank <= testCase.ControlledWarriorRank; rank++)
            {
                StringName triggerId = stagedTriggers[rank - 1];
                PendingProfessionChoice offer = TrainUntilWarriorPromotionOffer(
                    manager,
                    gameSession.GetSkillDefinitionsTyped(),
                    member,
                    memberId,
                    triggerId,
                    rank
                );
                UnitSkillProgress mastered = member.progression.GetSkillProgress(triggerId);
                Test.True(
                    offer != null,
                    $"Minimal battle mastery should create the formal warrior rank {rank} offer for {memberId} from {triggerId}."
                );
                if (offer == null)
                    continue;

                CharacterProgressionDelta promoted = manager.PromoteProfession(
                    memberId,
                    "warrior",
                    offer.DefaultSelection
                );
                Test.Eq(
                    promoted.PromotionFailure,
                    PromotionFailureKind.None,
                    $"The formal warrior rank {rank} promotion should succeed for {memberId}."
                );
                GD.Print(
                    $"CONTROLLED_QUEST_FIXTURE_PROMOTION member={memberId} skill={triggerId} skill_level={mastered?.skill_level ?? -1} total_mastery={mastered?.total_mastery_earned ?? -1} rank={member.progression.GetProfessionProgress("warrior")?.rank ?? 0} hp_max={runtime.GetMemberAttributeSnapshot(memberId)?.GetValue("hp_max") ?? -1}"
                );
            }

            Test.Eq(
                member.progression.GetProfessionProgress("warrior")?.rank ?? 0,
                testCase.ControlledWarriorRank,
                $"The controlled chapter fixture should stage {memberId} at warrior rank {testCase.ControlledWarriorRank}."
            );
            Test.True(
                (runtime.GetMemberAttributeSnapshot(memberId)?.GetValue("hp_max") ?? 0) > hpMaxBefore,
                $"Formal warrior growth should increase {memberId}'s HP maximum."
            );
            Test.Eq(
                DescribeEquipment(member.equipment_state),
                equipmentBefore,
                $"Controlled growth should preserve {memberId}'s default equipment."
            );
        }

        using var restPayload = new Godot.Collections.Dictionary
        {
            ["interaction_script_id"] = "service_rest_full",
        };
        SettlementServiceResult rest = runtime._settlement_command_handler.ExecuteSettlementActionTyped(
            settlementId,
            "service:rest_full",
            restPayload
        );
        Test.True(
            rest.Success,
            $"The controlled chapter fixture should restore its formally grown party through the settlement rest service. {rest.Message}"
        );

        foreach (StringName memberId in party.active_member_ids)
        {
            PartyMemberState member = party.GetMemberState(memberId);
            int hpMax = runtime.GetMemberAttributeSnapshot(memberId)?.GetValue("hp_max") ?? -1;
            Test.Eq(
                member?.current_hp ?? -1,
                hpMax,
                $"The controlled chapter fixture should save {memberId} at its formally grown full HP."
            );
            GD.Print(
                $"CONTROLLED_QUEST_FIXTURE_MEMBER member={memberId} character_level={member?.progression?.character_level ?? -1} warrior_rank={member?.progression?.GetProfessionProgress("warrior")?.rank ?? 0} hp={member?.current_hp ?? -1}/{hpMax} guard_learned={member?.progression?.GetSkillProgress("warrior_guard")?.is_learned == true} equipment={DescribeEquipment(member?.equipment_state)}"
            );
        }
    }

    private PendingProfessionChoice TrainUntilWarriorPromotionOffer(
        CharacterManagementModule manager,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        PartyMemberState member,
        StringName memberId,
        StringName triggerId,
        int targetRank
    )
    {
        Test.True(
            skillDefinitions.TryGetValue(triggerId, out SkillDefinition definition),
            $"Controlled chapter growth requires production skill {triggerId}."
        );
        if (definition == null)
            return null;

        int milestone = PromotionEligibilityRules.GetMilestoneLevel(
            definition,
            member.progression
        );
        Test.True(
            milestone > 0,
            $"Controlled chapter growth requires a positive promotion milestone for {triggerId}."
        );

        int masteryMultiplier = 0;
        for (int step = 0; step < milestone + 2; step++)
        {
            PendingProfessionChoice offer = manager
                .GetPromotionOffers(memberId)
                .FirstOrDefault(candidate =>
                    candidate.CandidateProfessionIdsTyped.Contains(new StringName("warrior"))
                    && candidate.DefaultSelection?.GrowthTriggerSkillId == triggerId
                    && candidate.DefaultSelection.TargetRank == targetRank
                );
            if (offer != null)
                return offer;

            UnitSkillProgress before = member.progression.GetSkillProgress(triggerId);
            if (before == null || before.skill_level >= milestone)
                return null;

            if (masteryMultiplier <= 0)
            {
                int probeLevelBefore = before.skill_level;
                int probeMasteryBefore = before.current_mastery;
                int probeTotalBefore = before.total_mastery_earned;
                CharacterProgressionDelta probe = manager.GrantBattleMastery(
                    memberId,
                    triggerId,
                    1
                );
                UnitSkillProgress probed = member.progression.GetSkillProgress(triggerId);
                masteryMultiplier = (probed?.total_mastery_earned ?? probeTotalBefore)
                    - probeTotalBefore;
                Test.True(
                    masteryMultiplier > 0
                        && probe.MasteryChangesTyped.Count == 1
                        && probe.MasteryChangesTyped[0].MasteryAmount == masteryMultiplier,
                    $"A one-point formal mastery probe should reveal {memberId}'s effective multiplier for {triggerId}."
                );
                GD.Print(
                    $"CONTROLLED_QUEST_FIXTURE_MASTERY_PROBE member={memberId} skill={triggerId} input=1 multiplier={masteryMultiplier} level={probeLevelBefore}->{probed?.skill_level ?? -1} current_mastery={probeMasteryBefore}->{probed?.current_mastery ?? -1} total_mastery={probeTotalBefore}->{probed?.total_mastery_earned ?? -1} milestone={milestone}"
                );
                continue;
            }

            int masteryRequired = definition.GetMasteryRequiredForLevel(before.skill_level);
            int missingMastery = masteryRequired - before.current_mastery;
            Test.True(
                missingMastery > 0,
                $"The next production mastery threshold for {triggerId} should have a positive missing amount."
            );
            if (missingMastery <= 0)
                return null;

            int levelBefore = before.skill_level;
            int masteryBefore = before.current_mastery;
            int totalBefore = before.total_mastery_earned;
            int masteryInput = (missingMastery + masteryMultiplier - 1) / masteryMultiplier;
            manager.GrantBattleMastery(memberId, triggerId, masteryInput);
            UnitSkillProgress after = member.progression.GetSkillProgress(triggerId);
            int effectiveGrant = (after?.total_mastery_earned ?? totalBefore) - totalBefore;
            Test.True(
                effectiveGrant >= missingMastery
                    && effectiveGrant - masteryMultiplier < missingMastery,
                $"The mastery input for {memberId}'s {triggerId} should be the smallest base amount that reaches the next threshold."
            );
            Test.True(
                after != null && after.skill_level == levelBefore + 1,
                $"The minimal mastery grant should advance {memberId}'s {triggerId} by exactly one level."
            );
            GD.Print(
                $"CONTROLLED_QUEST_FIXTURE_MASTERY member={memberId} skill={triggerId} input={masteryInput} multiplier={masteryMultiplier} effective_grant={effectiveGrant} level={levelBefore}->{after?.skill_level ?? -1} current_mastery={masteryBefore}->{after?.current_mastery ?? -1} total_mastery={totalBefore}->{after?.total_mastery_earned ?? -1} milestone={milestone}"
            );
        }

        return null;
    }

    private static string DescribeEquipment(EquipmentState equipment)
    {
        if (equipment == null)
            return "<none>";
        return string.Join(
            "|",
            equipment
                .GetEntrySlotIdsTyped()
                .OrderBy(slotId => slotId.ToString(), StringComparer.Ordinal)
                .Select(slotId =>
                    $"{slotId}:{equipment.GetEquippedItemId(slotId)}:{equipment.GetEquippedInstanceId(slotId)}"
                )
        );
    }

    private protected async Task ConfirmControlledSetupRewardsThroughUiAsync(WorldMapSystem worldMap)
    {
        GameRuntimeFacade runtime = worldMap._runtime;
        GD.Print($"CONTROLLED_SETUP_REWARDS modal={runtime.GetActiveModalId()} pending={runtime.GetPendingRewardCount()} coord={runtime.GetPlayerCoord()}");
        await Wait.UntilAsync(
            () => runtime.GetPendingRewardCount() == 0
                || runtime.GetActiveModalId() == "reward"
                || runtime.GetActiveModalId() == "promotion",
            UiMaxFrames, UiTimeoutMsec,
            "formal growth rewards to appear before the controlled quest journey"
        );
        await CompleteKnownPostBattleModalsAsync(worldMap, runtime);
        Test.Eq(runtime.GetPendingRewardCount(), 0, "Controlled preparation must confirm earned rewards through the rendered UI.");
    }

    private protected async Task OpenAndAcceptContractThroughUiAsync(
        WorldMapSystem worldMap,
        ControlledQuestEncounterCase testCase
    )
    {
        GameRuntimeFacade runtime = worldMap._runtime;
        await ConfirmControlledSetupRewardsThroughUiAsync(worldMap);
        await Input.TapKeyAsync(Key.Enter);
        try
        {
            await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "settlement"
                && worldMap.settlement_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "Enter input to open the controlled provider settlement"
            );
        }
        catch (TimeoutException exception)
        {
            await CaptureQuestAsync(worldMap, $"{testCase.ScenarioName}-settlement-entry-failed");
            throw new TimeoutException($"Settlement entry failed: modal={runtime.GetActiveModalId()}, pending={runtime.GetPendingRewardCount()}, coord={runtime.GetPlayerCoord()}, settlement={runtime.GetActiveSettlementId()}, status={runtime.GetStatusText()}", exception);
        }

        Button contractButton = await Wait.UntilValueAsync(
            () =>
                worldMap.settlement_window.services_container
                    ?.GetChildren()
                    .OfType<Button>()
                    .FirstOrDefault(button =>
                        button.Text.Contains("告示书记员", StringComparison.Ordinal)
                    ),
            button => button != null && button.IsVisibleInTree() && !button.Disabled,
            UiMaxFrames,
            UiTimeoutMsec,
            "the rendered contract-board service button"
        );
        try
        {
            await ScrollSettlementServiceIntoViewThroughUiAsync(
                worldMap.settlement_window,
                contractButton
            );
        }
        catch (InvalidOperationException exception)
        {
            string captureError = "";
            try
            {
                await CaptureQuestAsync(
                    worldMap,
                    $"{testCase.ScenarioName}-contract-service-reveal-failed"
                );
            }
            catch (Exception captureException)
            {
                captureError = $"; failure_capture_error={captureException.Message}";
            }
            throw new InvalidOperationException(
                $"{exception.Message}{captureError}",
                exception
            );
        }
        await Input.ClickAsync(contractButton);
        ShopWindow board = worldMap.contract_board_service_modal;
        try
        {
            await Wait.UntilAsync(
                () =>
                    runtime.GetActiveModalId() == "contract_board"
                    && board.IsVisibleInTree()
                    && board.entry_list.ItemCount > 0,
                UiMaxFrames,
                UiTimeoutMsec,
                "the rendered contract board"
            );
        }
        catch (TimeoutException exception)
        {
            string captureError = "";
            try
            {
                await CaptureQuestAsync(
                    worldMap,
                    $"{testCase.ScenarioName}-contract-board-open-failed"
                );
            }
            catch (Exception captureException)
            {
                captureError = $"; failure_capture_error={captureException.Message}";
            }
            IReadOnlyDictionary<string, object> context =
                runtime.GetContractBoardWindowDataSnapshotPlain();
            ScrollContainer servicesScroll =
                worldMap.settlement_window.services_container?.GetParentOrNull<ScrollContainer>();
            string serviceButtons = string.Join(
                " || ",
                worldMap.settlement_window.services_container
                    .GetChildren()
                    .OfType<Button>()
                    .Select(button =>
                        $"{button.Text.Replace('\n', '/')}:disabled={button.Disabled}:rect={button.GetGlobalRect()}"
                    )
            );
            throw new TimeoutException(
                $"Contract-board click did not open the rendered board. modal={runtime.GetActiveModalId()}; board_visible={board?.IsVisibleInTree()}; settlement_visible={worldMap.settlement_window.IsVisibleInTree()}; npc_offer_visible={worldMap.npc_quest_offer_dialog.IsVisibleInTree()}; contract_button_rect={contractButton.GetGlobalRect()}; services_viewport={servicesScroll?.GetGlobalRect()}; context_keys={string.Join(",", context.Keys)}; service_buttons=[{serviceButtons}]; status={runtime.GetStatusText()}{captureError}",
                exception
            );
        }

        int questIndex = Enumerable
            .Range(0, board.entry_list.ItemCount)
            .FirstOrDefault(index =>
                board.entry_list.GetItemText(index).StartsWith(
                    testCase.QuestDisplayName,
                    StringComparison.Ordinal
                )
            );
        Test.True(
            board.entry_list.GetItemText(questIndex).StartsWith(
                testCase.QuestDisplayName,
                StringComparison.Ordinal
            ),
            $"The contract board should render {testCase.QuestDisplayName}."
        );
        await Input.ClickAtAsync(board.entry_list, board.entry_list.GetItemRect(0).GetCenter());
        for (int index = 0; index < questIndex; index++)
            await Input.TapKeyAsync(Key.Down);
        try
        {
            await Wait.UntilAsync(
                () => board.entry_list.GetSelectedItems().Contains(questIndex)
                    && !board.confirm_button.Disabled,
                UiMaxFrames,
                UiTimeoutMsec,
                $"the {testCase.QuestDisplayName} contract action to become clickable"
            );
        }
        catch (TimeoutException exception)
        {
            await CaptureQuestAsync(worldMap, $"{testCase.ScenarioName}-contract-selection-failed");
            throw new TimeoutException(
                $"Contract selection failed: expected_index={questIndex}; selected={string.Join(",", board.entry_list.GetSelectedItems())}; disabled={board.confirm_button.Disabled}; modal={runtime.GetActiveModalId()}; status={runtime.GetStatusText()}",
                exception
            );
        }
        await Input.ClickAsync(board.confirm_button);
        await Wait.UntilAsync(
            () =>
                worldMap._game_session.GetPartyState().HasActiveQuest(testCase.QuestId)
                && runtime.GetActiveModalId() == "contract_board",
            UiMaxFrames,
            UiTimeoutMsec,
            $"the real contract-board action to accept {testCase.QuestDisplayName}"
        );

        await Input.ClickAsync(board.close_button);
        await Wait.UntilAsync(
            () =>
                runtime.GetActiveModalId() == "settlement"
                && worldMap.settlement_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "closing the contract board back to the settlement"
        );
        await Input.ClickAsync(worldMap.settlement_window.close_button);
        await Wait.UntilAsync(
            () => string.IsNullOrEmpty(runtime.GetActiveModalId()),
            UiMaxFrames,
            UiTimeoutMsec,
            "closing the provider settlement back to the world map"
        );
    }

    private protected async Task ScrollSettlementServiceIntoViewThroughUiAsync(
        SettlementWindow settlementWindow,
        Button serviceButton
    )
    {
        ScrollContainer scroll = settlementWindow?.services_container?.GetParentOrNull<ScrollContainer>();
        if (scroll == null)
            throw new InvalidOperationException(
                "The rendered settlement service list has no ScrollContainer."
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
            $"Real scroll input could not reveal the contract-board service. {string.Join(" | ", trace)}"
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

    private protected async Task OpenQuestJournalThroughUiAsync(
        WorldMapSystem worldMap
    )
    {
        await Input.TapKeyAsync(Key.J);
        await Wait.UntilAsync(
            () =>
                worldMap._runtime.GetActiveModalId() == "quest_journal"
                && worldMap.quest_journal_window.IsVisibleInTree(),
            UiMaxFrames,
            UiTimeoutMsec,
            "J input to open the rendered quest journal"
        );
    }

    private protected async Task CloseQuestJournalThroughUiAsync(
        WorldMapSystem worldMap
    )
    {
        await Input.TapKeyAsync(Key.J);
        await Wait.UntilAsync(
            () =>
                string.IsNullOrEmpty(worldMap._runtime.GetActiveModalId())
                && !worldMap.quest_journal_window.Visible,
            UiMaxFrames,
            UiTimeoutMsec,
            "J input to close the rendered quest journal"
        );
    }

    private protected async Task CaptureQuestAsync(Node node, string stem)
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
        string projectPrefix = Path.TrimEndingDirectorySeparator(projectDirectory)
            + Path.DirectorySeparatorChar;
        if (
            string.Equals(
                Path.TrimEndingDirectorySeparator(captureDirectory),
                Path.TrimEndingDirectorySeparator(projectDirectory),
                comparison
            )
            || captureDirectory.StartsWith(projectPrefix, comparison)
        )
        {
            throw new InvalidOperationException(
                "MAGIC_QUEST_CAPTURE_DIR must remain outside the repository."
            );
        }

        Directory.CreateDirectory(captureDirectory);
        await Wait.FramesAsync(3);
        Image image = node.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(
            captureDirectory,
            $"{stem}-{image.GetWidth()}x{image.GetHeight()}.png"
        );
        Error error = image.SavePng(path);
        if (error != Error.Ok)
            throw new IOException($"Failed to save quest E2E screenshot {path}: {error}.");
        GD.Print($"QUEST_E2E_SCREENSHOT={path}");
    }

    private static bool HasInteraction(
        WorldMapSettlementRecordData settlement,
        string interactionId
    )
    {
        Dictionary<string, object> snapshot = settlement.BuildSaveSnapshotPlain();
        if (
            !snapshot.TryGetValue("available_services", out object rawServices)
            || rawServices is not IEnumerable<object> services
        )
        {
            return false;
        }

        foreach (object rawService in services)
        {
            if (
                rawService is IReadOnlyDictionary<string, object> service
                && service.TryGetValue("interaction_script_id", out object rawInteraction)
                && string.Equals(
                    rawInteraction?.ToString(),
                    interactionId,
                    StringComparison.Ordinal
                )
            )
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsOutsideStartingAreaCap(
        WorldMapSettlementRecordData settlement,
        Vector2I playerStart
    )
    {
        Vector2I coord = ResolveControlledSettlementCoord(settlement);
        return Math.Abs(coord.X - playerStart.X) >= 100
            || Math.Abs(coord.Y - playerStart.Y) >= 100;
    }
}
