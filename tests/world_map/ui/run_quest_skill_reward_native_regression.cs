using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

/// <summary>
/// Controlled native quest-reward fixture. It uses the production test world, quest content,
/// protagonist, reward window, input dispatch, battle projection, and save pipeline. The quest
/// journal is advanced to completed first-blood and wolf-alpha objectives as explicit fixture preconditions;
/// this runner does not claim to replay the natural tutorial battles.
/// </summary>
public partial class run_quest_skill_reward_native_regression : LifecycleTestSceneTree
{
    private static readonly StringName FirstBloodQuestId = "tutorial_first_blood";
    private static readonly StringName FirstBloodObjectiveId = "defeat_wolves";
    private static readonly StringName WolfAlphaQuestId = "tutorial_wolf_alpha";
    private static readonly StringName WolfAlphaObjectiveId = "defeat_alpha";
    private static readonly StringName ProtagonistId = "player_sword_01";
    private static readonly StringName HeavyStrikeSkillId = "warrior_heavy_strike";
    private static readonly StringName GuardSkillId = "warrior_guard";
    private static readonly StringName VillageChiefProviderId = "npc_village_chief";
    private static readonly StringName OldHunterProviderId = "npc_old_hunter";

    private readonly TestHarness _test = new();
    private readonly E2eWait _wait;
    private readonly E2eInputDriver _input;

    public run_quest_skill_reward_native_regression()
    {
        _wait = new E2eWait(this);
        _input = new E2eInputDriver(this, _wait);
    }

    public override void _Initialize()
    {
        RunAfterProcessStartup(RunAsync);
    }

    private async void RunAsync()
    {
        WorldMapSystem world = null;
        GameSession session = null;
        GameSession reloadedSession = null;
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);

            session = Root.GetNode<GameSession>("GameSession");
            _test.Eq(
                session.CreateNewSave("test"),
                (int)Error.Ok,
                "应创建使用生产 test generation 的隔离新存档。"
            );

            world = GD.Load<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(world);
            await _wait.UntilAsync(
                () =>
                    world._runtime != null
                    && world.character_reward_window != null
                    && world.settlement_window != null
                    && world.npc_quest_offer_dialog != null,
                180,
                "production world, settlement, NPC offer, and mastery reward scene readiness"
            );

            GameRuntimeFacade runtime = world._runtime;
            PartyState party = runtime.GetPartyState();
            QuestDefinition firstBloodQuest = RequireProductionFirstBloodQuest(session);
            QuestDefinition wolfAlphaQuest = RequireProductionWolfAlphaQuest(session);
            PartyMemberState protagonist = party.GetMemberState(ProtagonistId);
            _test.True(protagonist != null, "生产新档应包含真实主角 player_sword_01。");
            _test.Eq(
                party.main_character_member_id,
                ProtagonistId,
                "生产新档的正式主角应为 player_sword_01。"
            );
            _test.False(
                IsGuardLearned(protagonist),
                "生产新档主角在领取狼群首领奖励前不应已经学会格挡。"
            );

            WorldMapSettlementRecordData villageChiefSettlement = FindProviderSettlement(
                runtime,
                VillageChiefProviderId,
                out string villageTemplateId
            );
            _test.True(villageChiefSettlement != null, "生产 test 世界应生成包含村长的据点。");
            if (villageChiefSettlement == null)
                return;
            _test.Eq(
                villageTemplateId,
                "template_village",
                "村长应位于初阵白名单中的生产村庄模板。"
            );
            _test.True(
                QuestListingScopeRules.IsListed(
                    firstBloodQuest,
                    session.GetWorldGenerationId(),
                    new StringName(villageTemplateId)
                ),
                "受控夹具必须实际满足 first_blood 的生产地域与据点 scope。"
            );

            SeedClaimableFirstBloodFixture(
                runtime,
                party,
                firstBloodQuest,
                villageChiefSettlement
            );
            int firstBloodFixtureFlush = runtime.FlushCanonicalRuntimeState(
                "test.quest_skill_reward.first_blood_claimable_fixture"
            );
            _test.Eq(
                firstBloodFixtureFlush,
                (int)Error.Ok,
                "受控初阵待领取夹具应先通过正式存档边界落盘。"
            );

            UnitSkillProgress heavyStrikeBefore = GetHeavyStrikeProgress(party);
            _test.True(
                heavyStrikeBefore != null,
                "生产新档主角应拥有 warrior_heavy_strike 的进度。"
            );
            int masteryBeforeFirstBlood = heavyStrikeBefore?.total_mastery_earned ?? -1;
            int expectedFirstBloodMasteryGain = ResolveExpectedMasteryGain(
                runtime.GetCharacterManagement(),
                session.GetTraitDefsTyped(),
                protagonist,
                80
            );
            _test.Eq(
                expectedFirstBloodMasteryGain,
                160,
                "普通人类主角应把初阵基础 80 熟练度按人类多才结算为 160。"
            );
            int goldBeforeFirstBlood = party.GetGold();

            world.RenderFromRuntime(true);
            await OpenVillageChiefThroughUiAsync(world, runtime);
            _test.Eq(
                runtime.GetActiveNpcQuestOfferData()?.SelectedQuestId ?? "",
                FirstBloodQuestId.ToString(),
                "村长真实 NPC 面板应选中待领取的初阵。"
            );
            _test.Eq(
                world.npc_quest_offer_dialog.accept_button.Text,
                "谢谢。",
                "村长真实 NPC 面板应显示领奖操作。"
            );

            await _input.ClickAsync(world.npc_quest_offer_dialog.accept_button);
            await _wait.UntilAsync(
                () =>
                    runtime.GetPartyState().HasCompletedQuest(FirstBloodQuestId)
                    && runtime.GetActiveModalKind() == RuntimeModalKind.NpcQuestOffer,
                180,
                "real village-chief claim for tutorial_first_blood"
            );
            party = runtime.GetPartyState();
            _test.Eq(
                party.GetGold(),
                goldBeforeFirstBlood + 50,
                "通过真实村长领奖应发放初阵 50 金币。"
            );
            _test.Eq(runtime.GetPendingRewardCount(), 1, "初阵领奖应排入唯一一项角色奖励。");
            PendingCharacterReward firstBloodReward = party.pending_character_rewards.Single();
            _test.Eq(
                firstBloodReward.member_id,
                party.main_character_member_id,
                "初阵熟练度奖励应发给正式主角。"
            );
            PendingCharacterRewardEntry firstBloodEntry = firstBloodReward.entries.Single();
            _test.Eq(
                firstBloodEntry.entry_type,
                new StringName("skill_mastery"),
                "初阵角色奖励应保持技能熟练度类型。"
            );
            _test.Eq(
                firstBloodEntry.target_id,
                HeavyStrikeSkillId,
                "初阵角色奖励应指向 warrior_heavy_strike。"
            );
            _test.Eq(firstBloodEntry.amount, 80, "初阵待确认奖励应保持基础熟练度 80。");
            _test.Eq(
                GetHeavyStrikeProgress(party)?.total_mastery_earned ?? -1,
                masteryBeforeFirstBlood,
                "初阵熟练度必须等待奖励面板确认，不能在 NPC 领奖时提前生效。"
            );

            await _input.ClickAsync(world.npc_quest_offer_dialog.return_button);
            await _wait.UntilAsync(
                () =>
                    runtime.GetActiveModalKind() == RuntimeModalKind.Settlement
                    && world.settlement_window.IsVisibleInTree(),
                180,
                "return from the completed village-chief conversation"
            );
            await _input.ClickAsync(world.settlement_window.close_button);
            await _wait.UntilAsync(
                () =>
                    runtime.GetActiveModalKind() == RuntimeModalKind.Reward
                    && world.character_reward_window.IsVisibleInTree()
                    && !world.character_reward_window.GetNode<Button>("%ConfirmButton").Disabled,
                180,
                "production first-blood mastery reward window"
            );

            RichTextLabel firstBloodDetails = world.character_reward_window.GetNode<RichTextLabel>(
                "CenterContainer/Panel/MarginContainer/Content/Body/DetailsLabel"
            );
            _test.True(
                firstBloodDetails.Text.Contains("80", StringComparison.Ordinal)
                    && firstBloodDetails.Text.Contains("重击", StringComparison.Ordinal),
                "初阵奖励面板应显示基础 80 点重击熟练度。"
            );
            await CaptureAsync(world, "quest-first-blood-mastery-reward.png");

            Button firstBloodConfirm = world.character_reward_window.GetNode<Button>(
                "%ConfirmButton"
            );
            await _input.ClickAsync(firstBloodConfirm);
            await _wait.UntilAsync(
                () =>
                    runtime.GetPendingRewardCount() == 0
                    && !world.character_reward_window.Visible
                    && (
                        GetHeavyStrikeProgress(runtime.GetPartyState())?.total_mastery_earned ?? -1
                    ) == masteryBeforeFirstBlood + expectedFirstBloodMasteryGain,
                180,
                "real first-blood reward confirmation and mastery settlement"
            );
            party = runtime.GetPartyState();
            int masteryAfterFirstBlood =
                GetHeavyStrikeProgress(party)?.total_mastery_earned ?? -1;
            _test.Eq(runtime.GetPendingRewardCount(), 0, "初阵真实确认后角色奖励队列应清空。");

            WorldMapSettlementRecordData oldHunterSettlement = FindProviderSettlement(
                runtime,
                OldHunterProviderId,
                out string settlementTemplateId
            );
            _test.True(oldHunterSettlement != null, "生产 test 世界应生成包含老猎人的据点。");
            if (oldHunterSettlement == null)
                return;
            _test.Eq(
                settlementTemplateId,
                "template_village",
                "老猎人应位于任务白名单中的生产村庄模板。"
            );
            _test.True(
                QuestListingScopeRules.IsListed(
                    wolfAlphaQuest,
                    session.GetWorldGenerationId(),
                    new StringName(settlementTemplateId)
                ),
                "受控夹具必须实际满足 wolf_alpha 的生产地域与据点 scope。"
            );

            SeedClaimableWolfAlphaFixture(runtime, party, wolfAlphaQuest, oldHunterSettlement);
            int baselineFlush = runtime.FlushCanonicalRuntimeState(
                "test.quest_skill_reward.claimable_fixture"
            );
            _test.Eq(
                baselineFlush,
                (int)Error.Ok,
                "受控待领取任务夹具应先通过正式存档边界落盘。"
            );

            int goldBeforeClaim = party.GetGold();
            RuntimeCommandResult claim = runtime.CommandClaimQuestTyped(WolfAlphaQuestId);
            _test.True(claim.Ok, $"在真实老猎人据点应能领取生产任务奖励：{claim.Message}");
            _test.Eq(party.GetGold(), goldBeforeClaim + 150, "生产 wolf_alpha 应奖励 150 金币。");
            _test.True(
                party.HasCompletedQuest(WolfAlphaQuestId),
                "领取后 wolf_alpha 应进入已领奖任务历史。"
            );
            _test.Eq(runtime.GetPendingRewardCount(), 1, "领奖应排入唯一一项角色技能奖励。");
            _test.False(
                IsGuardLearned(party.GetMemberState(ProtagonistId)),
                "技能奖励必须等待生产奖励面板确认，不能在领奖时提前生效。"
            );

            runtime.SetRuntimeActiveModalKind(RuntimeModalKind.None);
            _test.True(
                runtime.PresentPendingRewardIfReady(),
                "待确认技能奖励应进入正式 reward modal。"
            );
            world.RenderFromRuntime(true);
            await _wait.UntilAsync(
                () =>
                    world.character_reward_window.IsVisibleInTree()
                    && !world.character_reward_window.GetNode<Button>("%ConfirmButton").Disabled,
                180,
                "production mastery reward window"
            );

            RichTextLabel details = world.character_reward_window.GetNode<RichTextLabel>(
                "CenterContainer/Panel/MarginContainer/Content/Body/DetailsLabel"
            );
            _test.True(
                details.Text.Contains("解锁技能", StringComparison.Ordinal)
                    && details.Text.Contains("格挡", StringComparison.Ordinal),
                "生产奖励面板应向玩家显示“解锁技能：格挡”。"
            );
            await CaptureAsync(world, "quest-wolf-alpha-skill-reward.png");

            Button confirmButton = world.character_reward_window.GetNode<Button>(
                "%ConfirmButton"
            );
            await _input.ClickAsync(confirmButton);
            await _wait.UntilAsync(
                () =>
                    runtime.GetPendingRewardCount() == 0
                    && !world.character_reward_window.Visible
                    && IsGuardLearned(runtime.GetPartyState().GetMemberState(ProtagonistId)),
                180,
                "real reward-window confirmation and skill settlement"
            );

            party = runtime.GetPartyState();
            int finalGold = party.GetGold();
            _test.Eq(runtime.GetPendingRewardCount(), 0, "真实确认后技能奖励队列应清空。");
            _test.True(
                IsGuardLearned(party.GetMemberState(ProtagonistId)),
                "真实确认按钮应令主角学会 warrior_guard。"
            );

            IReadOnlyList<BattleUnitState> allyUnits =
                runtime.GetBattleRuntime()._unit_factory.BuildAllyUnits(
                    party,
                    new GDictionary()
                );
            BattleUnitState protagonistUnit = allyUnits.Single(
                unit => unit.source_member_id == ProtagonistId
            );
            _test.True(
                protagonistUnit.KnowsActiveSkill(GuardSkillId)
                    && protagonistUnit.GetKnownActiveSkillIdsTyped().Contains(GuardSkillId),
                "BattleUnitFactory 应把已学会的格挡投影为当前可用主动技能。"
            );

            string saveId = session.GetActiveSaveId();
            await DisposeProductionWorldAsync(world);
            world = null;

            reloadedSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
                "QuestSkillRewardReloadSession"
            );
            _test.Eq(
                reloadedSession.LoadSave(saveId),
                (int)Error.Ok,
                "生产场景释放后，新会话应能正常回读奖励确认后的存档。"
            );
            PartyState restoredParty = reloadedSession.GetPartyState();
            _test.Eq(
                restoredParty.GetGold(),
                finalGold,
                "存档回读后初阵与狼群首领的金币奖励应保持。"
            );
            _test.True(
                restoredParty.HasCompletedQuest(FirstBloodQuestId),
                "存档回读后 first_blood 仍应保持已领奖。"
            );
            _test.Eq(
                GetHeavyStrikeProgress(restoredParty)?.total_mastery_earned ?? -1,
                masteryAfterFirstBlood,
                "存档回读后主角应保有初阵实际结算的重击熟练度。"
            );
            _test.True(
                IsGuardLearned(restoredParty.GetMemberState(ProtagonistId)),
                "存档回读后主角仍应保有 warrior_guard。"
            );
            _test.Eq(
                restoredParty.pending_character_rewards.Count,
                0,
                "存档回读后已确认奖励不得重新进入队列。"
            );
            _test.True(
                restoredParty.HasCompletedQuest(WolfAlphaQuestId),
                "存档回读后 wolf_alpha 仍应保持已领奖。"
            );
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            await _input.ReleaseAllAsync();
            reloadedSession?.Dispose();
            if (world != null)
                await DisposeProductionWorldAsync(world);
            if (session != null)
            {
                int clearError = session.ClearPersistedGame();
                _test.Eq(clearError, (int)Error.Ok, "应清理技能奖励原生回归的隔离存档。");
            }
            RequestTestExit(_test.Finish("Quest skill reward native regression"));
        }
    }

    private async Task DisposeProductionWorldAsync(WorldMapSystem world)
    {
        if (world == null || !GodotObject.IsInstanceValid(world))
            return;
        world.QueueFree();
        await _wait.FramesAsync(2);
        _test.False(
            GodotObject.IsInstanceValid(world),
            "存档回读前应完成生产 world_map 场景释放，避免旧 runtime 在新会话之后回写。"
        );
    }

    private QuestDefinition RequireProductionFirstBloodQuest(GameSession session)
    {
        IReadOnlyDictionary<StringName, QuestDefinition> quests = session.GetQuestDefsTyped();
        _test.True(
            quests.TryGetValue(FirstBloodQuestId, out QuestDefinition quest),
            "生产内容应包含 tutorial_first_blood。"
        );
        if (quest == null)
            throw new InvalidOperationException("Missing production tutorial_first_blood quest.");

        _test.Eq(quest.ProviderKind, new StringName("npc"), "first_blood 应由 NPC 发布。");
        _test.Eq(
            quest.ProviderInteractionId,
            VillageChiefProviderId,
            "first_blood 的生产发布者应为村长。"
        );
        QuestRewardDefinition goldReward = quest.Rewards.Single(
            reward => reward.RewardKind == QuestRewardKind.Gold
        );
        QuestRewardDefinition characterReward = quest.Rewards.Single(
            reward => reward.RewardKind == QuestRewardKind.PendingCharacterReward
        );
        _test.Eq(goldReward.GoldAmount, 50, "first_blood 生产金币奖励应固定为 50。");
        _test.Eq(
            characterReward.PendingRewardMemberId,
            ProtagonistId,
            "初阵技能奖励应发给真实主角。"
        );
        QuestPendingRewardEntryDefinition entry = characterReward.PendingRewardEntries.Single();
        _test.Eq(entry.EntryType, new StringName("skill_mastery"), "初阵角色奖励应为技能熟练度。");
        _test.Eq(entry.TargetId, HeavyStrikeSkillId, "初阵应奖励 warrior_heavy_strike 熟练度。");
        _test.Eq(entry.Amount, 80, "初阵基础熟练度奖励应为 80。");
        return quest;
    }

    private QuestDefinition RequireProductionWolfAlphaQuest(GameSession session)
    {
        IReadOnlyDictionary<StringName, QuestDefinition> quests = session.GetQuestDefsTyped();
        _test.True(
            quests.TryGetValue(WolfAlphaQuestId, out QuestDefinition quest),
            "生产内容应包含 tutorial_wolf_alpha。"
        );
        if (quest == null)
            throw new InvalidOperationException("Missing production tutorial_wolf_alpha quest.");

        _test.Eq(quest.ProviderKind, new StringName("npc"), "wolf_alpha 应由 NPC 发布。");
        _test.Eq(
            quest.ProviderInteractionId,
            OldHunterProviderId,
            "wolf_alpha 的生产发布者应为老猎人。"
        );
        _test.True(
            quest.AcceptRequirements.Any(
                requirement =>
                    requirement.RequirementType == "quest_completed"
                    && requirement.QuestId == FirstBloodQuestId
            ),
            "wolf_alpha 应保留完成 tutorial_first_blood 的既有前置。"
        );

        QuestRewardDefinition goldReward = quest.Rewards.Single(
            reward => reward.RewardKind == QuestRewardKind.Gold
        );
        QuestRewardDefinition characterReward = quest.Rewards.Single(
            reward => reward.RewardKind == QuestRewardKind.PendingCharacterReward
        );
        _test.Eq(goldReward.GoldAmount, 150, "wolf_alpha 生产金币奖励应固定为 150。");
        _test.Eq(
            characterReward.PendingRewardMemberId,
            ProtagonistId,
            "技能奖励应发给真实主角。"
        );
        QuestPendingRewardEntryDefinition entry = characterReward.PendingRewardEntries.Single();
        _test.Eq(entry.EntryType, new StringName("skill_unlock"), "角色奖励应为技能解锁。");
        _test.Eq(entry.TargetId, GuardSkillId, "wolf_alpha 应解锁 warrior_guard。");
        _test.Eq(entry.Amount, 1, "warrior_guard 解锁量应为 1。");
        return quest;
    }

    private void SeedClaimableFirstBloodFixture(
        GameRuntimeFacade runtime,
        PartyState party,
        QuestDefinition quest,
        WorldMapSettlementRecordData settlement
    )
    {
        QuestObjectiveDefinition objective = quest.Objectives.Single(
            candidate => candidate.ObjectiveId == FirstBloodObjectiveId
        );
        var claimable = new QuestState { quest_id = FirstBloodQuestId };
        claimable.MarkAccepted(runtime.GetWorldStep());
        _test.Eq(
            claimable.RecordObjectiveProgress(
                objective.ObjectiveId,
                objective.TargetValue,
                objective.TargetValue
            ),
            objective.TargetValue,
            "受控初阵夹具应明确填满生产三狼目标。"
        );
        claimable.MarkCompleted(runtime.GetWorldStep());
        _test.True(
            party.SetClaimableQuestState(claimable),
            "受控初阵夹具应把 first_blood 置为待领取。"
        );

        PlaceAtProviderSettlement(runtime, settlement);
    }

    private void SeedClaimableWolfAlphaFixture(
        GameRuntimeFacade runtime,
        PartyState party,
        QuestDefinition quest,
        WorldMapSettlementRecordData settlement
    )
    {
        // Explicit fixture shortcut: only the alpha battle is treated as already completed.
        // The opening prerequisite comes from the prior real village-chief claim; scope, alpha
        // reward materialization, UI confirmation, projection, and save round-trip stay production.
        _test.True(
            party.HasCompletedQuest(FirstBloodQuestId),
            "狼群首领夹具应沿用先前通过真实村长 UI 领取的 tutorial_first_blood 前置。"
        );
        QuestObjectiveDefinition objective = quest.Objectives.Single(
            candidate => candidate.ObjectiveId == WolfAlphaObjectiveId
        );
        var claimable = new QuestState { quest_id = WolfAlphaQuestId };
        claimable.MarkAccepted(runtime.GetWorldStep());
        _test.Eq(
            claimable.RecordObjectiveProgress(
                objective.ObjectiveId,
                objective.TargetValue,
                objective.TargetValue
            ),
            objective.TargetValue,
            "受控前置夹具应明确填满生产 wolf_alpha 目标。"
        );
        claimable.MarkCompleted(runtime.GetWorldStep());
        _test.True(
            party.SetClaimableQuestState(claimable),
            "受控前置夹具应把 wolf_alpha 置为待领取。"
        );

        PlaceAtProviderSettlement(runtime, settlement);
    }

    private static void PlaceAtProviderSettlement(
        GameRuntimeFacade runtime,
        WorldMapSettlementRecordData settlement
    )
    {
        runtime.ClearSettlementEntryContext();
        runtime.SetPlayerCoord(settlement.Origin);
        runtime.SetSelectedCoord(settlement.Origin);
        runtime.SetActiveSettlementId(settlement.SettlementId);
        runtime.SetRuntimeActiveModalKind(RuntimeModalKind.None);
    }

    private async Task OpenVillageChiefThroughUiAsync(
        WorldMapSystem world,
        GameRuntimeFacade runtime
    )
    {
        if (runtime.GetActiveModalKind() != RuntimeModalKind.Settlement)
            await _input.TapKeyAsync(Key.Enter);
        await _wait.UntilAsync(
            () =>
                runtime.GetActiveModalKind() == RuntimeModalKind.Settlement
                && world.settlement_window.IsVisibleInTree(),
            180,
            "Enter input to open the production starting village"
        );

        Button chiefButton = await _wait.UntilValueAsync(
            () => FindVillageChiefButton(world.settlement_window),
            button => button != null && button.IsVisibleInTree() && !button.Disabled,
            180,
            "the production village-chief service button"
        );
        await _input.ClickAsync(chiefButton);
        await _wait.UntilAsync(
            () =>
                runtime.GetActiveModalKind() == RuntimeModalKind.NpcQuestOffer
                && world.npc_quest_offer_dialog.IsVisibleInTree()
                && world.npc_quest_offer_dialog.accept_button.IsVisibleInTree(),
            180,
            "the production village-chief quest dialog"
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

    private static WorldMapSettlementRecordData FindProviderSettlement(
        GameRuntimeFacade runtime,
        StringName providerId,
        out string templateId
    )
    {
        templateId = "";
        foreach (
            WorldMapSettlementRecordData settlement in
                runtime.GetActiveWorldRuntimeData()?.Settlements
                ?? Array.Empty<WorldMapSettlementRecordData>()
        )
        {
            Dictionary<string, object> snapshot = settlement.BuildSaveSnapshotPlain();
            if (!HasProvider(snapshot, providerId))
                continue;
            templateId = ReadPlainString(snapshot, "template_id");
            return settlement;
        }
        return null;
    }

    private static bool HasProvider(
        IReadOnlyDictionary<string, object> settlement,
        StringName providerId
    )
    {
        if (
            settlement == null
            || !settlement.TryGetValue("available_services", out object servicesValue)
            || servicesValue is not IEnumerable<object> services
        )
            return false;
        foreach (object serviceValue in services)
        {
            if (
                serviceValue is IReadOnlyDictionary<string, object> service
                && ReadPlainString(service, "interaction_script_id") == providerId.ToString()
            )
                return true;
        }
        return false;
    }

    private static string ReadPlainString(
        IReadOnlyDictionary<string, object> values,
        string key
    ) =>
        values != null && values.TryGetValue(key, out object value) && value is string text
            ? text
            : "";

    private static bool IsGuardLearned(PartyMemberState member) =>
        member?.progression?.GetSkillProgress(GuardSkillId)?.is_learned == true;

    private static UnitSkillProgress GetHeavyStrikeProgress(PartyState party) =>
        party?.GetMemberState(ProtagonistId)?.progression?.GetSkillProgress(HeavyStrikeSkillId);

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

    private async Task CaptureAsync(WorldMapSystem world, string fileName)
    {
        if (DisplayServer.GetName() == "headless")
            return;
        string configuredDirectory = OS.GetEnvironment("MAGIC_QUEST_CAPTURE_DIR").Trim();
        if (configuredDirectory.Length == 0)
            return;
        if (!Path.IsPathFullyQualified(configuredDirectory))
            throw new InvalidOperationException(
                "MAGIC_QUEST_CAPTURE_DIR must be an absolute path."
            );

        string captureDirectory = Path.GetFullPath(configuredDirectory);
        string projectDirectory = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        string projectPrefix =
            projectDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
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
        using Image image = world.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(captureDirectory, fileName);
        _test.Eq(image.SavePng(path), Error.Ok, "应保存生产任务奖励面板原生截图。");
        ConsoleProcessOutput.WriteStandard($"QUEST_SKILL_REWARD_SCREENSHOT={path}");
    }
}
