using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_shadow_assassin_acquisition_regression : LifecycleTestSceneTree
{
    private static readonly StringName ShadowSetId = "shadow_assassin_set";
    private static readonly string[] ExpectedItemIds =
    {
        "armor_shadow_assassin_head",
        "armor_shadow_assassin_body",
        "armor_shadow_assassin_hands",
        "armor_shadow_assassin_feet",
        "acc_shadow_assassin_cloak_2",
        "acc_shadow_assassin_necklace_2",
        "acc_shadow_assassin_ring_1_2",
        "acc_shadow_assassin_ring_2_2",
        "acc_shadow_assassin_trinket_2",
        "acc_shadow_assassin_badge_2",
    };
    private static readonly string[] ExpectedSlots =
    {
        "head",
        "body",
        "hands",
        "feet",
        "cloak",
        "necklace",
        "ring_1",
        "ring_2",
        "special_trinket",
        "badge",
    };
    private static readonly int[] ExpectedPrices =
    {
        16000,
        28000,
        12000,
        12000,
        11000,
        9000,
        7000,
        7000,
        8000,
        6000,
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        try
        {
            IReadOnlyList<StringName> registered = GameSessionTestFactory.GetProcessSnapshot().WorldUniqueGearSetIds;
            _test.True(registered.Contains(ShadowSetId), "暗影刺客套装应显式注册到新世界唯一装备池。");

            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            AssertProductionDefinitions(session);
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "新存档应通过正式初始化路径创建世界唯一池。");
            if (createError != Error.Ok)
                return;

            AssertNewSavePoolAndTransfer(session, registered);
            AssertOldSaveShapeDoesNotBackfill(session);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            if (session != null)
            {
                session.UnloadActiveWorld();
                session.Dispose();
            }
            RequestTestExit(_test.Finish("Shadow Assassin acquisition regression"));
        }
    }

    private void AssertProductionDefinitions(GameSession session)
    {
        IReadOnlyDictionary<StringName, GearSetDefinition> sets = session
            .GetContentCatalogTyped()
            .GetGearSetDefinitionsTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> items = session.GetItemDefsTyped();
        IReadOnlyDictionary<StringName, SkillDefinition> skills = session.GetSkillDefinitionsTyped();
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
            session.GetEquipmentAbilityBindingDefinitionsTyped();
        _test.True(sets.TryGetValue(ShadowSetId, out GearSetDefinition set), "生产内容应包含暗影刺客套装定义。");
        if (set == null)
            return;

        _test.Eq(set.MemberItemIds.Count, 10, "暗影刺客套装应固定包含十个不同成员ID。");
        _test.Eq(set.MemberItemIds.Distinct().Count(), 10, "暗影刺客套装成员ID不得重复。");
        _test.True(set.MemberItemIds.Select(itemId => itemId.ToString()).SequenceEqual(ExpectedItemIds),
            "暗影刺客套装成员顺序与批准ID应保持一致。");
        _test.Eq(set.UsageAnchorItemId, new StringName("acc_shadow_assassin_badge_2"),
            "套装战斗使用量应锚定真实徽章实例。");
        _test.True(set.Thresholds.Select(threshold => threshold.RequiredPieceCount)
            .SequenceEqual(new[] { 2, 3, 6, 9, 10 }), "暗影刺客阈值应固定为2/3/6/9/10件。");

        int totalPrice = 0;
        for (int index = 0; index < ExpectedItemIds.Length; index++)
        {
            StringName itemId = ExpectedItemIds[index];
            _test.True(items.TryGetValue(itemId, out ItemDefinition item), $"生产内容缺少暗影刺客成员 {itemId}。");
            if (item == null)
                continue;
            totalPrice += item.BasePrice;
            _test.Eq(item.BasePrice, ExpectedPrices[index], $"{itemId} 基础价格不符。");
            _test.True(item.EquipmentSlotIds.SequenceEqual(new[] { ExpectedSlots[index] }),
                $"{itemId} 应只允许批准槽位 {ExpectedSlots[index]}。");
            _test.True(item.Tags.Contains(new StringName("world_unique_equipment")),
                $"{itemId} 应进入正式世界唯一装备路径。");
            _test.True(item.Tags.Contains(ShadowSetId), $"{itemId} 应带有套装身份标签。");
            _test.Eq(item.TraitIds.Count, 1, $"{itemId} 应恰好引用一个固定装备能力trait。");
        }
        _test.Eq(totalPrice, 116000, "暗影刺客十件基础总价应固定为116000。");
        _test.Eq(items["armor_shadow_assassin_head"].MaxDexBonus, 6, "面罩敏捷AC上限应为6。");
        _test.Eq(items["armor_shadow_assassin_body"].MaxDexBonus, 6, "皮甲敏捷AC上限应为6。");
        AssertProductionSkills(skills);
        AssertProductionBindings(bindings);
    }

    private void AssertProductionSkills(IReadOnlyDictionary<StringName, SkillDefinition> skills)
    {
        string[] ids =
        {
            "equipment_shadow_hide", "gear_set_shadow_step", "gear_set_shadow_veil",
            "gear_set_shadow_assassin_form", "equipment_shadow_silence_field",
            "equipment_shadow_silent_step", "equipment_shadow_presence_veil",
            "equipment_shadow_poison_needle", "equipment_shadow_garrote",
            "equipment_shadow_smoke_bomb",
        };
        foreach (string id in ids)
        {
            _test.True(skills.TryGetValue(id, out SkillDefinition skill), $"正式技能快照应包含 {id}。");
            _test.True(skill?.CombatProfile != null && skill.CombatProfile.ApCost >= 0,
                $"{id} 应具有可提交的正式战斗配置。");
        }

        CombatSkillDefinition step = skills.GetValueOrDefault("gear_set_shadow_step")?.CombatProfile;
        _test.True(step != null && step.ApCost == 1 && step.RangeValue == 4 && step.CooldownTu == 60
            && step.TargetMode == "ground", "掠影步应为1 AP、4格地面闪现并有60 TU冷却。");
        CombatEffectDefinition stepMove = step?.EffectDefinitions.SingleOrDefault();
        _test.True(stepMove != null && stepMove.EffectKind == BattleEffectKind.ForcedMove
            && stepMove.ForcedMoveMode == "blink" && stepMove.ForcedMoveDistance == 4,
            "掠影步应走正式blink强制位移效果。");

        CombatSkillDefinition poison = skills.GetValueOrDefault("equipment_shadow_poison_needle")?.CombatProfile;
        CombatEffectDefinition poisonDamage = poison?.EffectDefinitions.FirstOrDefault(effect => effect.EffectKind == BattleEffectKind.Damage);
        CombatEffectDefinition poisonStatus = poison?.EffectDefinitions.FirstOrDefault(effect => effect.EffectKind == BattleEffectKind.Status);
        _test.True(poison != null && poison.ApCost == 1 && poison.RangeValue == 4
            && poisonDamage != null && poisonDamage.ResolveAsWeaponAttack
            && poisonDamage.DiceCount == 2 && poisonDamage.DiceSides == 6
            && poisonDamage.DamageTag == "poison", "毒针应以敏捷攻击入口投送2D6毒素伤害。");
        _test.True(poisonStatus != null && poisonStatus.StatusId == "poisoned"
            && poisonStatus.DurationTu == 180 && poisonStatus.SaveDcMode == "caster_spell"
            && poisonStatus.SaveDcSourceAbility == "agility" && poisonStatus.SaveAbility == "constitution",
            "毒针体质豁免应只控制180 TU中毒，并以敏捷计算动态DC。");

        CombatSkillDefinition garrote = skills.GetValueOrDefault("equipment_shadow_garrote")?.CombatProfile;
        CombatEffectDefinition execute = garrote?.EffectDefinitions.SingleOrDefault();
        _test.True(garrote != null && garrote.ApCost == 2 && garrote.RangeValue == 1
            && execute != null && execute.EffectKind == BattleEffectKind.Execute
            && execute.ResolveAsWeaponAttack && execute.TriggerEvent == "attack_hit"
            && execute.ThresholdMaxHpRatioPercent == 20 && execute.SaveDc == 0,
            "钢丝应在敏捷近战命中后执行20%普通致死，不产生第二次豁免。");
    }

    private void AssertProductionBindings(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        AddDamageDiceActionPayloadDefinition body = RequireAmbush(bindings, "shadow_assassin_body_ambush");
        AddDamageDiceActionPayloadDefinition six = RequireAmbush(bindings, "shadow_assassin_6_silent_execution");
        AddDamageDiceActionPayloadDefinition ten = RequireAmbush(bindings, "shadow_assassin_10_twenty_seventh_silence");
        AssertAmbush(body, 1, 100, false, false, 0, Array.Empty<int>(), 0);
        AssertAmbush(six, 2, 200, true, true, 1, new[] { 2, 3, 4, 5 }, 0);
        AssertAmbush(ten, 3, 300, true, true, 2, new[] { 3, 4, 5, 6 }, 60);

        EquipmentAbilityBindingDefinition trinket = RequireBinding(bindings, "shadow_assassin_trinket_toolbox");
        _test.Eq(trinket?.GrantedActions.Count ?? 0, 3, "暗影之匣应正式授予三种工具动作。");
        _test.True(trinket?.GrantedActions.All(grant =>
                grant.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay
                && grant.MaxUsesPerPeriod == 1
                && grant.UsageGroupId == "shadow_assassin_toolbox_daily") == true,
            "暗影之匣三入口应按同一装备实例共享每日一次账本。");
        EquipmentStealthProfileDefinition garrote = trinket?.GetProfiles<EquipmentStealthProfileDefinition>().SingleOrDefault(profile =>
            profile.SkillId == "equipment_shadow_garrote");
        _test.True(garrote != null && garrote.RequireUnawareTarget
            && garrote.TargetHpPercentExclusive == 20 && garrote.OrdinaryExecution,
            "钢丝应在提交阶段要求未察觉目标与严格低于20%生命，并走普通致死链。");

        EquipmentAbilityBindingDefinition set10 = RequireBinding(bindings, "shadow_assassin_10_twenty_seventh_silence");
        _test.True(set10?.GetProfiles<EquipmentStealthProfileDefinition>().Any(profile => profile.SkillId == "gear_set_shadow_step"
            && profile.RequiredStatusId == "shadow_assassin_form" && profile.ApCostOverride == 0) == true,
            "十件形态应将掠影步覆盖为0 AP。");
        _test.True(set10?.GetProfiles<EquipmentStealthProfileDefinition>().Any(profile => profile.RequiredStatusId == "shadow_assassin_form"
            && profile.IgnoreUnitObstacles) == true, "十件形态应允许移动路径穿过单位。");

        EquipmentAbilityBindingDefinition head = RequireBinding(bindings, "shadow_assassin_head_stealth");
        _test.True(head?.GetProfiles<EquipmentExplorationModifierDefinition>().Any(modifier => modifier.CheckKind == "stealth"
            && modifier.Bonus == 5 && modifier.EnvironmentTag == "local_dim_or_dark"
            && modifier.ReplacementGroupId == "shadow_stealth_bonus") == true,
            "面罩暗光/黑暗隐匿+5应使用局部光照标签和单件替换组。");
    }

    private AddDamageDiceActionPayloadDefinition RequireAmbush(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        StringName bindingId
    )
    {
        EquipmentAbilityBindingDefinition binding = RequireBinding(bindings, bindingId);
        AddDamageDiceActionPayloadDefinition payload = binding?.Reactions
            .SelectMany(reaction => reaction.Actions)
            .Select(action => action.PayloadDefinition)
            .OfType<AddDamageDiceActionPayloadDefinition>()
            .SingleOrDefault();
        _test.True(payload?.Ambush != null, $"{bindingId} 应投影正式背刺附伤定义。");
        return payload;
    }

    private void AssertAmbush(
        AddDamageDiceActionPayloadDefinition payload,
        int baseDice,
        int priority,
        bool allowRear,
        bool oncePerAction,
        int agilityMultiplier,
        int[] levelDice,
        int completionDuration
    )
    {
        _test.True(payload != null && payload.Dice.Terms.Single().DiceCount == baseDice
            && payload.Dice.Terms.Single().DiceSides == 6
            && payload.DamageTypeMode == "explicit" && payload.DamageType == "negative_energy"
            && payload.DamageTags.SequenceEqual(new[] { new StringName("negative_energy") })
            && payload.MeleeOnly && !payload.RequireWeaponDamage && !payload.AllowEquipmentTriggeredSkill
            && !payload.OncePerCommandTarget && payload.ReplacementGroupId == "shadow_hidden_opener_die"
            && payload.ReplacementPriority == priority,
            $"背刺档位{priority}应为批准的独立负能量伤害包并共享替换组。");
        EquipmentAbilityAmbushDefinition ambush = payload?.Ambush;
        _test.True(ambush != null && ambush.AllowRear == allowRear
            && ambush.OncePerAcceptedAction == oncePerAction
            && ambush.AgilityModifierMultiplier == agilityMultiplier
            && ambush.LevelDiceSteps.Select(step => step.DiceCount).SequenceEqual(levelDice)
            && ambush.CompletionInvisibilityDurationTu == completionDuration,
            $"背刺档位{priority}的资格、行动额度、成长和后置影遁应完整投影。");
    }

    private EquipmentAbilityBindingDefinition RequireBinding(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        StringName bindingId
    )
    {
        _test.True(bindings.TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding),
            $"正式装备能力快照应包含 {bindingId}。");
        return binding;
    }

    private void AssertNewSavePoolAndTransfer(
        GameSession session,
        IReadOnlyList<StringName> registered
    )
    {
        WorldUniqueEquipmentPoolState pool = ReadSessionWorldData(session)?.UniqueEquipmentPool;
        _test.True(pool != null, "新存档应初始化世界唯一装备池。");
        if (pool == null)
            return;

        IReadOnlyDictionary<StringName, GearSetDefinition> sets = session
            .GetContentCatalogTyped()
            .GetGearSetDefinitionsTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = session.GetItemDefsTyped();
        int expectedTotal = registered.Where(sets.ContainsKey).Sum(id =>
            sets[id].MemberItemIds.Count(itemId =>
                itemDefs.TryGetValue(itemId, out ItemDefinition item)
                && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(item)));
        _test.Eq(pool.RemainingInstanceCount, expectedTotal, "唯一池应包含全部已注册套装成员。");

        var expected = new HashSet<StringName>(ExpectedItemIds.Select(id => new StringName(id)));
        EquipmentInstanceState[] shadowInstances = pool.SnapshotInstances()
            .Where(instance => expected.Contains(instance.item_id))
            .ToArray();
        _test.Eq(shadowInstances.Length, 10, "新档应铸造全部十件暗影刺客装备。");
        _test.Eq(shadowInstances.Select(instance => instance.item_id).Distinct().Count(), 10,
            "每个暗影刺客物品ID应只铸造一次。");
        _test.Eq(shadowInstances.Select(instance => instance.instance_id).Distinct().Count(), 10,
            "十件暗影刺客装备应具有互不相同的稳定实例ID。");
        _test.True(shadowInstances.All(instance => instance.rarity == (int)EquipmentInstanceState.RarityTier.LEGENDARY),
            "暗影刺客世界唯一装备应全部铸造为传奇品质。");
        _test.True(shadowInstances.All(instance => instance.current_durability == 200),
            "暗影刺客传奇装备初始耐久应全部为200。");

        EquipmentInstanceState original = shadowInstances[0];
        EquipmentInstanceState[] reserveBeforeTransfer = pool.SnapshotInstances().ToArray();
        int originalOrdinal = Array.FindIndex(
            reserveBeforeTransfer,
            instance => instance.instance_id == original.instance_id
        );
        _test.True(originalOrdinal >= 0, "待转移的暗影刺客原实例应位于共享储备池。 ");
        _test.True(pool.TryAssignRandomReserveToShop(
                "shadow_assassin_test_settlement",
                "shadow_assassin_test_shop",
                (_, _) => originalOrdinal,
                out StringName assignedItemId,
                out StringName assignedInstanceId),
            "储备池中的暗影刺客原实例应能进入正式商店位置。");
        _test.Eq(assignedItemId, original.item_id, "随机转移应选中指定暗影刺客物品。 ");
        _test.Eq(assignedInstanceId, original.instance_id, "随机转移应保留指定暗影刺客实例ID。 ");
        _test.True(pool.TryTakeShopOffer(
                "shadow_assassin_test_settlement",
                "shadow_assassin_test_shop",
                original.item_id,
                out EquipmentInstanceState transferred),
            "商店购买应转移暗影刺客原实例。");
        _test.Eq(transferred?.instance_id ?? new StringName(""), original.instance_id,
            "商店转移不得重铸暗影刺客实例ID。");
        _test.True(pool.TryReturnToReserve(transferred), "转移后的原实例应能返回共享储备池。");
        _test.False(pool.TryReturnToReserve(transferred), "同一暗影刺客实例不得重复放回唯一池。");
    }

    private void AssertOldSaveShapeDoesNotBackfill(GameSession session)
    {
        string saveId = session.GetActiveSaveId();
        Dictionary<string, object> oldWorld = RuntimePlainPayload.CloneDictionary(
            session.GetWorldDataSnapshotPlain()
        );
        oldWorld.Remove(WorldRuntimeSaveSchema.UniqueEquipmentPool);
        using (GodotProjectionLease<GDictionary> lease = RuntimePlainPayload.ProjectDictionaryLease(
            oldWorld,
            "shadow-assassin-old-world-shape",
            LifetimeDomain.Request,
            "run_shadow_assassin_acquisition_regression.old_world"
        ))
        {
            _test.Eq((Error)session.SetWorldData(lease.Value), Error.Ok,
                "缺少可选唯一池的旧world_data仍应合法。");
        }
        _test.Eq((Error)session.CommitRuntimeState("shadow_assassin_old_shape_test"), Error.Ok,
            "旧形状world_data应可持久化。");
        session.UnloadActiveWorld();
        _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "旧形状存档应可重新加载。");
        _test.False(ReadSessionWorldData(session)?.HasUniqueEquipmentPool ?? true,
            "加载旧档不得补发暗影刺客套装或其他世界唯一装备。");
    }

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<GDictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
