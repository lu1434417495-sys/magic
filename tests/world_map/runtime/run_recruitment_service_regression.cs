using System;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_recruitment_service_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(
                content.RecruitmentCandidates.TryGetValue(
                    "first_companion",
                    out RecruitmentCandidateDefinition candidate
                ),
                "正式招募目录应投影首名稳定候选人。"
            );
            if (candidate == null)
                return;

            TestCandidateUsesCharacterCreationAttributeScale(candidate);
            TestWindowPresentation(content, candidate);
            TestArrivalPolicyRejectsRemoteAndMovedAwayRequests();
            TestActiveRosterRecruitmentAndSaveRoundTrip(content, candidate);
            TestReserveRosterRecruitment(content, candidate);
            TestInsufficientGoldLeavesPartyUntouched(content, candidate);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Recruitment service regression"));
        }
    }

    private void TestCandidateUsesCharacterCreationAttributeScale(
        RecruitmentCandidateDefinition candidate
    )
    {
        string[] attributeIds =
        {
            "strength",
            "agility",
            "constitution",
            "perception",
            "intelligence",
            "willpower",
        };
        int total = 0;
        foreach (string attributeId in attributeIds)
        {
            _test.True(
                candidate.BaseAttributes.TryGetValue(attributeId, out int value),
                $"生产候选人应配置基础属性 {attributeId}。"
            );
            _test.True(
                value >= 4 && value <= 14,
                $"生产候选人 {attributeId} 应处于建卡共享 ROLL 的 4–14 原始分数范围。"
            );
            total += value;
        }
        _test.True(
            total >= 48 && total <= 60,
            "生产候选人六项原始分数总值应保持在均值约9的正常新手尺度。"
        );
        _test.True(
            candidate.BaseAttributes["strength"] >= 10
                && candidate.BaseAttributes["constitution"] >= 10,
            "前排剑士的力量与体质应略高于建卡均值，但不采用极端高值。"
        );
    }

    private void TestArrivalPolicyRejectsRemoteAndMovedAwayRequests()
    {
        Vector2I settlementOrigin = new(10, 10);
        Vector2I footprintSize = new(2, 2);
        var remoteSnapshot = new SettlementEntryRuntimeSnapshot(
            new Vector2I(10, 10),
            false,
            new Vector2I(-1, -1),
            new Vector2I(-1, -1)
        );
        _test.False(
            RecruitmentAccessPolicy.IsActuallyAtSettlement(
                settlementOrigin,
                footprintSize,
                Vector2I.Zero,
                remoteSnapshot.IsActive,
                remoteSnapshot.TargetCoord
            ),
            "仅看见并远程打开据点时不得伪造招募。"
        );

        var enteredSnapshot = new SettlementEntryRuntimeSnapshot(
            new Vector2I(10, 10),
            true,
            new Vector2I(9, 10),
            new Vector2I(10, 10)
        );
        _test.True(
            RecruitmentAccessPolicy.IsActuallyAtSettlement(
                settlementOrigin,
                footprintSize,
                new Vector2I(9, 10),
                enteredSnapshot.IsActive,
                enteredSnapshot.TargetCoord
            ),
            "实际踏入据点触发的 entry target 应允许打开招募。"
        );

        var movedAwaySnapshot = new SettlementEntryRuntimeSnapshot(
            new Vector2I(20, 20),
            false,
            new Vector2I(-1, -1),
            new Vector2I(-1, -1)
        );
        _test.False(
            RecruitmentAccessPolicy.IsActuallyAtSettlement(
                settlementOrigin,
                footprintSize,
                new Vector2I(20, 20),
                movedAwaySnapshot.IsActive,
                movedAwaySnapshot.TargetCoord
            ),
            "打开招募后移出据点再确认时必须拒绝。"
        );
    }

    private void TestWindowPresentation(
        ContentSnapshot content,
        RecruitmentCandidateDefinition candidate
    )
    {
        PartyState party = BuildParty(79, 1);
        var service = new RecruitmentService();
        SettlementServiceMetadata metadata = service.BuildServiceMetadata(
            content.RecruitmentCandidates,
            party,
            "ashen_intersection"
        );
        _test.True(
            metadata.IsEnabled,
            "金币不足时招募入口仍应可打开，玩家需要先看到候选条件。"
        );

        SettlementServiceWindowData window = service.BuildWindowData(
            "graystone_city_01",
            "service:recruitment",
            "灰石城",
            "tavern",
            "城市酒馆",
            "npc_tavern_recruiter",
            "佣兵联络人",
            "招募",
            "",
            content.RecruitmentCandidates,
            party,
            "ashen_intersection",
            content.Skills,
            content.Items
        );
        _test.Eq(window.PanelKind, SettlementPanelKind.Recruitment, "招募窗口应使用独立 typed panel kind。");
        _test.Eq(window.Entries.Count, 1, "当前生产配置应稳定展示单名候选人。");
        SettlementServiceWindowEntryData entry = window.Entries[0];
        _test.False(entry.IsEnabled, "金币不足时确认招募应禁用。");
        _test.True(entry.DetailsText.Contains("重击"), "候选详情应展示可用技能。");
        _test.True(entry.DetailsText.Contains("钢制长剑"), "候选详情应展示随身武器。");
        _test.True(entry.Selection is SettlementRecruitmentSelectionData, "候选行应携带 typed 招募选择。");
        _test.Eq(
            ((SettlementRecruitmentSelectionData)entry.Selection).CandidateId,
            candidate.CandidateId,
            "typed 招募选择应指向生产候选人。"
        );
    }

    private void TestActiveRosterRecruitmentAndSaveRoundTrip(
        ContentSnapshot content,
        RecruitmentCandidateDefinition candidate
    )
    {
        PartyState party = BuildParty(100, 1);
        int nextEquipmentId = 0;
        RecruitmentMutationResult result = Recruit(
            content,
            candidate,
            party,
            () => new StringName($"eq_recruitment_{++nextEquipmentId}")
        );

        _test.True(result.Success, $"金币充足时应完成招募。message={result.Message}");
        _test.Eq(party.GetGold(), 20, "招募应只扣除配置的 80 金币。");
        _test.True(result.AssignedToActiveRoster, "上阵未满四人时新队友应直接上阵。");
        _test.True(party.active_member_ids.Contains(candidate.MemberId), "新队友应加入上阵名单。");
        PartyMemberState member = party.GetMemberState(candidate.MemberId);
        _test.True(member != null, "招募应创建完整队员状态。");
        _test.True(
            member?.progression?.GetSkillProgress("warrior_heavy_strike")?.is_learned == true,
            "新队友携带的重击应处于已学会状态。"
        );
        _test.Eq(
            member?.equipment_state?.GetEquippedItemId("main_hand") ?? new StringName(""),
            new StringName("steel_longsword"),
            "新队友的主手长剑应真实装备。"
        );
        _test.Eq(
            member?.equipment_state?.GetEquippedItemId("body") ?? new StringName(""),
            new StringName("leather_jerkin"),
            "新队友的皮甲应真实装备。"
        );
        _test.True(member?.current_hp > 0, "新队友应完成出生生命值初始化并可立即战斗。");
        AttributeSourceContext creationContext =
            CharacterCreationService.BuildCreationAttributeContext(
                member,
                content.IdentityCatalog
            );
        CharacterHealthGrowthContext health =
            CharacterHealthGrowthRules.ResolveContext(creationContext);
        _test.Eq(
            CharacterCreationService.CalculateInitialHpMax(health),
            14,
            "人类1d8与体质10应按共享建卡公式生成14点出生基础生命。"
        );
        var attributeService = new AttributeService();
        attributeService.SetupContext(creationContext);
        _test.Eq(
            member?.current_hp ?? 0,
            attributeService.GetTotalValue("hp_max"),
            "新队友当前生命应包含自由民出身修正并等于身份管线的最终生命上限。"
        );
        _test.Eq(member?.current_hp ?? 0, 16, "自由民 +2 生命后，新队友应以16点生命入队。");

        using (var manager = new CharacterManagementModule())
        {
            manager.setup(
                party,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                null,
                content.IdentityCatalog
            );
            var battleRuntime = new BattleRuntimeModule();
            try
            {
                battleRuntime.setup(
                    manager,
                    content.Skills,
                    item_defs: content.Items,
                    trait_defs: content.Traits
                );
                var battleUnits = battleRuntime._unit_factory.BuildAllyUnits(
                    party,
                    new GDictionary()
                );
                _test.Eq(battleUnits.Count, 2, "战斗工厂应投影主角与新队友两名上阵单位。");
                BattleUnitState companionUnit = battleUnits.SingleOrDefault(
                    value => value.source_member_id == candidate.MemberId
                );
                _test.True(companionUnit != null, "战斗投影应包含新招募队友。");
                _test.True(
                    companionUnit != null
                        && companionUnit.GetKnownActiveSkillsViewTyped()
                            .Contains("warrior_heavy_strike"),
                    "战斗装备需求过滤后，新队友仍应能使用重击。"
                );
                _test.Eq(
                    companionUnit?.GetEquipmentView()?.GetEquippedItemId("main_hand")
                        ?? new StringName(""),
                    new StringName("steel_longsword"),
                    "战斗投影应携带新队友的钢制长剑。"
                );
                _test.Eq(
                    companionUnit?.GetEquipmentView()?.GetEquippedItemId("body")
                        ?? new StringName(""),
                    new StringName("leather_jerkin"),
                    "战斗投影应携带新队友的皮革短甲。"
                );
            }
            finally
            {
                battleRuntime.dispose();
            }
        }

        int goldBeforeDuplicate = party.GetGold();
        RecruitmentMutationResult duplicate = Recruit(
            content,
            candidate,
            party,
            () => new StringName("eq_duplicate_should_not_allocate")
        );
        _test.False(duplicate.Success, "同一稳定候选人不得重复招募。");
        _test.Eq(party.GetGold(), goldBeforeDuplicate, "重复招募失败不得扣款。");
        _test.Eq(
            party.GetMemberStates().FindAll(value => value.member_id == candidate.MemberId).Count,
            1,
            "重复招募失败不得创建第二份队员状态。"
        );

        using GodotProjectionLease<GDictionary> partyLease =
            party.ToDictionaryLease("RecruitmentService.SaveRoundTrip");
        PartyState restored = PartyState.FromDictionary(partyLease.Value);
        PartyMemberState restoredMember = restored?.GetMemberState(candidate.MemberId);
        _test.True(restoredMember != null, "招募队友应随队伍存档恢复。");
        _test.Eq(restored?.GetGold() ?? -1, 20, "存档恢复后应保留招募扣款。");
        _test.True(
            restored?.active_member_ids.Contains(candidate.MemberId) == true,
            "存档恢复后应保留新队友上阵位置。"
        );
        _test.Eq(
            restoredMember?.equipment_state?.GetEquippedItemId("main_hand")
                ?? new StringName(""),
            new StringName("steel_longsword"),
            "存档恢复后应保留新队友装备。"
        );
    }

    private void TestReserveRosterRecruitment(
        ContentSnapshot content,
        RecruitmentCandidateDefinition candidate
    )
    {
        PartyState party = BuildParty(100, PartyRosterRules.MaxActiveMemberCount);
        int nextEquipmentId = 0;
        RecruitmentMutationResult result = Recruit(
            content,
            candidate,
            party,
            () => new StringName($"eq_recruitment_reserve_{++nextEquipmentId}")
        );
        _test.True(result.Success, "上阵已满时仍应允许招募。");
        _test.False(result.AssignedToActiveRoster, "上阵已满时新队友应进入替补。");
        _test.True(party.reserve_member_ids.Contains(candidate.MemberId), "新队友应加入替补名单。");
        _test.False(party.active_member_ids.Contains(candidate.MemberId), "替补队友不得同时出现在上阵名单。");
    }

    private void TestInsufficientGoldLeavesPartyUntouched(
        ContentSnapshot content,
        RecruitmentCandidateDefinition candidate
    )
    {
        PartyState party = BuildParty(79, 1);
        int allocatorCalls = 0;
        RecruitmentMutationResult result = Recruit(
            content,
            candidate,
            party,
            () =>
            {
                allocatorCalls++;
                return new StringName("eq_unexpected");
            }
        );
        _test.False(result.Success, "金币不足时招募应失败。");
        _test.Eq(party.GetGold(), 79, "金币不足失败不得改变金币。");
        _test.False(party.HasMemberState(candidate.MemberId), "金币不足失败不得写入队员。");
        _test.Eq(allocatorCalls, 0, "金币不足应在创建装备实例前失败。");
    }

    private static RecruitmentMutationResult Recruit(
        ContentSnapshot content,
        RecruitmentCandidateDefinition candidate,
        PartyState party,
        Func<StringName> equipmentIdAllocator
    ) => new RecruitmentService().Recruit(
        candidate,
        party,
        "ashen_intersection",
        0,
        content.IdentityCatalog,
        content.Skills,
        content.Professions,
        content.Items,
        equipmentIdAllocator
    );

    private static PartyState BuildParty(int gold, int activeCount)
    {
        var party = new PartyState();
        party.SetGold(gold);
        for (int index = 0; index < activeCount; index++)
        {
            StringName memberId = new($"fixture_member_{index + 1}");
            party.SetMemberState(
                new PartyMemberState
                {
                    member_id = memberId,
                    display_name = $"Fixture {index + 1}",
                    progression = new UnitProgress
                    {
                        unit_id = memberId,
                        display_name = $"Fixture {index + 1}",
                        unit_base_attributes = new UnitBaseAttributes(),
                    },
                }
            );
            party.active_member_ids.Add(memberId);
        }
        party.leader_member_id = party.active_member_ids[0];
        party.main_character_member_id = party.active_member_ids[0];
        return party;
    }
}
