using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_party_management_window_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene PartyManagementWindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/party_management_window.tscn"
    );

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private async void Run()
    {
        try
        {
            await TestWindowUsesBoundedReadableSize();
            await TestWindowSnapshotIsDetached();
            await TestRefreshPreservesSelectionAndScroll();
            await TestExplicitRefreshReadsSameDetachedView();
            await TestSynchronousSnapshotRestoresRejectedRoster();
            await TestLeaderToReserveEmitsRosterBeforeLeader();
            await TestMemberDetailsTolerateMissingSkillAndOccupiedSlots();
            await TestMemberDetailsUseSkillDefinitionSnapshot();
            await TestMemberDetailsUseInjectedCharacterManagementSnapshot();
            await TestEquipmentTabRendersRealGearSetProgress();
            await TestEquipmentTabShowsDragonScaleGrantedActionUsage();
            await TestEquipmentTabShowsMandatoryGearSetPieces();
            await TestEquipmentTabMultiSetMixedWearingCompactAndOrdered();
            await TestEquipmentTabOutOfBattleUnequipSignal();
        }
        catch (System.Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Party management window regression"));
        }
    }

    private async Task TestEquipmentTabRendersRealGearSetProgress()
    {
        PartyManagementWindow window = await CreateWindow();
        var manager = new CharacterManagementModule();
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(
                content.GearSets.TryGetValue(
                    new StringName("phoenix_rebirth_set"),
                    out GearSetDefinition phoenixSet
                ),
                "正式内容快照应包含凤凰重生套装。"
            );
            if (phoenixSet == null)
                return;

            PartyState partyState = BuildPartyState(new[] { new StringName("hero") });
            PartyMemberState hero = partyState.GetMemberState("hero");
            for (int index = 0; index < 5; index++)
            {
                StringName itemId = phoenixSet.MemberItemIds[index];
                _test.True(
                    content.Items.TryGetValue(itemId, out ItemDefinition itemDefinition),
                    $"正式内容快照应包含凤凰成员 {itemId}。"
                );
                if (itemDefinition == null)
                    continue;
                List<StringName> allowedSlots = itemDefinition.GetEquipmentSlotIdsTyped();
                _test.True(allowedSlots.Count > 0, $"凤凰成员 {itemId} 应声明装备槽位。");
                if (allowedSlots.Count == 0)
                    continue;
                StringName entrySlotId = allowedSlots[0];
                bool equipped = hero.equipment_state.SetEquippedEntry(
                    entrySlotId,
                    itemId,
                    itemDefinition.GetFinalOccupiedSlotIdsTyped(entrySlotId),
                    EquipmentInstanceState.CreateInstance(
                        itemId,
                        new StringName($"eq_party_window_phoenix_{index}")
                    )
                );
                _test.True(equipped, $"测试应能把凤凰成员 {itemId} 装入 {entrySlotId}。");
            }

            manager.setup(
                partyState,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                () => new StringName("eq_party_window_unused"),
                content.IdentityCatalog,
                content.GearSets
            );
            window.SetItemDefs(content.Items);
            window.SetTraitDefs(content.Traits);
            window.ShowParty(PartyManagementViewBuilder.Capture(partyState, manager));
            await ProcessFrames(1);
            _test.True(window.SelectMember("hero"), "测试应能选中装备五件凤凰的成员。");
            await ProcessFrames(1);

            string equipmentText = window.equipment_label.Text;
            _test.True(equipmentText.Contains("套装进度"), "战外装备页应展示套装进度区块。");
            _test.True(equipmentText.Contains("凤凰重生"), "战外装备页应展示套装名称。");
            _test.True(equipmentText.Contains("5/10件"), "战外装备页应展示当前五件与总十件。");
            _test.True(
                equipmentText.Contains("不灭心火") && equipmentText.Contains("已激活"),
                "战外装备页应展示五件阈值已激活。"
            );
            _test.True(
                equipmentText.Contains("余烬展翼") && equipmentText.Contains("未激活"),
                "战外装备页应展示下一档七件阈值尚未激活。"
            );
        }
        finally
        {
            await DisposeNode(window);
            manager.Dispose();
        }
    }

    private async Task TestEquipmentTabShowsDragonScaleGrantedActionUsage()
    {
        PartyManagementWindow window = await CreateWindow();
        var manager = new CharacterManagementModule();
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(
                content.GearSets.TryGetValue(
                    new StringName("dragon_scale_set"),
                    out GearSetDefinition dragonScaleSet
                ),
                "正式内容快照应包含龙鳞铠甲套装。"
            );
            if (dragonScaleSet == null)
                return;

            PartyState partyState = BuildPartyState(new[] { new StringName("hero") });
            PartyMemberState hero = partyState.GetMemberState("hero");
            EquipDragonScalePieces(hero, content, new[] { 0, 1, 2, 3 }, "eq_party_window_dragon");

            manager.setup(
                partyState,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                () => new StringName("eq_party_window_unused"),
                content.IdentityCatalog,
                content.GearSets
            );
            window.SetItemDefs(content.Items);
            window.SetTraitDefs(content.Traits);
            window.SetSkillDefinitions(content.Skills);
            window.ShowParty(
                PartyManagementViewBuilder.Capture(
                    partyState,
                    manager,
                    worldStep: 27,
                    equipmentAbilityBindings: content.EquipmentAbilityBindings
                )
            );
            await ProcessFrames(1);
            _test.True(window.SelectMember("hero"), "测试应能选中装备四件龙鳞的成员。");
            await ProcessFrames(1);

            string equipmentText = window.equipment_label.Text;
            _test.True(equipmentText.Contains("龙鳞铠甲"), "战外装备页应展示龙鳞铠甲套装名。");
            _test.True(equipmentText.Contains("4/4件"), "战外装备页应展示四件已满。");
            _test.True(
                equipmentText.Contains("技能「龙血沸腾」："),
                "四件激活时战外装备页应展示龙血沸腾 granted action。"
            );
            _test.True(
                equipmentText.Contains("今日剩余 1/1 次"),
                "未使用时战外装备页应无需窗口回调即从 detached view 展示龙血沸腾今日剩余 1/1 次。"
            );

            EquipmentInstanceState anchor = hero.equipment_state.GetEquippedInstance("head");
            _test.True(anchor != null, "龙鳞头盔锚点实例应已装备。");
            anchor?.ability_usage_periods.Add(
                new EquipmentAbilityUsagePeriodState
                {
                    AbilityId = "grant.dragon_scale.oath.dragon_blood_boil",
                    PeriodKind = "per_world_day",
                    PeriodIndex = 1,
                    UsedCount = 1,
                }
            );
            // Detached view isolation: mutating live state without recapturing must not alter rendered text.
            window.RefreshView();
            await ProcessFrames(1);
            _test.True(
                window.equipment_label.Text.Contains("今日剩余 1/1 次")
                    && !window.equipment_label.Text.Contains("今日剩余 0/1 次"),
                "未重新 Capture 前修改 live 使用记录不得影响已脱离视图的渲染结果。"
            );

            window.SetPartyView(
                PartyManagementViewBuilder.Capture(
                    partyState,
                    manager,
                    worldStep: 27,
                    equipmentAbilityBindings: content.EquipmentAbilityBindings
                )
            );
            window.SelectMember("hero");
            await ProcessFrames(1);

            equipmentText = window.equipment_label.Text;
            _test.True(
                equipmentText.Contains("今日剩余 0/1 次"),
                "当日已用后重新 Capture，战外装备页应展示龙血沸腾剩余 0/1 次。"
            );
            _test.True(
                equipmentText.Contains("次数已用完"),
                "当日已用后战外装备页应展示龙血沸腾 disabled reason。"
            );
            _test.False(
                equipmentText.Contains("equipment_skill_")
                    || equipmentText.Contains("usage_exhausted")
                    || equipmentText.Contains("cooldown_active"),
                "战外装备页不得泄露英文原始 disabled reason。"
            );

            // Recapturing on a later world day refreshes daily allowance via capture-time worldStep.
            window.SetPartyView(
                PartyManagementViewBuilder.Capture(
                    partyState,
                    manager,
                    worldStep: 45,
                    equipmentAbilityBindings: content.EquipmentAbilityBindings
                )
            );
            window.SelectMember("hero");
            await ProcessFrames(1);
            _test.True(
                window.equipment_label.Text.Contains("今日剩余 1/1 次"),
                "跨世界日重新 Capture 后，战外装备页应按新 worldStep 恢复今日剩余 1/1 次。"
            );

            PartyState twoPieceParty = BuildPartyState(new[] { new StringName("hero") });
            PartyMemberState twoPieceHero = twoPieceParty.GetMemberState("hero");
            EquipDragonScalePieces(twoPieceHero, content, new[] { 0, 1 }, "eq_party_window_dragon_two");
            manager.Dispose();
            manager = new CharacterManagementModule();
            manager.setup(
                twoPieceParty,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                () => new StringName("eq_party_window_unused"),
                content.IdentityCatalog,
                content.GearSets
            );
            window.ShowParty(
                PartyManagementViewBuilder.Capture(
                    twoPieceParty,
                    manager,
                    worldStep: 27,
                    equipmentAbilityBindings: content.EquipmentAbilityBindings
                )
            );
            await ProcessFrames(1);
            _test.True(window.SelectMember("hero"), "测试应能选中装备两件龙鳞的成员。");
            await ProcessFrames(1);

            equipmentText = window.equipment_label.Text;
            _test.True(equipmentText.Contains("2/4件"), "两件时战外装备页应展示 2/4 件。");
            _test.True(
                equipmentText.Contains("屠龙者之誓") && equipmentText.Contains("未激活"),
                "两件时战外装备页应展示四件阈值未激活。"
            );
            _test.False(
                equipmentText.Contains("技能「龙血沸腾」："),
                "两件时战外装备页不得展示四件阈值的龙血沸腾 granted action。"
            );
        }
        finally
        {
            await DisposeNode(window);
            manager.Dispose();
        }
    }

    private async Task TestEquipmentTabShowsMandatoryGearSetPieces()
    {
        PartyManagementWindow window = await CreateWindow();
        var manager = new CharacterManagementModule();
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(
                content.GearSets.TryGetValue(
                    new StringName("plague_doctor_set"),
                    out GearSetDefinition plagueSet
                ),
                "正式内容快照应包含瘟疫医生套装。"
            );
            if (plagueSet == null)
                return;

            StringName mandatoryItemId = new("acc_plague_doctor_trinket");
            _test.True(
                content.Items.TryGetValue(mandatoryItemId, out ItemDefinition mandatoryItem),
                "正式内容快照应包含瘟疫医生必需件。"
            );
            if (mandatoryItem == null)
                return;
            string mandatoryName = mandatoryItem.DisplayName;

            // (a) 5 pieces equipped WITHOUT the mandatory trinket -> 5-piece threshold inactive with missing mandatory notice.
            PartyState partyState = BuildPartyState(new[] { new StringName("hero") });
            PartyMemberState hero = partyState.GetMemberState("hero");
            EquipGearSetPiecesByIndexes(
                hero,
                content,
                plagueSet,
                new[] { 0, 1, 2, 3, 4 },
                "eq_party_window_plague_missing"
            );

            manager.setup(
                partyState,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                () => new StringName("eq_party_window_unused"),
                content.IdentityCatalog,
                content.GearSets
            );
            window.SetItemDefs(content.Items);
            window.SetTraitDefs(content.Traits);
            window.SetSkillDefinitions(content.Skills);
            window.ShowParty(
                PartyManagementViewBuilder.Capture(
                    partyState,
                    manager,
                    worldStep: 27,
                    equipmentAbilityBindings: content.EquipmentAbilityBindings
                )
            );
            await ProcessFrames(1);
            _test.True(window.SelectMember("hero"), "测试应能选中装备五件瘟疫医生（缺必需件）的成员。");
            await ProcessFrames(1);

            string missingText = window.equipment_label.Text;
            _test.True(missingText.Contains("5/10件"), "五件瘟疫医生应展示 5/10件。");
            _test.True(
                missingText.Contains("[未激活] 5件 · 医者之触"),
                "满足件数但缺必需件时，五件阈值应显示为未激活。"
            );
            _test.True(
                missingText.Contains($"缺少必需件：{mandatoryName}"),
                "满足件数但缺必需件时，应明确提示缺少必需件名称。"
            );
            _test.False(
                missingText.Contains("还差 0 件"),
                "满足件数但缺必需件时不得显示“还差 0 件”。"
            );

            // (b) Replace cloak (index 4) with mandatory trinket (index 8) -> 5-piece threshold activates.
            StringName cloakSlot = content.Items[plagueSet.MemberItemIds[4]].GetEquipmentSlotIdsTyped()[0];
            hero.equipment_state.ClearSlot(cloakSlot);
            EquipGearSetPiecesByIndexes(
                hero,
                content,
                plagueSet,
                new[] { 8 },
                "eq_party_window_plague_mandatory"
            );
            window.SetPartyView(
                PartyManagementViewBuilder.Capture(
                    partyState,
                    manager,
                    worldStep: 27,
                    equipmentAbilityBindings: content.EquipmentAbilityBindings
                )
            );
            window.SelectMember("hero");
            await ProcessFrames(1);

            string activeText = window.equipment_label.Text;
            _test.True(
                activeText.Contains("[已激活][/color] [b][color=#e8e0cf]5件 · 医者之触[/color][/b]"),
                "佩戴必需件后，五件阈值应切换为已激活。"
            );
            _test.True(
                activeText.Contains($"必需：{mandatoryName}"),
                "已激活的带必需件阈值应展示“必需：...”标注。"
            );
            _test.False(
                activeText.Contains("缺少必需件："),
                "必需件在位时不得再提示缺少必需件。"
            );
        }
        finally
        {
            await DisposeNode(window);
            manager.Dispose();
        }
    }

    private async Task TestEquipmentTabMultiSetMixedWearingCompactAndOrdered()
    {
        PartyManagementWindow window = await CreateWindow();
        var manager = new CharacterManagementModule();
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            GearSetDefinition dragonSet = null;
            GearSetDefinition phoenixSet = null;
            GearSetDefinition plagueSet = null;
            _test.True(
                content.GearSets.TryGetValue(new StringName("dragon_scale_set"), out dragonSet)
                    && content.GearSets.TryGetValue(new StringName("phoenix_rebirth_set"), out phoenixSet)
                    && content.GearSets.TryGetValue(new StringName("plague_doctor_set"), out plagueSet),
                "正式内容快照应包含多套装混穿测试所需的全部套装。"
            );
            if (dragonSet == null || phoenixSet == null || plagueSet == null)
                return;

            PartyState partyState = BuildPartyState(new[] { new StringName("hero") });
            PartyMemberState hero = partyState.GetMemberState("hero");
            // Active set: 2 pieces of dragon_scale_set (head, body)
            EquipGearSetPiecesByIndexes(hero, content, dragonSet, new[] { 0, 1 }, "eq_multi_dragon");
            // Inactive mixed-wear set 1: 1 piece of phoenix_rebirth_set in a free slot
            _test.True(
                EquipFirstFreeSlotPiece(hero, content, phoenixSet, "eq_multi_phoenix"),
                "应能在空闲槽位装备 1 件凤凰重生套装散件。"
            );
            // Inactive mixed-wear set 2: 1 piece of plague_doctor_set in a free slot
            _test.True(
                EquipFirstFreeSlotPiece(hero, content, plagueSet, "eq_multi_plague"),
                "应能在空闲槽位装备 1 件瘟疫医生套装散件。"
            );

            manager.setup(
                partyState,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                () => new StringName("eq_party_window_unused"),
                content.IdentityCatalog,
                content.GearSets
            );
            window.SetItemDefs(content.Items);
            window.SetTraitDefs(content.Traits);
            window.SetSkillDefinitions(content.Skills);
            window.ShowParty(
                PartyManagementViewBuilder.Capture(
                    partyState,
                    manager,
                    worldStep: 27,
                    equipmentAbilityBindings: content.EquipmentAbilityBindings
                )
            );
            await ProcessFrames(1);
            _test.True(window.SelectMember("hero"), "测试应能选中混穿三套装备的成员。");
            await ProcessFrames(1);

            string equipmentText = window.equipment_label.Text;
            int detailIndex = equipmentText.IndexOf("装备明细", System.StringComparison.Ordinal);
            _test.True(detailIndex > 0, "多套装混穿时装备页应包含套装进度与装备明细分区。");
            string gearSetSection = detailIndex > 0 ? equipmentText[..detailIndex] : equipmentText;

            int dragonIdx = gearSetSection.IndexOf("龙鳞铠甲", System.StringComparison.Ordinal);
            int phoenixIdx = gearSetSection.IndexOf("凤凰重生", System.StringComparison.Ordinal);
            int plagueIdx = gearSetSection.IndexOf("乌鸦面具·瘟疫医生", System.StringComparison.Ordinal);
            _test.True(
                dragonIdx >= 0 && phoenixIdx > dragonIdx && plagueIdx > dragonIdx,
                "已激活套装（龙鳞铠甲）必须排在未激活混穿散件套装之前。"
            );
            _test.True(
                gearSetSection.Contains("[color=#7fd18b][已激活][/color]")
                    && gearSetSection.Contains("[color=#6b7385][未激活]"),
                "[已激活] 与 [未激活] 应使用明显区分的配色（#7fd18b vs #6b7385）。"
            );
            _test.True(
                gearSetSection.Contains("另有 ") && gearSetSection.Contains(" 档高阶效果"),
                "未激活单件套装应折叠高阶档位并展示“另有 N 档高阶效果”。"
            );
            _test.False(
                gearSetSection.Contains("毒伤减半，医学检定+3") || gearSetSection.Contains("定向感染"),
                "未激活散件套装不得展开倾倒完整多档描述。"
            );
            _test.True(
                gearSetSection.Length < 1200,
                $"三套混穿时套装进度区应保持紧凑（<1200 字符），实际长度={gearSetSection.Length}。"
            );
            _test.False(
                gearSetSection.Contains("ⓘ"),
                "套装进度区不得包含多余的 ⓘ 符号。"
            );
            _test.False(
                equipmentText.Contains("equipment_skill_")
                    || equipmentText.Contains("usage_exhausted")
                    || equipmentText.Contains("cooldown_active"),
                "装备页不得泄露英文原始状态键。"
            );
        }
        finally
        {
            await DisposeNode(window);
            manager.Dispose();
        }
    }

    private async Task TestEquipmentTabOutOfBattleUnequipSignal()
    {
        PartyManagementWindow window = await CreateWindow();
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            PartyState partyState = BuildPartyState(new[] { new StringName("hero") });
            PartyMemberState hero = partyState.GetMemberState("hero");
            EquipDragonScalePieces(hero, content, new[] { 0 }, "eq_party_window_unequip");

            StringName receivedMemberId = "";
            StringName receivedSlotId = "";
            int signalCount = 0;
            window.unequip_requested += (memberId, slotId) =>
            {
                signalCount++;
                receivedMemberId = memberId;
                receivedSlotId = slotId;
            };

            window.SetItemDefs(content.Items);
            window.SetTraitDefs(content.Traits);
            window.ShowParty(PartyManagementViewBuilder.Capture(partyState));
            await ProcessFrames(1);
            _test.True(window.SelectMember("hero"), "测试应能选中带装备的成员。");
            await ProcessFrames(1);

            string equipmentText = window.equipment_label.Text;
            _test.True(
                equipmentText.Contains("[url=unequip:head]"),
                "已装备槽位卡片应渲染 [url=unequip:<slotId>] 卸下链接。"
            );

            window.equipment_label.EmitSignal(RichTextLabel.SignalName.MetaClicked, "unequip:head");
            await ProcessFrames(1);

            _test.Eq(signalCount, 1, "点击装备卡片卸下链接应发出一次 unequip_requested 信号。");
            _test.Eq(receivedMemberId, new StringName("hero"), "unequip_requested 应携带当前选中成员 ID。");
            _test.Eq(receivedSlotId, new StringName("head"), "unequip_requested 应携带被点击装备的槽位 ID。");
        }
        finally
        {
            await DisposeNode(window);
        }
    }

    private void EquipGearSetPiecesByIndexes(
        PartyMemberState member,
        ContentSnapshot content,
        GearSetDefinition gearSet,
        IReadOnlyList<int> memberIndexes,
        string instanceLabel
    )
    {
        if (member == null || gearSet == null)
            return;
        foreach (int index in memberIndexes)
        {
            StringName itemId = gearSet.MemberItemIds[index];
            if (!content.Items.TryGetValue(itemId, out ItemDefinition itemDefinition))
                continue;
            List<StringName> allowedSlots = itemDefinition.GetEquipmentSlotIdsTyped();
            if (allowedSlots.Count == 0)
                continue;
            StringName entrySlotId = allowedSlots[0];
            bool equipped = member.equipment_state.SetEquippedEntry(
                entrySlotId,
                itemId,
                itemDefinition.GetFinalOccupiedSlotIdsTyped(entrySlotId),
                EquipmentInstanceState.CreateInstance(
                    itemId,
                    new StringName($"{instanceLabel}_{index}")
                )
            );
            _test.True(equipped, $"测试应能将 {itemId} 装入 {entrySlotId}。");
        }
    }

    private static bool EquipFirstFreeSlotPiece(
        PartyMemberState member,
        ContentSnapshot content,
        GearSetDefinition gearSet,
        string instanceId
    )
    {
        if (member == null || gearSet == null)
            return false;
        foreach (StringName itemId in gearSet.MemberItemIds)
        {
            if (!content.Items.TryGetValue(itemId, out ItemDefinition itemDefinition))
                continue;
            foreach (StringName slotId in itemDefinition.GetEquipmentSlotIdsTyped())
            {
                if (member.equipment_state.GetEquippedItemId(slotId) != (StringName)"")
                    continue;
                if (
                    member.equipment_state.SetEquippedEntry(
                        slotId,
                        itemId,
                        itemDefinition.GetFinalOccupiedSlotIdsTyped(slotId),
                        EquipmentInstanceState.CreateInstance(itemId, new StringName(instanceId))
                    )
                )
                    return true;
            }
        }
        return false;
    }

    private void EquipDragonScalePieces(
        PartyMemberState member,
        ContentSnapshot content,
        IReadOnlyList<int> memberIndexes,
        string instanceLabel
    )
    {
        content.GearSets.TryGetValue(
            new StringName("dragon_scale_set"),
            out GearSetDefinition dragonScaleSet
        );
        if (member == null || dragonScaleSet == null)
            return;
        foreach (int index in memberIndexes)
        {
            StringName itemId = dragonScaleSet.MemberItemIds[index];
            if (!content.Items.TryGetValue(itemId, out ItemDefinition itemDefinition))
                continue;
            List<StringName> allowedSlots = itemDefinition.GetEquipmentSlotIdsTyped();
            if (allowedSlots.Count == 0)
                continue;
            StringName entrySlotId = allowedSlots[0];
            member.equipment_state.SetEquippedEntry(
                entrySlotId,
                itemId,
                itemDefinition.GetFinalOccupiedSlotIdsTyped(entrySlotId),
                EquipmentInstanceState.CreateInstance(
                    itemId,
                    new StringName($"{instanceLabel}_{index}")
                )
            );
        }
    }

    private async Task TestWindowUsesBoundedReadableSize()
    {
        Root.Size = new Vector2I(1920, 1080);
        PartyManagementWindow window = await CreateWindow(new Vector2(1920, 1080));
        window.ShowParty(PartyManagementViewBuilder.Capture(BuildPartyState(new[] { new StringName("hero") })));
        await ProcessFrames(1);

        Control panel = window.GetNode<Control>("%Panel");
        AssertVector2Near(panel.CustomMinimumSize, new Vector2(1360, 850), 0.1f, "大屏下应扩大详情区并限制文本行宽。");
        _test.True(window.GetNodeOrNull("CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/概览/OverviewLabel") != null, "概览应在右侧详情标签页内。");
        _test.True(window.GetNodeOrNull("CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/属性/AttributesLabel") != null, "属性标签页应保留。");
        _test.True(window.GetNodeOrNull("CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/装备/EquipmentLabel") != null, "装备标签页应保留。");
        _test.True(window.GetNodeOrNull("CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/技能/SkillsLabel") != null, "技能标签页应保留。");
        _test.True(window.GetNodeOrNull("CenterContainer/Panel/MarginContainer/Content/Body/DetailsTabs/职业/ProfessionsLabel") != null, "职业标签页应保留。");

        await DisposeNode(window);

        Root.Size = new Vector2I(1000, 700);
        window = await CreateWindow(new Vector2(1000, 700));
        window.ShowParty(PartyManagementViewBuilder.Capture(BuildPartyState(new[] { new StringName("hero") })));
        await ProcessFrames(1);

        panel = window.GetNode<Control>("%Panel");
        AssertVector2Near(panel.CustomMinimumSize, new Vector2(860, 574), 0.1f, "小窗口下队伍管理窗口应保留安全边距。");
        _test.True(panel.CustomMinimumSize.X <= 1000.0f - 96.0f, "保底宽度不应超过横向安全区域。");
        _test.True(panel.CustomMinimumSize.Y <= 700.0f - 60.0f, "保底高度不应超过纵向安全区域。");

        await DisposeNode(window);
        Root.Size = new Vector2I(1280, 720);
    }

    private async Task TestWindowSnapshotIsDetached()
    {
        PartyManagementWindow window = await CreateWindow();
        try
        {
            PartyState party = BuildPartyState(new[] { new StringName("hero") });
            PartyMemberState hero = party.GetMemberState("hero");
            hero.display_name = "snapshot-before";
            party.active_member_ids.Add("");
            PartyManagementViewData view = PartyManagementViewBuilder.Capture(party);
            _test.Eq(view.ActiveMemberIds.Count, 1,
                "The presentation boundary must preserve the existing empty-ID filtering.");
            _test.False(ReferenceEquals(view.Members["hero"].DetachedMember, hero),
                "A presentation snapshot must not retain a canonical party member.");
            _test.False(ReferenceEquals(view.Members["hero"].DetachedMember.progression, hero.progression),
                "A presentation snapshot must detach nested progression state.");
            _test.False(ReferenceEquals(view.Members["hero"].DetachedMember.equipment_state, hero.equipment_state),
                "A presentation snapshot must detach nested equipment state.");
            window.ShowParty(view);
            window.SelectMember("hero");
            hero.display_name = "canonical-after";
            window.RefreshView();
            _test.True(window.title_label.Text.Contains("snapshot-before"),
                "Rendering an existing snapshot must not read later canonical mutations.");
            view.Members["hero"].DetachedMember.display_name = "presentation-only";
            _test.Eq(hero.display_name, "canonical-after",
                "Mutating detached presentation data must not mutate the canonical member.");
            window.SetPartyView(PartyManagementViewBuilder.Capture(party));
            window.SelectMember("hero");
            _test.True(window.title_label.Text.Contains("canonical-after"),
                "Publishing a fresh snapshot must update the displayed member.");
        }
        finally
        {
            await DisposeNode(window);
        }
    }

    private async Task TestRefreshPreservesSelectionAndScroll()
    {
        PartyManagementWindow window = await CreateWindow();
        try
        {
            PartyState party = BuildPartyState(new[] { new StringName("hero"), new StringName("ally") });
            for (int index = 0; index < 30; index++)
            {
                StringName id = new($"reserve_{index}");
                party.SetMemberState(MakeMember(id, id.ToString()));
                party.reserve_member_ids.Add(id);
                party.GetMemberState("ally").progression.SetSkillProgress(new UnitSkillProgress
                {
                    skill_id = new StringName($"missing_skill_{index}"), is_learned = true, skill_level = 1,
                });
            }
            window.ShowParty(PartyManagementViewBuilder.Capture(party), "ally");
            _test.Eq(window.GetSelectedMemberId(), new StringName("ally"),
                "An explicit selection must be applied during the initial publication.");
            TabContainer tabs = window.GetNode<TabContainer>("%DetailsTabs");
            ScrollContainer skillsScroll = window.skills_label.GetParent<ScrollContainer>();
            tabs.CurrentTab = skillsScroll.GetIndex();
            await ProcessFrames(3);
            skillsScroll.ScrollVertical = 80;
            window.reserve_list.GetVScrollBar().Value = 60;
            await ProcessFrames(2);
            int detailScroll = skillsScroll.ScrollVertical;
            double listScroll = window.reserve_list.GetVScrollBar().Value;
            _test.True(detailScroll > 0 && listScroll > 0, "The fixture must have scrollable details and reserve members.");
            window.ShowParty(PartyManagementViewBuilder.Capture(party));
            await ProcessFrames(2);
            _test.Eq(window.GetSelectedMemberId(), new StringName("ally"),
                "Publishing the same roster must preserve a valid member selection.");
            _test.Eq(tabs.CurrentTab, skillsScroll.GetIndex(), "Publication must preserve the active details tab.");
            _test.Eq(skillsScroll.ScrollVertical, detailScroll, "Refreshing the same member must preserve details scrolling.");
            _test.True(System.Math.Abs(window.reserve_list.GetVScrollBar().Value - listScroll) < 1,
                "Updating unchanged roster rows must preserve list scrolling.");
            window.SelectMember("ally");
            await ProcessFrames(1);
            _test.Eq(skillsScroll.ScrollVertical, detailScroll, "Selecting the current member must preserve details scrolling.");
            window.ShowParty(PartyManagementViewBuilder.Capture(BuildPartyState(new[] { new StringName("hero") })));
            _test.Eq(window.GetSelectedMemberId(), new StringName("hero"),
                "Removing the selected member must choose the first remaining valid member.");
            _test.True(window.move_to_reserve_button.Disabled, "The last active member cannot move to reserve.");
        }
        finally { await DisposeNode(window); }
    }

    private async Task TestExplicitRefreshReadsSameDetachedView()
    {
        PartyManagementWindow window = await CreateWindow();
        try
        {
            PartyManagementViewData view = PartyManagementViewBuilder.Capture(
                BuildPartyState(new[] { new StringName("hero") }));
            window.ShowParty(view);
            view.Members["hero"].DetachedMember.display_name = "same-view-published";
            window.SetPartyView(view);
            _test.True(window.title_label.Text.Contains("same-view-published"),
                "Publishing the same detached view instance must still refresh changed facts.");
            view.Members["hero"].DetachedMember.display_name = "same-view-refreshed";
            view.Members["hero"].DetachedMember.current_hp = 17;
            window.RefreshView();
            _test.True(window.title_label.Text.Contains("same-view-refreshed"),
                "An explicit refresh must read the current detached member facts.");
            _test.True(window.active_list.GetItemText(0).Contains("HP 17"),
                "An explicit refresh must update changed row text without a new snapshot instance.");
        }
        finally { await DisposeNode(window); }
    }

    private async Task TestSynchronousSnapshotRestoresRejectedRoster()
    {
        PartyManagementWindow window = await CreateWindow();
        try
        {
            PartyState party = BuildPartyState(new[] { new StringName("leader"), new StringName("ally") });
            PartyManagementViewData authoritativeView = PartyManagementViewBuilder.Capture(party);
            // This fixture intentionally has no protected main character, matching the existing leader-order test.
            authoritativeView = authoritativeView with { MainCharacterMemberId = new StringName("") };
            var events = new List<string>();
            window.roster_change_requested += (active, reserve) =>
            {
                events.Add("roster");
                _test.False(active.Contains("leader"), "The submitted intent must move the selected leader out of active members.");
                _test.True(reserve.Contains("leader"), "The submitted reserve intent must contain the previous leader.");
                window.SetPartyView(authoritativeView);
            };
            window.leader_change_requested += id => events.Add("leader");
            window.ShowParty(authoritativeView, "leader");
            window._on_move_to_reserve_button_pressed();
            AssertStringList(events, new[] { "roster", "leader" }, "Synchronous publication must preserve the existing intent order.");
            _test.True(window.GetActiveMemberIds().Contains("leader"), "Rejected roster publication must restore the active member.");
            _test.False(window.GetReserveMemberIds().Contains("leader"), "Rejected roster publication must remove the optimistic reserve entry.");
            _test.Eq(window._leader_member_id, new StringName("leader"), "Publication must restore the authoritative leader.");
            _test.False(window.move_to_reserve_button.Disabled, "Controls must reflect the restored authoritative roster.");
        }
        finally { await DisposeNode(window); }
    }

    private async Task TestLeaderToReserveEmitsRosterBeforeLeader()
    {
        PartyManagementWindow window = await CreateWindow();
        var partyState = new PartyState();
        PartyMemberState leader = MakeMember("leader", "队长");
        PartyMemberState ally = MakeMember("ally", "队友");
        partyState.leader_member_id = "leader";
        partyState.active_member_ids = new StringNameList { "leader", "ally" };
        partyState.reserve_member_ids = new StringNameList();
        partyState.SetMemberState(leader);
        partyState.SetMemberState(ally);

        var eventOrder = new List<string>();
        var rosterPayloads = new List<(StringNameList Active, StringNameList Reserve)>();
        var leaderPayloads = new List<StringName>();
        window.roster_change_requested += (activeMemberIds, reserveMemberIds) =>
        {
            eventOrder.Add("roster");
            rosterPayloads.Add((new StringNameList(activeMemberIds), new StringNameList(reserveMemberIds)));
        };
        window.leader_change_requested += memberId =>
        {
            eventOrder.Add("leader");
            leaderPayloads.Add(memberId);
        };

        window.ShowParty(PartyManagementViewBuilder.Capture(partyState));
        await ProcessFrames(1);
        _test.True(window.SelectMember("leader"), "测试应能选中当前队长。");
        window._on_move_to_reserve_button_pressed();
        await ProcessFrames(1);

        AssertStringList(eventOrder, new[] { "roster", "leader" }, "队长移入替补时应先发 roster_change，再发 leader_change。");
        _test.True(partyState.active_member_ids.Contains("leader"), "窗口编队操作只发出请求，不直接修改真实队伍。");
        _test.Eq(partyState.leader_member_id, new StringName("leader"), "窗口切换队长不直接写入真实队伍。");
        _test.Eq(leaderPayloads.Count, 1, "队长移入替补应只发一次 leader_change。");
        if (leaderPayloads.Count > 0)
            _test.Eq(leaderPayloads[0], new StringName("ally"), "队长移入替补后应选择剩余上阵成员为新队长。");
        _test.Eq(rosterPayloads.Count, 1, "队长移入替补应只发一次 roster_change。");
        if (rosterPayloads.Count > 0)
        {
            _test.True(rosterPayloads[0].Active.Contains("ally"), "roster_change active payload 应包含新队长。");
            _test.False(rosterPayloads[0].Active.Contains("leader"), "roster_change active payload 不应继续包含已下阵队长。");
            _test.True(rosterPayloads[0].Reserve.Contains("leader"), "roster_change reserve payload 应包含已下阵队长。");
        }

        await DisposeNode(window);
    }

    private async Task TestMemberDetailsTolerateMissingSkillAndOccupiedSlots()
    {
        PartyManagementWindow window = await CreateWindow();

        var partyState = new PartyState();
        PartyMemberState hero = MakeMember("hero", "主角");
        var missingSkill = new UnitSkillProgress
        {
            skill_id = "missing_skill",
            is_learned = true,
            skill_level = 2,
        };
        hero.progression.SetSkillProgress(missingSkill);

        EquipmentInstanceState equipmentInstance = EquipmentInstanceState.CreateInstance(
            "iron_greatsword",
            "eq_party_window_001"
        );
        hero.equipment_state = EquipmentState.FromDictionary(
            new GDictionary
            {
                ["equipped_slots"] = new GDictionary
                {
                    ["main_hand"] = new GDictionary
                    {
                        ["occupied_slot_ids"] = new GArray { "main_hand", "off_hand" },
                        ["equipment_instance"] = equipmentInstance.ToDictionary(),
                    },
                },
            }
        );
        _test.True(hero.equipment_state != null, "测试装备状态应能通过字典入口构造双手武器。");
        partyState.leader_member_id = "hero";
        partyState.active_member_ids = new StringNameList { "hero" };
        partyState.reserve_member_ids = new StringNameList();
        partyState.SetMemberState(hero);

        window.ShowParty(PartyManagementViewBuilder.Capture(partyState));
        await ProcessFrames(1);
        _test.True(window.SelectMember("hero"), "测试应能选中主角。");
        await ProcessFrames(1);

        string equipmentText = window.equipment_label.Text;
        string skillsText = window.skills_label.Text;
        int weaponMentions = equipmentText.Split("iron_greatsword").Length - 1;
        _test.True(weaponMentions == 1, "双手武器应仅计为一件，不应因副手占位重复展示。");
        _test.True(equipmentText.Contains("副手：由主手占用"), "副手占位应显示为被主手占用。");
        _test.True(skillsText.Contains("missing_skill"), "缺失 skill_def 时仍应展示技能 ID。");
        _test.True(skillsText.Contains("技能定义缺失"), "缺失 skill_def 时应显示缺失提示而不是崩溃。");

        await DisposeNode(window);
    }

    private async Task TestMemberDetailsUseInjectedCharacterManagementSnapshot()
    {
        PartyManagementWindow window = await CreateWindow();

        PartyState partyState = BuildPartyState(new[] { new StringName("hero") });
        PartyMemberState hero = partyState.GetMemberState("hero");
        hero.current_hp = 12;
        hero.current_mp = 3;
        hero.progression.unit_base_attributes.SetAttributeValue("strength", 15);
        var manager = new CharacterManagementModule();
        manager.setup(partyState);
        window.ShowParty(PartyManagementViewBuilder.Capture(partyState, manager));
        await ProcessFrames(1);
        _test.True(window.SelectMember("hero"), "测试应能选中主角。");
        await ProcessFrames(1);

        AttributeSnapshot snapshot = manager.GetMemberAttributeSnapshotForEquipmentView(
            hero.member_id,
            hero.equipment_state
        );
        string overviewText = window.overview_label.Text;
        string attributesText = window.attributes_label.Text;
        int expectedHpMax = snapshot.GetValue("hp_max");
        int expectedMpMax = snapshot.GetValue("mp_max");
        int expectedStrength = snapshot.GetValue("strength");
        _test.True(
            overviewText.Contains($"HP {hero.current_hp} / {expectedHpMax}  MP {hero.current_mp} / {expectedMpMax}"),
            "概览资源值应来自注入的角色管理快照。"
        );
        _test.True(
            attributesText.Contains($"力量：{expectedStrength}"),
            "属性页基础属性应来自注入的角色管理快照。"
        );

        await DisposeNode(window);
    }

    private async Task TestMemberDetailsUseSkillDefinitionSnapshot()
    {
        PartyManagementWindow window = await CreateWindow();
        var skillId = new StringName("dto_fire_spark");
        PartyState partyState = BuildPartyState(new[] { new StringName("hero") });
        PartyMemberState hero = partyState.GetMemberState("hero");
        hero.progression.character_level = 7;
        hero.progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = skillId,
                is_learned = true,
                skill_level = 1,
                current_mastery = 12,
                total_mastery_earned = 34,
            }
        );
        window.SetSkillDefinitions(
            new Dictionary<StringName, SkillDefinition>
            {
                [skillId] = BuildWindowSkillDefinition(skillId),
            }
        );
        window.ShowParty(PartyManagementViewBuilder.Capture(partyState));
        await ProcessFrames(1);
        _test.True(window.SelectMember("hero"), "测试应能选中带有 DTO 技能的主角。");
        await ProcessFrames(1);

        string skillsText = window.skills_label.Text;
        _test.True(skillsText.Contains("DTO火花  Lv.1"), "技能页应使用 SkillDefinition 显示名。");
        _test.True(skillsText.Contains("类型：战斗"), "技能页应使用 SkillDefinition 技能类型。");
        _test.True(skillsText.Contains("说明：来自 SkillDefinition 快照"), "技能页应使用 SkillDefinition 描述。");
        _test.True(
            skillsText.Contains("当前效果：消耗 3 AP，最大 7；快照文本"),
            "技能页当前效果应由 SkillDefinition 等级描述、战斗配置和 runtime context 生成。"
        );
        _test.True(
            skillsText.Contains("升级预览：Lv.2：AP→5，冷却→20"),
            "技能页升级预览应读取 SkillDefinition combat level override。"
        );

        await DisposeNode(window);
    }

    private async Task<PartyManagementWindow> CreateWindow(Vector2? size = null)
    {
        var window = PartyManagementWindowScene.Instantiate<PartyManagementWindow>();
        Root.AddChild(window);
        window.AnchorRight = 0.0f;
        window.AnchorBottom = 0.0f;
        if (size.HasValue)
            window.Size = size.Value;
        await ProcessFrames(1);
        return window;
    }

    private static PartyState BuildPartyState(IReadOnlyList<StringName> memberIds)
    {
        var partyState = new PartyState();
        foreach (StringName memberId in memberIds)
            partyState.SetMemberState(MakeMember(memberId, memberId.ToString()));
        partyState.leader_member_id = memberIds.Count > 0 ? memberIds[0] : new StringName("");
        partyState.active_member_ids = new StringNameList(memberIds);
        partyState.reserve_member_ids = new StringNameList();
        return partyState;
    }

    private static PartyMemberState MakeMember(StringName memberId, string displayName)
    {
        var member = new PartyMemberState
        {
            member_id = memberId,
            display_name = displayName,
            current_hp = 30,
            current_mp = 8,
        };
        member.progression.unit_id = memberId;
        member.progression.display_name = displayName;
        member.progression.character_level = 1;
        return member;
    }

    private static SkillDefinition BuildWindowSkillDefinition(StringName skillId)
    {
        return new SkillDefinition(
            skillId,
            "DTO火花",
            "",
            "来自 SkillDefinition 快照",
            "combat",
            -1,
            0,
            "character_level",
            0,
            1,
            System.Array.Empty<int>(),
            System.Array.Empty<StringName>(),
            "",
            System.Array.Empty<StringName>(),
            "",
            System.Array.Empty<StringName>(),
            new Dictionary<StringName, int>(),
            new Dictionary<StringName, int>(),
            System.Array.Empty<StringName>(),
            System.Array.Empty<StringName>(),
            false,
            "",
            System.Array.Empty<StringName>(),
            "",
            new Dictionary<StringName, int>(),
            "",
            System.Array.Empty<AttributeModifierDefinition>(),
            "消耗 {ap_cost} AP，最大 {dynamic_max_level}；{custom_text}",
            new Dictionary<int, SkillDescriptionVariables>
            {
                [1] = new SkillDescriptionVariables(
                    new Dictionary<string, string>
                {
                    ["custom_text"] = "快照文本",
                }),
            },
            BuildWindowCombatDefinition(skillId)
        );
    }

    private static CombatSkillDefinition BuildWindowCombatDefinition(StringName skillId)
    {
        return new CombatSkillDefinition(
            skillId,
            "single",
            "enemy",
            "single",
            1,
            "single",
            0,
            true,
            3,
            0,
            0,
            0,
            0,
            0,
            0,
            "",
            0,
            "",
            0,
            new Dictionary<int, CombatSkillLevelOverrideImportModel>
            {
                [2] = new CombatSkillLevelOverrideImportModel(apCost: 5, cooldownTu: 20),
            },
            "",
            "",
            "",
            "",
            0,
            System.Array.Empty<int>(),
            0,
            "",
            "",
            0,
            "",
            "",
            System.Array.Empty<StringName>(),
            System.Array.Empty<StringName>(),
            "",
            "",
            0,
            0,
            false,
            0,
            "",
            System.Array.Empty<CombatEffectDefinition>(),
            System.Array.Empty<CombatEffectDefinition>(),
            System.Array.Empty<CombatCastVariantDefinition>(),
            System.Array.Empty<StringName>(),
            System.Array.Empty<StringName>(),
            System.Array.Empty<StringName>(),
            false,
            0,
            0
        );
    }

    private void AssertStringList(IReadOnlyList<string> actual, IReadOnlyList<string> expected, string message)
    {
        if (actual.Count != expected.Count)
        {
            _test.Fail($"{message} (actual={string.Join(",", actual)} expected={string.Join(",", expected)})");
            return;
        }
        for (int index = 0; index < actual.Count; index++)
        {
            if (actual[index] != expected[index])
            {
                _test.Fail($"{message} (actual={string.Join(",", actual)} expected={string.Join(",", expected)})");
                return;
            }
        }
    }

    private void AssertVector2Near(Vector2 actual, Vector2 expected, float tolerance, string message)
    {
        if (Mathf.Abs(actual.X - expected.X) > tolerance || Mathf.Abs(actual.Y - expected.Y) > tolerance)
            _test.Fail($"{message} (actual={actual} expected={expected})");
    }

    private async Task DisposeNode(Node node)
    {
        node.QueueFree();
        await ProcessFrames(1);
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
