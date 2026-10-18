using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

public partial class run_storm_walker_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "storm_walker_set";
    private static readonly StringName CallSkillId = "equipment_storm_walker_call_lightning";
    private static readonly StringName TailwindSkillId = "equipment_storm_walker_tailwind";
    private static readonly StringName BottleSkillId = "equipment_storm_walker_storm_bottle";
    private static readonly StringName AvatarSkillId = "gear_set_storm_walker_avatar";
    private static readonly StringName AvatarStatusId = "storm_walker_avatar";

    private static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_storm_walker_head", "head"),
        ("armor_storm_walker_body", "body"),
        ("armor_storm_walker_hands", "hands"),
        ("armor_storm_walker_feet", "feet"),
        ("acc_storm_walker_cloak_6", "cloak"),
        ("acc_storm_walker_necklace_6", "necklace"),
        ("acc_storm_walker_ring_1_6", "ring_1"),
        ("acc_storm_walker_ring_2_6", "ring_2"),
        ("acc_storm_walker_trinket_6", "special_trinket"),
        ("acc_storm_walker_badge_6", "badge"),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionThresholdsAndStormGrantEntries();
            TestAvatarAndTailwindCommandsUseProductionProfiles();
            TestAvatarSourceLossCleansOnlyAvatarContributions();
            TestProductionThreeSegmentDischargeBurstAndWriteback();
            TestCallLightningSuccessAndFailureBranches();
            TestStormBottleAffectsEveryTeamAndSelf();
            TestProductionDailyUsageSurvivesSaveRoundTripAndReequip();
        }
        catch (Exception exception)
        {
            _test.Fail($"Storm Walker integration crashed: {exception}");
        }
        RequestTestExit(_test.Finish("Storm Walker set production integration regression"));
    }

    private void TestProductionThresholdsAndStormGrantEntries()
    {
        using StormFixture fixture = StormFixture.Build(saveRoll: 20);
        GearSetDefinition set = fixture.GearSets[SetId];
        _test.True(
            set.Thresholds.Select(threshold => threshold.RequiredPieceCount)
                .SequenceEqual(new[] { 3, 5, 7, 10 }),
            "正式套装应按3/5/7/10激活。"
        );
        for (int count = 0; count <= Members.Length; count++)
        {
            GearSetEvaluationSnapshot snapshot = GearSetEvaluationService.Evaluate(
                BuildEquipment($"threshold_{count}", Enumerable.Range(0, count)),
                fixture.Items,
                fixture.GearSets
            );
            if (count == 0)
            {
                _test.Eq(snapshot.ActiveSets.Count, 0, "零件时不得出现套装激活摘要。");
                continue;
            }
            GearSetActivationSummary summary = snapshot.ActiveSets.Single();
            foreach (int threshold in new[] { 3, 5, 7, 10 })
            {
                _test.Eq(
                    summary.Thresholds.Single(value => value.RequiredPieceCount == threshold).IsActive,
                    count >= threshold,
                    $"{count}件时{threshold}件门槛状态不符。"
                );
            }
        }

        BattleUnitState holder = fixture.BuildSetUnit("grants", Enumerable.Range(0, 10));
        PrimeUnit(holder, new Vector2I(3, 3));
        BattleUnitState enemy = BuildUnit("grants_enemy", "enemy", new Vector2I(5, 3));
        BattleState storm = fixture.SetupBattle("storm_grants", holder, enemy, storm: true);
        BattleSkillAvailabilityView view = BuildAvailability(fixture, holder, storm);
        foreach (StringName skillId in new[] { CallSkillId, TailwindSkillId, BottleSkillId, AvatarSkillId })
            _test.True(FindEquipmentSkill(view, skillId)?.IsSelectable == true, $"雷暴十件套应提供可用主动 {skillId}。");
        _test.Eq(holder.GetActionProgressTyped(), 5, "三件套应在首次时间推进前提供行动进度+5。");
        _test.Eq(holder.EquipmentChargeState.Available("storm_charge"), 1, "七件套应在开战提供一层原始电荷。");
        _test.Eq(holder.GetMovePointCapacity(), 9, "雷暴十件套基础容量应为2+静态4+天气同组3=9。");

        using StormFixture calmFixture = StormFixture.Build(saveRoll: 20);
        BattleUnitState calmHolder = calmFixture.BuildSetUnit("calm_grants", Enumerable.Range(0, 10));
        PrimeUnit(calmHolder, new Vector2I(3, 3));
        BattleState calm = calmFixture.SetupBattle(
            "calm_grants",
            calmHolder,
            BuildUnit("calm_enemy", "enemy", new Vector2I(5, 3)),
            storm: false
        );
        BattleAvailableSkillEntry calmCall = FindEquipmentSkill(BuildAvailability(calmFixture, calmHolder, calm), CallSkillId);
        _test.True(calmCall != null && !calmCall.IsSelectable, "非雷暴环境应保留引雷入口但明确禁用。");
        _test.Eq(calmHolder.GetMovePointCapacity(), 6, "晴朗十件套容量应只有基础2+静态4。");
    }

    private void TestAvatarAndTailwindCommandsUseProductionProfiles()
    {
        using StormFixture fixture = StormFixture.Build(saveRoll: 10, damageRolls: new[] { 6 });
        BattleUnitState holder = fixture.BuildSetUnit("avatar", Enumerable.Range(0, 10));
        PrimeUnit(holder, new Vector2I(3, 3));
        BattleUnitState enemy = BuildUnit("avatar_enemy", "enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("storm_avatar", holder, enemy, storm: true);
        ForceUnitActing(state, holder);

        using var hit = new BattleHitResolver();
        int attackBonusBefore = hit.BuildSkillAttackCheck(holder, enemy, null).SituationalAttackBonus;
        CombatEffectDefinition saveProbe = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "poison",
            saveDc: 30,
            saveAbility: "strength",
            saveTag: "poison"
        );
        int saveBonusBefore = BattleSaveResolver.ResolveSaveResult(
            enemy,
            holder,
            saveProbe,
            BattleSaveContext.WithSaveRollOverride(10)
        ).Bonus;
        int enemyHpBefore = enemy.GetCurrentHp();

        BattleAvailableSkillEntry avatar = FindEquipmentSkill(
            BuildAvailability(fixture, holder, state),
            AvatarSkillId
        );
        _test.True(avatar?.IsSelectable == true, "化身每战一次入口应可用。");
        if (avatar == null)
            return;
        BattleEventBatch avatarBatch = fixture.Runtime.IssueCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, holder, avatar, AvatarSkillId)
        );
        _test.True(avatarBatch != null, $"化身命令应提交。logs={JoinLogs(avatarBatch)}");
        _test.Eq(holder.GetCurrentAp(), 2, "化身应消耗1 AP。");
        BattleStatusEffectState form = holder.GetStatusEffect(AvatarStatusId);
        _test.True(
            form != null
            && form.duration == 240
            && form.attack_roll_bonus == 2
            && form.save_bonus == 2
            && form.remove_on_source_deactivated,
            "雷暴中的单一化身状态应持续240TU、绑定来源并提供攻击与六类豁免+2。"
        );
        _test.Eq(holder.EquipmentChargeState.Available("storm_charge"), 3, "化身应把共享电池补满至3层。");
        _test.Eq(holder.GetMovePointCapacity(), 11, "雷暴化身容量应为2+4+3+2=11。");
        _test.Eq(
            enemy.GetCurrentHp(),
            enemyHpBefore - 12,
            "化身应立即提交1D6雷电光环，并由雷暴项链追加1D6共鸣。"
        );
        _test.Eq(
            hit.BuildSkillAttackCheck(holder, enemy, null).SituationalAttackBonus,
            attackBonusBefore + 2,
            "正式命中检定应读取雷暴化身攻击+2。"
        );
        _test.Eq(
            BattleSaveResolver.ResolveSaveResult(
                enemy,
                holder,
                saveProbe,
                BattleSaveContext.WithSaveRollOverride(10)
            ).Bonus,
            saveBonusBefore + 2,
            "正式六类属性豁免应读取雷暴化身+2。"
        );
        _test.True(
            FindEquipmentSkill(BuildAvailability(fixture, holder, state), AvatarSkillId)?.IsSelectable == false,
            "化身提交后本战次数应耗尽。"
        );
        _test.False(
            holder.GetEquipmentView().GetEquippedInstance("badge").ability_usage_periods
                .Any(usage => usage.AbilityId == "grant.storm_walker.avatar"),
            "化身每战一次应留在战斗短暂账本，不得写入装备持久日用。"
        );

        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry tailwind = FindEquipmentSkill(
            BuildAvailability(fixture, holder, state),
            TailwindSkillId
        );
        BattleEventBatch tailwindBatch = fixture.Runtime.IssueCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, holder, tailwind, TailwindSkillId)
        );
        _test.True(tailwindBatch != null, $"顺风命令应提交。logs={JoinLogs(tailwindBatch)}");
        _test.Eq(holder.GetMovePointCapacity(), 11, "顺风不应立刻改变当前行动容量。");
        fixture.Runtime.OnEquipmentActivationEnded(holder);
        fixture.Runtime.OnEquipmentActivationStarted(holder);
        _test.Eq(holder.GetMovePointCapacity(), 13, "顺风下一次自身激活应达到2+4+3+2+2=13。");
        EquipmentInstanceState windRing = holder.GetEquipmentView().GetEquippedInstance("ring_2");
        _test.True(
            windRing.ability_usage_periods.Any(usage => usage.PeriodKind == "per_world_day" && usage.PeriodIndex == 1 && usage.UsedCount == 1),
            "顺风每日次数应写回疾风戒指实例账本。"
        );
        _test.True(
            FindEquipmentSkill(BuildAvailability(fixture, holder, state), TailwindSkillId)?.IsSelectable == false,
            "同一世界日顺风入口应显示已耗尽。"
        );
    }

    private void TestAvatarSourceLossCleansOnlyAvatarContributions()
    {
        using StormFixture fixture = StormFixture.Build(saveRoll: 20, damageRolls: new[] { 6 });
        BattleUnitState holder = fixture.BuildSetUnit("source_loss", Enumerable.Range(0, 10));
        PrimeUnit(holder, new Vector2I(3, 3));
        BattleUnitState enemy = BuildUnit("source_loss_enemy", "enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("storm_source_loss", holder, enemy, storm: true);
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry avatar = FindEquipmentSkill(BuildAvailability(fixture, holder, state), AvatarSkillId);
        fixture.Runtime.IssueCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, holder, avatar, AvatarSkillId)
        );
        _test.Eq(holder.EquipmentChargeState.Available("storm_charge"), 3, "来源移除前电池应已补满。");

        holder.GetEquipmentView().PopEquippedInstance("badge");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(holder);
        fixture.Runtime.ReconcileEquipmentTemporalState();

        _test.False(holder.HasStatusEffect(AvatarStatusId), "跌出十件门槛应立即移除化身主状态。");
        _test.Eq(holder.EquipmentTemporalState.Auras.Count, 0, "跌出十件门槛应立即清除光环目标时钟。");
        _test.Eq(holder.EquipmentChargeState.Available("storm_charge"), 1, "来源移除只能清除化身补入token并保留七件开战原始token。");
        _test.Eq(holder.GetMovePointCapacity(), 9, "来源移除后应只保留静态4与雷暴同组3。");
    }

    private void TestProductionThreeSegmentDischargeBurstAndWriteback()
    {
        const int worldStep = 27;
        StringName skillId = "warrior_chain_slashes";
        using StormFixture fixture = StormFixture.Build(
            saveRoll: 20,
            damageRolls: Enumerable.Repeat(6, 64).ToArray()
        );
        BattleUnitState holder = fixture.BuildSetUnit(
            "three_segment_runtime",
            Enumerable.Range(0, 10)
        );
        PrimeUnit(holder, new Vector2I(3, 3));
        holder.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped",
            weapon_item_id = "storm_three_segment_test_blade",
            weapon_instance_id = "storm_three_segment_test_blade",
            weapon_profile_type_id = "test_blade",
            weapon_range_type = "melee",
            weapon_family = "sword",
            weapon_current_grip = "one_handed",
            weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_two_handed_dice = new WeaponDice(),
            weapon_physical_damage_tag = "physical_slash",
        });
        holder.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        holder.SetCurrentStamina(100);
        holder.AddKnownActiveSkill(skillId);
        holder.SetKnownSkillLevelTyped(skillId, 0, preserveZero: true);
        BattleUnitState enemy = BuildUnit(
            "three_segment_enemy",
            "enemy",
            new Vector2I(4, 3)
        );
        enemy.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 1);
        BattleState state = fixture.SetupBattle(
            "storm_three_segment_runtime",
            holder,
            enemy,
            storm: true
        );
        ForceUnitActing(state, holder);
        fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));

        IReadOnlyList<BattleEquipmentMeleeOptionSnapshot> options =
            BattleEquipmentMeleeOptionRules.Query(holder, state, fixture.Bindings);
        BattleEquipmentMeleeOptionSnapshot discharge = options.Single(
            option => option.PoolId == "storm_charge"
        );
        BattleEquipmentMeleeOptionSnapshot burst = options.Single(
            option => option.BurstModifierId == "storm_walker_thunder_ring_burst"
        );
        _test.Eq(discharge.AvailableCharges, 1,
            "七件来源应为三段命令提供一层可用放电。 ");
        _test.Eq(burst.BurstRemaining, 3,
            "雷霆戒指当日应允许预留三段。 ");

        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = holder.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
            skill_id = skillId,
            target_unit_id = enemy.unit_id,
            target_coord = enemy.GetAnchorCoord(),
            equipment_discharge_pool_id = discharge.PoolId,
            equipment_melee_burst_modifier_id = burst.BurstModifierId,
            equipment_melee_burst_segments = 3,
        };
        command.AddTargetUnitId(enemy.unit_id);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview?.allowed == true,
            $"生产三连斩应允许同时选择一层放电和三段戒指：{JoinLogs(preview)}");
        _test.Eq(holder.EquipmentChargeState.Available("storm_charge"), 1,
            "preview 不得消费 live 放电层数。 ");
        BattleRuntimeModule.DisposeBattlePreview(preview);

        int hpBefore = enemy.GetCurrentHp();
        BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.True(batch != null && enemy.GetCurrentHp() < hpBefore,
            $"生产三段命令应完成实际伤害结算。logs={JoinLogs(batch)}");
        _test.Eq(holder.GetStatusEffect("melee_combo_stack")?.stacks ?? 0, 3,
            "正式三连斩应实际完成三个命中段。 ");
        _test.Eq(holder.EquipmentChargeState.Available("storm_charge"), 0,
            "三段命令只能消费一层共享放电。 ");

        EquipmentMeleeBurstDefinition ring = fixture.Bindings[
            "binding.equipment.storm_walker.ring_1"
        ].MeleeBursts.Single();
        EquipmentInstanceState liveRing = holder.GetEquipmentView()
            .GetEquippedInstance("ring_1");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                liveRing,
                ring.UsageKey,
                ring.UsagePeriod,
                WorldTimeSystem.StepToDay(worldStep)
            ),
            3,
            "三个已提交主段应精确消费戒指三个日用段数。"
        );

        var writebackPort = new CaptureWritebackPort();
        using var writeback = new GameRuntimeBattleWritebackService();
        writeback.Setup(writebackPort);
        GameRuntimeBattleWritebackService.BattleLocalWritebackResult writebackResult =
            writeback.CommitBattleLocalViewsToPartyStateTyped(state, fixture.PartyState);
        _test.True(writebackResult.Ok,
            $"雷霆戒指日次数应通过正式战斗写回：{writebackResult.ErrorCode}");
        EquipmentInstanceState writtenRing = writebackPort.CandidateParty
            ?.GetMemberState("hero")
            ?.equipment_state
            ?.GetEquippedInstance("ring_1");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                writtenRing,
                ring.UsageKey,
                ring.UsagePeriod,
                WorldTimeSystem.StepToDay(worldStep)
            ),
            3,
            "正式写回后的戒指实例应保留三段日用消费。"
        );
    }

    private void TestCallLightningSuccessAndFailureBranches()
    {
        AssertCallLightningBranch(saveRoll: 20, expectParalyzed: false, "豁免成功");
        AssertCallLightningBranch(saveRoll: 1, expectParalyzed: true, "豁免失败");
    }

    private void AssertCallLightningBranch(int saveRoll, bool expectParalyzed, string label)
    {
        using StormFixture fixture = StormFixture.Build(saveRoll, new[] { 10, 10, 10 });
        BattleUnitState holder = fixture.BuildSetUnit("call_" + saveRoll, Enumerable.Range(0, 10));
        PrimeUnit(holder, new Vector2I(3, 3));
        BattleUnitState enemy = BuildUnit("call_enemy_" + saveRoll, "enemy", new Vector2I(5, 3));
        enemy.attribute_snapshot.SetValue("agility", 10);
        BattleState state = fixture.SetupBattle("storm_call_" + saveRoll, holder, enemy, storm: true);
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry entry = FindEquipmentSkill(BuildAvailability(fixture, holder, state), CallSkillId);
        int hpBefore = enemy.GetCurrentHp();
        BattleEventBatch batch = fixture.Runtime.IssueCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, enemy, entry, CallSkillId)
        );
        _test.True(batch != null, $"引雷{label}命令应提交。logs={JoinLogs(batch)}");
        _test.Eq(
            enemy.GetCurrentHp(),
            hpBefore - 36,
            $"引雷{label}应承受完整3D10，并由雷暴项链追加1D6共鸣。"
        );
        _test.Eq(enemy.HasStatusEffect("paralyzed"), expectParalyzed, $"引雷{label}麻痹分支不符。");
        if (expectParalyzed)
            _test.Eq(enemy.GetStatusEffect("paralyzed")?.duration ?? -1, 60, "引雷失败麻痹应持续60TU。");
        EquipmentInstanceState cloak = holder.GetEquipmentView().GetEquippedInstance("cloak");
        _test.True(cloak.ability_usage_periods.Any(usage => usage.PeriodKind == "per_world_day" && usage.UsedCount == 1), "引雷应把每日次数写回斗篷实例。");
        _test.True(FindEquipmentSkill(BuildAvailability(fixture, holder, state), CallSkillId)?.IsSelectable == false, "引雷同日再次查询应耗尽。");
    }

    private void TestStormBottleAffectsEveryTeamAndSelf()
    {
        AssertBottleBranch(saveRoll: 20, expectedHolderDamage: 0, expectedOtherDamage: 0, expectProne: false, "豁免成功");
        AssertBottleBranch(saveRoll: 1, expectedHolderDamage: 13, expectedOtherDamage: 26, expectProne: true, "豁免失败");
    }

    private void AssertBottleBranch(
        int saveRoll,
        int expectedHolderDamage,
        int expectedOtherDamage,
        bool expectProne,
        string label
    )
    {
        using StormFixture fixture = StormFixture.Build(
            saveRoll,
            Enumerable.Repeat(10, 8).ToArray()
        );
        BattleUnitState holder = fixture.BuildSetUnit("bottle_" + saveRoll, Enumerable.Range(0, 10));
        PrimeUnit(holder, new Vector2I(3, 3));
        BattleUnitState ally = BuildUnit("bottle_ally_" + saveRoll, "ally", new Vector2I(4, 3));
        BattleUnitState enemy = BuildUnit("bottle_enemy_" + saveRoll, "enemy", new Vector2I(5, 3));
        foreach (BattleUnitState unit in new[] { holder, ally, enemy })
            unit.attribute_snapshot.SetValue("strength", 10);
        BattleState state = fixture.SetupBattle(
            "storm_bottle_" + saveRoll,
            new[] { holder, ally },
            new[] { enemy },
            storm: true
        );
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry entry = FindEquipmentSkill(BuildAvailability(fixture, holder, state), BottleSkillId);
        int holderHp = holder.GetCurrentHp();
        int allyHp = ally.GetCurrentHp();
        int enemyHp = enemy.GetCurrentHp();
        BattleEventBatch batch = fixture.Runtime.IssueCommand(BuildGroundCommand(holder, entry));
        _test.True(batch != null, $"风暴瓶{label}命令应提交。logs={JoinLogs(batch)}");
        _test.Eq(holder.GetCurrentHp(), holderHp - expectedHolderDamage, $"风暴瓶{label}应命中施法者且遵循其雷抗。");
        _test.Eq(ally.GetCurrentHp(), allyHp - expectedOtherDamage, $"风暴瓶{label}应命中友军。");
        _test.Eq(enemy.GetCurrentHp(), enemyHp - expectedOtherDamage, $"风暴瓶{label}应命中敌军。");
        foreach (BattleUnitState unit in new[] { holder, ally, enemy })
        {
            _test.Eq(unit.HasStatusEffect("prone"), expectProne, $"风暴瓶{label}的全阵营倒地分支不符。");
            if (expectProne)
                _test.Eq(unit.GetStatusEffect("prone")?.duration ?? -1, 60, "风暴瓶失败倒地应持续60TU。");
        }
        EquipmentInstanceState bottle = holder.GetEquipmentView().GetEquippedInstance("special_trinket");
        _test.True(bottle.ability_usage_periods.Any(usage => usage.PeriodKind == "per_world_day" && usage.UsedCount == 1), "风暴瓶应把每日次数写回饰品实例。");
    }

    private void TestProductionDailyUsageSurvivesSaveRoundTripAndReequip()
    {
        const int worldStep = 27;
        const int nextDayWorldStep = worldStep + WorldTimeSystem.StepsPerDay;
        using StormFixture fixture = StormFixture.Build(saveRoll: 20);
        BattleUnitState holder = fixture.BuildSetUnit("usage_roundtrip", Enumerable.Range(0, 10));

        EquipmentGrantedActionDefinition call = fixture.Bindings["binding.equipment.storm_walker.cloak"]
            .GrantedActions.Single();
        EquipmentMeleeBurstDefinition ring = fixture.Bindings["binding.equipment.storm_walker.ring_1"]
            .MeleeBursts.Single();
        EquipmentGrantedActionDefinition tailwind = fixture.Bindings["binding.equipment.storm_walker.ring_2"]
            .GrantedActions.Single();
        EquipmentGrantedActionDefinition bottle = fixture.Bindings["binding.equipment.storm_walker.trinket"]
            .GrantedActions.Single();

        CommitDailyUses(holder, "cloak", call.GrantedActionId, call.UsagePeriodKind, call.MaxUsesPerPeriod, worldStep);
        CommitDailyUses(holder, "ring_1", ring.UsageKey, ring.UsagePeriod, ring.MaxUses, worldStep);
        CommitDailyUses(holder, "ring_2", tailwind.GrantedActionId, tailwind.UsagePeriodKind, tailwind.MaxUsesPerPeriod, worldStep);
        CommitDailyUses(holder, "special_trinket", bottle.GrantedActionId, bottle.UsagePeriodKind, bottle.MaxUsesPerPeriod, worldStep);

        PartyState savedParty = StormFixture.BuildPartyState();
        savedParty.GetMemberState("hero").equipment_state = holder.GetEquipmentView().DuplicateState();
        PartyState restoredParty = new SaveSerializer().NormalizePartyState(savedParty);
        _test.True(restoredParty != null, "风暴行者装备实例日用账本应通过正式存档规范化往返。");
        if (restoredParty == null)
            return;

        EquipmentState restoredEquipment = restoredParty.GetMemberState("hero")?.equipment_state;
        EquipmentInstanceState detachedRing = restoredEquipment?.PopEquippedInstance("ring_1");
        _test.True(detachedRing != null, "存档恢复后应能取下原雷霆戒指实例。");
        if (detachedRing == null)
            return;
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(detachedRing, ring.UsageKey, ring.UsagePeriod, WorldTimeSystem.StepToDay(worldStep)),
            3,
            "雷霆戒指每日三段计数应由装备实例跨存档保留。"
        );
        _test.True(
            restoredEquipment.SetEquippedEntry("ring_1", "acc_storm_walker_ring_1_6", new[] { new StringName("ring_1") }, detachedRing),
            "原雷霆戒指实例应可重新装备。"
        );

        BattleUnitState restoredHolder = BuildUnit("usage_restored", "ally", new Vector2I(1, 1));
        restoredHolder.SetEquipmentView(restoredEquipment);
        AssertDailyUseBoundary(restoredHolder, "cloak", call.GrantedActionId, call.UsagePeriodKind, call.MaxUsesPerPeriod, worldStep, nextDayWorldStep, "引雷");
        AssertDailyUseBoundary(restoredHolder, "ring_1", ring.UsageKey, ring.UsagePeriod, ring.MaxUses, worldStep, nextDayWorldStep, "雷霆戒指三段");
        AssertDailyUseBoundary(restoredHolder, "ring_2", tailwind.GrantedActionId, tailwind.UsagePeriodKind, tailwind.MaxUsesPerPeriod, worldStep, nextDayWorldStep, "顺风");
        AssertDailyUseBoundary(restoredHolder, "special_trinket", bottle.GrantedActionId, bottle.UsagePeriodKind, bottle.MaxUsesPerPeriod, worldStep, nextDayWorldStep, "风暴瓶");
        _test.Eq(
            restoredHolder.GetEquipmentView().GetEquippedInstance("ring_1")?.instance_id ?? new StringName(""),
            detachedRing.instance_id,
            "脱装重装应保留同一雷霆戒指实例身份。"
        );
    }

    private void CommitDailyUses(
        BattleUnitState holder,
        StringName slotId,
        StringName usageKey,
        EquipmentAbilityUsagePeriodKind period,
        int maximum,
        int worldStep
    )
    {
        StringName instanceId = holder.GetEquipmentView().GetEquippedInstanceId(slotId);
        for (int index = 0; index < maximum; index++)
            _test.True(EquipmentAbilityUsageRuntime.TryCommitPeriodUse(holder, instanceId, usageKey, period, maximum, worldStep), $"{usageKey} 第{index + 1}次日用应成功记账。");
        _test.False(EquipmentAbilityUsageRuntime.TryCommitPeriodUse(holder, instanceId, usageKey, period, maximum, worldStep), $"{usageKey} 当日额度耗尽后不得再次记账。");
    }

    private void AssertDailyUseBoundary(
        BattleUnitState holder,
        StringName slotId,
        StringName usageKey,
        EquipmentAbilityUsagePeriodKind period,
        int maximum,
        int worldStep,
        int nextDayWorldStep,
        string label
    )
    {
        EquipmentInstanceState instance = holder.GetEquipmentView().GetEquippedInstance(slotId);
        StringName instanceId = instance?.instance_id ?? new StringName("");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(instance, usageKey, period, WorldTimeSystem.StepToDay(worldStep)),
            maximum,
            $"{label}保存加载后应保留精确日用次数。"
        );
        _test.False(EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(holder, instanceId, usageKey, period, maximum, worldStep), $"{label}保存加载后同日仍应耗尽。");
        _test.True(EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(holder, instanceId, usageKey, period, maximum, nextDayWorldStep), $"{label}只应在下一世界日恢复额度。");
    }

    private static BattleSkillAvailabilityView BuildAvailability(
        StormFixture fixture,
        BattleUnitState holder,
        BattleState state
    ) => new BattleSkillAvailabilityService(fixture.Skills, fixture.Bindings, fixture.Items)
        .BuildView(new BattleSkillAvailabilityQuery
        {
            User = holder,
            IncludeKnownSkills = false,
            IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
            WorldStep = 27,
            BattleState = state,
        });

    private static BattleAvailableSkillEntry FindEquipmentSkill(
        BattleSkillAvailabilityView view,
        StringName skillId
    ) => view?.SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);

    private static BattleCommand BuildGroundCommand(
        BattleUnitState holder,
        BattleAvailableSkillEntry entry
    ) => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = holder?.unit_id ?? new StringName(""),
        skill_entry_id = entry?.EntryRef.SkillEntryId ?? new StringName(""),
        skill_id = entry?.EntryRef.SkillId ?? new StringName(""),
        target_coord = holder?.GetAnchorCoord() ?? Vector2I.Zero,
    };

    private static EquipmentState BuildEquipment(string label, IEnumerable<int> indexes)
    {
        var equipment = new EquipmentState();
        foreach (int index in indexes)
        {
            (StringName itemId, StringName slotId) = Members[index];
            equipment.SetEquippedEntry(
                slotId,
                itemId,
                new[] { slotId },
                EquipmentInstanceState.CreateInstance(itemId, $"eq_storm_{label}_{itemId}")
            );
        }
        return equipment;
    }

    private static void PrimeUnit(BattleUnitState unit, Vector2I coord)
    {
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 200);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.SetCombatResources(hp: 200, mp: 30, stamina: 30, aura: 0, ap: 3, movePoints: 20);
        unit.SetAnchorCoord(coord);
        unit.SetUnarmedWeaponProjectionTyped(
            "physical_slash",
            new WeaponDice { dice_count = 1, dice_sides = 6 },
            1
        );
    }

    private static BattleUnitState BuildUnit(StringName id, StringName faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 200);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 200);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private static void ForceUnitActing(BattleState state, BattleUnitState unit)
    {
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = unit.unit_id;
    }

    private static string JoinLogs(BattleEventBatch batch) =>
        string.Join(" | ", batch?.LogLinesTyped ?? Array.Empty<string>());

    private static string JoinLogs(BattlePreview preview) =>
        string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>());

    private sealed class CaptureWritebackPort : IGameRuntimeBattleWritebackPort
    {
        internal PartyState CandidateParty { get; private set; }

        public void ApplyBattleLocalPartyState(PartyState candidateParty) =>
            CandidateParty = candidateParty;

        public void ReportBattleLocalWritebackInvariantFailure(
            string statusMessage,
            string contextJson
        ) { }
    }

    private sealed class StormFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private readonly PartyState _party;
        private bool _disposed;

        private StormFixture(
            CharacterManagementModule characters,
            PartyState party,
            BattleRuntimeModule runtime,
            ContentSnapshot snapshot
        )
        {
            _characters = characters;
            _party = party;
            Runtime = runtime;
            Items = snapshot.Items;
            Skills = snapshot.Skills;
            GearSets = snapshot.GearSets;
            Bindings = snapshot.EquipmentAbilityBindings;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal IReadOnlyDictionary<StringName, ItemDefinition> Items { get; }
        internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }
        internal IReadOnlyDictionary<StringName, GearSetDefinition> GearSets { get; }
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings { get; }
        internal PartyState PartyState => _party;

        internal static StormFixture Build(int saveRoll, IEnumerable<int> damageRolls = null)
        {
            CharacterManagementModule characters = null;
            BattleRuntimeModule runtime = null;
            try
            {
                ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
                PartyState party = BuildPartyState();
                characters = new CharacterManagementModule();
                characters.setup(
                    party,
                    snapshot.Skills,
                    snapshot.Professions,
                    snapshot.Achievements,
                    snapshot.Items,
                    snapshot.Quests,
                    snapshot.Traits,
                    null,
                    new ProgressionIdentityCatalogData(),
                    snapshot.GearSets
                );
                runtime = new BattleRuntimeModule();
                runtime.setup(
                    characters,
                    snapshot.Skills,
                    item_defs: snapshot.Items,
                    trait_defs: snapshot.Traits,
                    equipment_ability_bindings: snapshot.EquipmentAbilityBindings
                );
                using var rolls = new GArray();
                foreach (int roll in damageRolls ?? Array.Empty<int>())
                    rolls.Add(roll);
                BattleTestFixture.ConfigureDamageResolverForTests(
                    runtime,
                    new FixedSaveRollDamageResolver(rolls, saveRoll)
                );
                return new StormFixture(characters, party, runtime, snapshot);
            }
            catch
            {
                BattleTestFixture.DisposeRuntime(runtime);
                characters?.Dispose();
                throw;
            }
        }

        internal BattleUnitState BuildSetUnit(string label, IEnumerable<int> indexes)
        {
            PartyMemberState member = _party.GetMemberState("hero");
            member.equipment_state = BuildEquipment(label, indexes);
            IReadOnlyList<BattleUnitState> units = Runtime._unit_factory.BuildAllyUnits(_party, null);
            if (units.Count != 1)
                throw new InvalidOperationException("Storm Walker fixture must build one ally.");
            units[0].faction_id = "ally";
            return units[0];
        }

        internal BattleState SetupBattle(
            StringName battleId,
            BattleUnitState holder,
            BattleUnitState enemy,
            bool storm
        ) => SetupBattle(battleId, new[] { holder }, new[] { enemy }, storm);

        internal BattleState SetupBattle(
            StringName battleId,
            IReadOnlyList<BattleUnitState> allies,
            IReadOnlyList<BattleUnitState> enemies,
            bool storm
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(9, 9));
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary
                    {
                        ["world_step"] = 27,
                        ["global_environment_tags"] = storm
                            ? new GArray { "storm" }
                            : new GArray(),
                    }
                )
            );
            BattleTestFixture.InstallUnits(state, allies, enemies);
            Runtime.SetupStateForTests(state);
            return state;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characters?.Dispose();
        }

        internal static PartyState BuildPartyState()
        {
            var party = new PartyState();
            var member = new PartyMemberState
            {
                member_id = "hero",
                display_name = "Hero",
                progression = new UnitProgress { unit_id = "hero", display_name = "Hero" },
                equipment_state = new EquipmentState(),
            };
            party.SetMemberState(member);
            party.active_member_ids.Add("hero");
            party.leader_member_id = "hero";
            party.main_character_member_id = "hero";
            return party;
        }
    }

    private sealed partial class FixedSaveRollDamageResolver : FixedRollDamageResolver
    {
        private readonly int _saveRoll;

        internal FixedSaveRollDamageResolver(GArray damageRolls, int saveRoll)
            : base(damageRolls)
        {
            _saveRoll = Math.Clamp(saveRoll, 1, 20);
        }

        internal override AttackEffectResolutionResult ResolveEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            DamageResolutionContext context
        ) => base.ResolveEffects(
            sourceUnit,
            targetUnit,
            effectDefinitions,
            (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(
                new[] { _saveRoll, _saveRoll, _saveRoll, _saveRoll }
            )
        );
    }
}
