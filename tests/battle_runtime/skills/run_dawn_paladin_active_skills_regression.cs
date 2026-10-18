using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

public partial class run_dawn_paladin_active_skills_regression : LifecycleTestSceneTree
{
    private static readonly StringName DreadSkillId = "equipment_dawn_paladin_dread";
    private static readonly StringName AvatarSkillId = "equipment_dawn_paladin_avatar";
    private static readonly StringName DreadGrantId = "grant.dawn_paladin.dread";
    private static readonly StringName AvatarGrantId = "grant.dawn_paladin.avatar";
    private static readonly StringName AvatarStatusId = "dawn_paladin_avatar";
    private readonly TestHarness _test = new();
    private ContentSnapshot _snapshot;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _snapshot = GameSessionTestFactory.GetProcessSnapshot();
            TestProductionDefinitionsAndDynamicDc();
            TestAutomaticSelectionOrderCapAndExecution();
            TestFootprintRangeLosBarrierAndEmptyRejection();
            TestSuccessfulSaveAndFearImmunityKeepDamageIndependent();
            TestEquipmentDreadEmptyRejectionPreservesDailyUseAndResources();
            TestEquipmentOriginDoesNotReceiveSetDamageDiceAndConsumesGrant();
            TestAvatarGrantExecutionAndDailyLifecycle();
            TestAvatarFormEndsOnThresholdLossAndDoesNotReturnAfterRevive();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Dawn paladin active skills regression"));
    }

    private void TestProductionDefinitionsAndDynamicDc()
    {
        SkillDefinition dread = RequiredSkill(DreadSkillId);
        CombatSkillDefinition combat = dread.CombatProfile;
        _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.NearbyUnits,
            "黎明威压应使用通用 nearby_units 自动目标模式。");
        _test.Eq(combat.TargetFilterKind, BattleTargetFilter.Enemy, "黎明威压只能选择敌军。");
        _test.Eq(combat.RangeValue, 6, "黎明威压应以施法者为中心检查 6 格范围。");
        _test.Eq(combat.MinTargetCount, 1, "黎明威压至少需要一个合法目标。");
        _test.Eq(combat.MaxTargetCount, 4, "黎明威压最多自动选择四个目标。");
        _test.True(combat.RequiresLos, "黎明威压应要求逐目标视线。");
        _test.True(combat.RequiredTargetCreatureTypeTags.Contains(new StringName("fiend")), "目标类型应接受 fiend。");
        _test.True(combat.RequiredTargetCreatureTypeTags.Contains(new StringName("undead")), "目标类型应接受 undead。");

        CombatEffectDefinition damage = RequiredDamageEffect(dread);
        _test.Eq(damage.DiceCount, 3, "黎明威压伤害骰应为 3D8。");
        _test.Eq(damage.DiceSides, 8, "黎明威压伤害骰应为 3D8。");
        _test.Eq(damage.DamageTag, new StringName("radiant"), "黎明威压应造成光耀伤害。");
        _test.Eq(damage.SaveDcModeKind, BattleSaveDcMode.CasterSpell, "豁免 DC 应动态读取施法者。");
        _test.Eq(damage.SaveDcSourceAbility, new StringName("willpower"), "动态 DC 应读取意志。");
        _test.Eq(damage.SaveDcBonus, 2, "额外 +2 应把基础公式从 8 提升到 10。");
        _test.True(damage.SavePartialOnSuccess, "豁免成功应承受一半伤害。");
        _test.Eq(damage.SaveFailureStatusId, new StringName("frightened"), "豁免失败应尝试施加恐惧。");
        _test.Eq(damage.SaveTag, new StringName("magic"), "伤害豁免不得被 frightened 免疫整体短路。");

        BattleUnitState caster = Unit("dc_caster", "ally", new Vector2I(1, 1), 100);
        caster.attribute_snapshot.SetValue("willpower", 18);
        caster.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.SpellProficiencyBonus),
            3
        );
        BattleUnitState target = Unit("dc_target", "enemy", new Vector2I(2, 1), 100, "undead");
        BattleSaveResult failed = BattleSaveResolver.ResolveSaveResult(
            caster,
            target,
            damage,
            BattleSaveContext.WithSaveRollOverride(16)
        );
        _test.Eq(failed.Dc, 17, "DC 应为 10 + 意志修正 4 + 法术熟练 3。");
        _test.False(failed.Success, "低于动态 DC 的意志豁免应失败。");

        SkillDefinition avatar = RequiredSkill(AvatarSkillId);
        _test.Eq(avatar.CombatProfile.TargetSelectionModeKind, BattleTargetSelectionMode.Self,
            "晨光化身应复用 self 入口。");
        _test.Eq(avatar.CombatProfile.ApCost, 2, "晨光化身应消耗 2 AP。");
        _test.Eq(avatar.CombatProfile.MpCost, 0, "晨光化身不消耗 MP。");
        _test.Eq(avatar.CombatProfile.EffectDefinitions.Count, 0,
            "晨光化身技能本体不得复制装备 on_granted 状态与临时生命效果。");

        BattleAiSkillAffordanceRecord affordance = new BattleAiSkillAffordanceClassifier()
            .ClassifySkill(dread, 1);
        _test.True(affordance.is_generatable, "AI 应能生成 nearby_units 技能候选。");
        _test.True(affordance.affordances.Contains("nearby_units"), "AI 分类应保留自动近距目标语义。");
    }

    private void TestAutomaticSelectionOrderCapAndExecution()
    {
        SkillDefinition dread = RequiredSkill(DreadSkillId);
        BattleUnitState caster = ReadyCaster("order_caster", new Vector2I(1, 1), dread);
        BattleUnitState a = Unit("a_undead", "enemy", new Vector2I(2, 1), 100, "undead");
        BattleUnitState b = Unit("b_fiend", "enemy", new Vector2I(1, 3), 100, "fiend");
        BattleUnitState c = Unit("c_undead", "enemy", new Vector2I(4, 1), 100, "undead");
        BattleUnitState d = Unit("d_fiend", "enemy", new Vector2I(1, 5), 100, "fiend");
        BattleUnitState e = Unit("e_undead", "enemy", new Vector2I(6, 1), 100, "undead");
        BattleUnitState beast = Unit("near_beast", "enemy", new Vector2I(2, 2), 100, "beast");
        BattleUnitState taggedAlly = Unit("tagged_ally", "ally", new Vector2I(1, 2), 100, "fiend");

        using BattleTestFixture fixture = CreateFixture(
            "dawn_dread_order",
            new Vector2I(10, 10),
            new[] { caster, taggedAlly },
            new[] { e, beast, d, c, b, a },
            new FixedFailedSaveDamageResolver(new GArray { 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8 }, new GArray())
        );
        using BattleCommandLease commandLease = LeaseAutomaticCommand(caster, BattleSkillEntryIds.KnownSkill(DreadSkillId));
        BattleCommand command = commandLease.Command;
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, $"四个自动目标应允许施放。logs={JoinLogs(preview)}");
            AssertTargetIds(preview, a.unit_id, b.unit_id, c.unit_id, d.unit_id);
            _test.False(preview.TargetUnitIdsTyped.Contains(e.unit_id), "第五个合法目标不得突破上限。");
            _test.False(preview.TargetUnitIdsTyped.Contains(beast.unit_id), "非邪魔/亡灵不得进入目标集。");
            _test.False(preview.TargetUnitIdsTyped.Contains(taggedAlly.unit_id), "友军即使带目标标签也不得进入目标集。");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }

        using BattleCommandLease aiCommandLease = LeaseAutomaticCommand(
            caster,
            BattleSkillEntryIds.KnownSkill(DreadSkillId)
        );
        BattleCommand aiCommand = aiCommandLease.Command;
        aiCommand.target_unit_id = c.unit_id;
        aiCommand.target_coord = c.GetAnchorCoord();
        BattlePreview aiPreview = fixture.Runtime.PreviewCommand(aiCommand);
        try
        {
            _test.True(aiPreview?.allowed == true, "AI 的单目标种子命令应能进入 nearby_units 规范预览。");
            AssertTargetIds(aiPreview, a.unit_id, b.unit_id, c.unit_id, d.unit_id);
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(aiPreview);
        }

        int apBefore = caster.GetCurrentAp();
        fixture.Runtime.IssueCommand(aiCommand)?.Dispose();
        _test.Eq(caster.GetCurrentAp(), apBefore - 2, "AI 种子命令正式提交后只扣一次 2 AP。");
        foreach (BattleUnitState target in new[] { a, b, c, d })
        {
            _test.Eq(target.GetCurrentHp(), 76, $"{target.unit_id} 应承受一次 3D8 光耀伤害。");
            _test.True(target.HasStatusEffect("frightened"), $"{target.unit_id} 豁免失败应恐惧 60 TU。");
            _test.Eq(target.GetStatusEffect("frightened")?.duration ?? 0, 60, "恐惧持续时间应为 60 TU。");
        }
        _test.Eq(e.GetCurrentHp(), 100, "上限之外的第五个合法单位不得受伤。");
    }

    private void TestFootprintRangeLosBarrierAndEmptyRejection()
    {
        SkillDefinition dread = RequiredSkill(DreadSkillId);
        BattleUnitState footprintCaster = ReadyCaster("footprint_caster", new Vector2I(9, 1), dread);
        BattleUnitState large = Unit("large_undead", "enemy", new Vector2I(1, 1), 100, "undead");
        large.RestoreGeometryForMutationSnapshotExact(
            BattleUnitGeometrySnapshot.Present(
                large.GetAnchorCoord(),
                BattleUnitState.BodySizeHuge,
                "huge",
                new Vector2I(3, 3),
                new Vector2IList
                {
                    new Vector2I(1, 1), new Vector2I(2, 1), new Vector2I(3, 1),
                    new Vector2I(1, 2), new Vector2I(2, 2), new Vector2I(3, 2),
                    new Vector2I(1, 3), new Vector2I(2, 3), new Vector2I(3, 3),
                }
            )
        );
        using (BattleTestFixture fixture = CreateFixture(
            "dawn_dread_footprint", new Vector2I(12, 6), new[] { footprintCaster }, new[] { large }))
        using (BattleCommandLease commandLease = LeaseAutomaticCommand(footprintCaster, BattleSkillEntryIds.KnownSkill(DreadSkillId)))
        {
            BattleCommand command = commandLease.Command;
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            try
            {
                _test.True(preview?.allowed == true, "锚点相距 8、footprint 最近边相距 6 的目标应合法。");
                AssertTargetIds(preview, large.unit_id);
            }
            finally { BattleTestFixture.DisposeBattlePreview(preview); }
        }

        BattleUnitState losCaster = ReadyCaster("los_caster", new Vector2I(1, 1), dread);
        BattleUnitState losBlocked = Unit("a_los_blocked", "enemy", new Vector2I(3, 1), 100, "undead");
        BattleUnitState losClear = Unit("b_los_clear", "enemy", new Vector2I(1, 4), 100, "fiend");
        using (BattleTestFixture fixture = CreateFixture(
            "dawn_dread_los", new Vector2I(8, 8), new[] { losCaster }, new[] { losBlocked, losClear }))
        using (BattleCommandLease commandLease = LeaseAutomaticCommand(losCaster, BattleSkillEntryIds.KnownSkill(DreadSkillId)))
        {
            BattleCommand command = commandLease.Command;
            fixture.State.PutTemporaryEdgeFeature(new BattleTemporaryEdgeFeatureState
            {
                OriginCoord = new Vector2I(1, 1),
                Direction = Vector2I.Right,
                BindingId = "dawn_dread_los_wall",
                ActionId = "dawn_dread_los_wall",
                CreatedAtTu = 0,
                ExpiresAtTu = 100,
                Feature = BattleEdgeFeatureState.MakeWall(),
            }, false, 0);
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            try
            {
                _test.True(preview?.allowed == true, "遮挡一个目标时仍应选择其余合法目标。");
                AssertTargetIds(preview, losClear.unit_id);
            }
            finally { BattleTestFixture.DisposeBattlePreview(preview); }
        }

        BattleUnitState barrierCaster = ReadyCaster("barrier_caster", new Vector2I(1, 1), dread);
        BattleUnitState barrierBlocked = Unit("a_barrier_blocked", "enemy", new Vector2I(3, 1), 100, "undead");
        BattleUnitState barrierClear = Unit("b_barrier_clear", "enemy", new Vector2I(1, 4), 100, "fiend");
        using (BattleTestFixture fixture = CreateFixture(
            "dawn_dread_barrier", new Vector2I(8, 8), new[] { barrierCaster }, new[] { barrierBlocked, barrierClear }))
        using (BattleCommandLease commandLease = LeaseAutomaticCommand(barrierCaster, BattleSkillEntryIds.KnownSkill(DreadSkillId)))
        {
            BattleCommand command = commandLease.Command;
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "dawn_dread_target_barrier",
                ProfileId = "dawn_dread_target_barrier",
                SourceUnitId = "other",
                AnchorCoord = barrierBlocked.GetAnchorCoord(),
                RadiusCells = 0,
                AreaPattern = "diamond",
                RemainingTu = 100,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "wall", Order = 1 } });
            fixture.State.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            try
            {
                _test.True(preview?.allowed == true, "屏障阻断一个目标时仍应选择其余合法目标。");
                AssertTargetIds(preview, barrierClear.unit_id);
            }
            finally { BattleTestFixture.DisposeBattlePreview(preview); }
        }

        BattleUnitState emptyCaster = ReadyCaster("empty_caster", new Vector2I(1, 1), dread);
        BattleUnitState wrongType = Unit("empty_beast", "enemy", new Vector2I(2, 1), 100, "beast");
        using (BattleTestFixture fixture = CreateFixture(
            "dawn_dread_empty", new Vector2I(12, 12), new[] { emptyCaster }, new[] { wrongType }))
        using (BattleCommandLease commandLease = LeaseAutomaticCommand(emptyCaster, BattleSkillEntryIds.KnownSkill(DreadSkillId)))
        {
            BattleCommand command = commandLease.Command;
            int apBefore = emptyCaster.GetCurrentAp();
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            try
            {
                _test.False(preview?.allowed == true, "没有邪魔或亡灵目标时预览应拒绝。");
                _test.True(JoinLogs(preview).Contains("没有符合条件", StringComparison.Ordinal),
                    "零目标拒绝应给出明确原因。");
            }
            finally { BattleTestFixture.DisposeBattlePreview(preview); }
            fixture.Runtime.IssueCommand(command)?.Dispose();
            _test.Eq(emptyCaster.GetCurrentAp(), apBefore, "零合法目标不得扣 AP。");
        }
    }

    private void TestSuccessfulSaveAndFearImmunityKeepDamageIndependent()
    {
        SkillDefinition dread = RequiredSkill(DreadSkillId);
        BattleUnitState successCaster = ReadyCaster("success_caster", new Vector2I(1, 1), dread);
        BattleUnitState successTarget = Unit("success_undead", "enemy", new Vector2I(2, 1), 100, "undead");
        using (BattleTestFixture fixture = CreateFixture(
            "dawn_dread_success", new Vector2I(6, 6), new[] { successCaster }, new[] { successTarget },
            new FixedSuccessfulSaveDamageResolver()))
        using (BattleCommandLease commandLease = LeaseAutomaticCommand(successCaster, BattleSkillEntryIds.KnownSkill(DreadSkillId)))
        {
            BattleCommand command = commandLease.Command;
            fixture.Runtime.IssueCommand(command)?.Dispose();
            _test.Eq(successTarget.GetCurrentHp(), 88, "意志豁免成功应承受 3D8 最大值的一半 12 点。");
            _test.False(successTarget.HasStatusEffect("frightened"), "豁免成功不得恐惧。");
        }

        BattleUnitState immuneCaster = ReadyCaster("immune_caster", new Vector2I(1, 1), dread);
        BattleUnitState immuneTarget = Unit("immune_fiend", "enemy", new Vector2I(2, 1), 100, "fiend");
        immuneTarget.AddSaveImmunityTagTyped("frightened");
        using (BattleTestFixture fixture = CreateFixture(
            "dawn_dread_immune", new Vector2I(6, 6), new[] { immuneCaster }, new[] { immuneTarget },
            new FixedFailedSaveDamageResolver(new GArray { 8, 8, 8 }, new GArray())))
        using (BattleCommandLease commandLease = LeaseAutomaticCommand(immuneCaster, BattleSkillEntryIds.KnownSkill(DreadSkillId)))
        {
            BattleCommand command = commandLease.Command;
            fixture.Runtime.IssueCommand(command)?.Dispose();
            _test.Eq(immuneTarget.GetCurrentHp(), 76, "恐惧免疫目标仍应承受完整 3D8 光耀伤害。");
            _test.False(immuneTarget.HasStatusEffect("frightened"), "恐惧免疫目标不得获得 frightened。");
        }
    }

    private void TestEquipmentOriginDoesNotReceiveSetDamageDiceAndConsumesGrant()
    {
        using DawnEquipmentFixture fixture = DawnEquipmentFixture.Build(_snapshot);
        BattleUnitState caster = fixture.BuildDreadEquippedUnit();
        BattleUnitState target = Unit("equipment_origin_fiend", "enemy", new Vector2I(2, 1), 100, "fiend");
        BattleState state = fixture.SetupBattle(caster, target);
        BattleAvailableSkillEntry entry = fixture.FindEntry(caster, state, DreadSkillId, worldStep: 0);
        _test.Eq(entry.EntryRef.SourceKind, BattleSkillEntrySourceKind.EquipmentSkill,
            "黎明威压应以 equipment_skill 来源执行。");
        _test.Eq(entry.EquipmentGrantedActionId, DreadGrantId, "每日次数应归属 granted action。");
        _test.True(entry.IsSelectable, "未使用的世界日次数应可选。");

        using BattleCommandLease commandLease = LeaseAutomaticCommand(caster, entry.EntryRef.SkillEntryId);
        BattleCommand command = commandLease.Command;
        fixture.Runtime.IssueCommand(command)?.Dispose();
        _test.Eq(target.GetCurrentHp(), 76,
            "装备来源黎明威压只能造成自身 3D8；护手、戒指和化身的套装附伤不得回灌。");
        _test.Eq(caster.GetCurrentAp(), 2, "装备入口成功提交后应支付 2 AP。");

        BattleAvailableSkillEntry spent = fixture.FindEntry(caster, state, DreadSkillId, worldStep: 0);
        _test.False(spent.IsSelectable, "同一世界日内 granted action 次数应在成功提交后耗尽。");
    }

    private void TestEquipmentDreadEmptyRejectionPreservesDailyUseAndResources()
    {
        using DawnEquipmentFixture fixture = DawnEquipmentFixture.Build(_snapshot);
        BattleUnitState caster = fixture.BuildDreadEquippedUnit();
        caster.SetCurrentMp(37);
        BattleUnitState wrongType = Unit(
            "equipment_empty_beast",
            "enemy",
            new Vector2I(2, 1),
            100,
            "beast"
        );
        BattleState state = fixture.SetupBattle(caster, wrongType);
        BattleAvailableSkillEntry entry = fixture.FindEntry(
            caster,
            state,
            DreadSkillId,
            worldStep: 0
        );
        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();

        using (BattleCommandLease commandLease = LeaseAutomaticCommand(
            caster,
            entry.EntryRef.SkillEntryId
        ))
        {
            fixture.Runtime.IssueCommand(commandLease.Command)?.Dispose();
        }

        _test.Eq(caster.GetCurrentAp(), apBefore, "装备黎明威压零目标拒绝不得扣 AP。");
        _test.Eq(caster.GetCurrentMp(), mpBefore, "装备黎明威压零目标拒绝不得扣 MP。");
        BattleAvailableSkillEntry stillAvailable = fixture.FindEntry(
            caster,
            state,
            DreadSkillId,
            worldStep: 0
        );
        _test.True(stillAvailable.IsSelectable, "零目标拒绝不得写入装备每日次数。");
    }

    private void TestAvatarGrantExecutionAndDailyLifecycle()
    {
        using DawnEquipmentFixture fixture = DawnEquipmentFixture.Build(
            _snapshot,
            additionalMemberIds: new StringName[]
            {
                "avatar_ally_a",
                "avatar_ally_b",
                "avatar_ally_c",
            }
        );
        BattleUnitState caster = fixture.BuildSetUnit(10);
        caster.SetAnchorCoord(new Vector2I(2, 2));
        caster.attribute_snapshot.SetValue("hp_max", 300);
        caster.attribute_snapshot.SetValue("willpower_modifier", 4);
        caster.SetCurrentHp(300);
        caster.SetCurrentMp(75);
        BattleUnitState allyA = fixture.BuildPartyUnit(
            "avatar_ally_a",
            new Vector2I(2, 3),
            200
        );
        BattleUnitState allyB = fixture.BuildPartyUnit(
            "avatar_ally_b",
            new Vector2I(3, 2),
            400
        );
        BattleUnitState allyC = fixture.BuildPartyUnit(
            "avatar_ally_c",
            new Vector2I(4, 2),
            1000
        );
        foreach (BattleUnitState ally in new[] { allyA, allyB, allyC })
        {
            ally.attribute_snapshot.SetValue("hp_max", ally.GetCurrentHp());
            ally.attribute_snapshot.SetValue("willpower", 10);
        }
        BattleUnitState enemy = Unit("avatar_enemy", "enemy", new Vector2I(7, 7), 100, "fiend");
        BattleState state = fixture.SetupBattle(
            new[] { caster, allyA, allyB, allyC },
            new[] { enemy },
            worldStep: 0
        );

        BattleAvailableSkillEntry entry = fixture.FindEntry(caster, state, AvatarSkillId, worldStep: 0);
        _test.Eq(entry.EntryRef.SourceKind, BattleSkillEntrySourceKind.EquipmentSkill,
            "晨光化身应通过十件套 equipment_skill 入口执行。");
        _test.Eq(entry.EquipmentGrantedActionId, AvatarGrantId, "晨光化身每日次数应归 granted action 所有。");
        _test.True(entry.IsSelectable, "十件套的未使用晨光化身入口应可选。");

        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();
        using (BattleCommandLease commandLease = LeaseSelfCommand(caster, entry.EntryRef.SkillEntryId, AvatarSkillId))
            fixture.Runtime.IssueCommand(commandLease.Command)?.Dispose();
        _test.Eq(caster.GetCurrentAp(), apBefore - 2, "晨光化身正式提交应支付 2 AP。");
        _test.Eq(caster.GetCurrentMp(), mpBefore, "晨光化身正式提交不得消耗 MP。");
        BattleStatusEffectState avatar = caster.GetStatusEffect(AvatarStatusId);
        _test.True(avatar != null && avatar.stacks == 1, "装备 on_granted reaction 应创建真实晨光化身状态。");
        _test.Eq(avatar?.duration ?? 0, 300, "晨光化身状态应持续 300 TU。");
        foreach (BattleUnitState ally in new[] { caster, allyA, allyB, allyC })
        {
            BattleUnitTemporaryHitPointSnapshot temp = BattleTemporaryHitPointService.Read(ally, 0);
            _test.True(temp.Remaining > 0, $"{ally.unit_id} 应从真实 granted action 获得临时生命。");
            _test.Eq(temp.ExpiresTu, 300, $"{ally.unit_id} 的晨光化身临时生命应持续 300 TU。");
        }

        BattleAvailableSkillEntry spent = fixture.FindEntry(caster, state, AvatarSkillId, worldStep: 0);
        _test.False(spent.IsSelectable, "同一世界日的晨光化身入口应在首次成功提交后耗尽。");

        PartyState writtenBack = fixture.WriteBackParty(state);
        PartyState restored = new SaveSerializer().NormalizePartyState(writtenBack);
        _test.True(restored != null, "晨光化身每日用量应通过正式保存归一化。" );
        if (restored != null)
        {
            using (DawnEquipmentFixture restoredFixture = DawnEquipmentFixture.Build(
                _snapshot,
                restored
            ))
            {
                BattleUnitState restoredCaster = restoredFixture.BuildExistingPartyUnit();
                BattleUnitState restoredEnemy = Unit(
                    "avatar_restored_enemy",
                    "enemy",
                    new Vector2I(7, 7),
                    100,
                    "fiend"
                );
                BattleState restoredState = restoredFixture.SetupBattle(
                    restoredCaster,
                    restoredEnemy
                );
                BattleAvailableSkillEntry restoredEntry = restoredFixture.FindEntry(
                    restoredCaster,
                    restoredState,
                    AvatarSkillId,
                    worldStep: 0
                );
                _test.False(
                    restoredEntry.IsSelectable,
                    "晨光化身保存读回后同一世界日仍应耗尽。"
                );
            }

            using DawnEquipmentFixture nextDayFixture = DawnEquipmentFixture.Build(
                _snapshot,
                restored
            );
            BattleUnitState nextDayCaster = nextDayFixture.BuildExistingPartyUnit();
            BattleUnitState nextDayEnemy = Unit(
                "avatar_next_day_enemy",
                "enemy",
                new Vector2I(7, 7),
                100,
                "fiend"
            );
            BattleState nextDayState = nextDayFixture.SetupBattle(
                new[] { nextDayCaster },
                new[] { nextDayEnemy },
                worldStep: WorldTimeSystem.StepsPerDay
            );
            BattleAvailableSkillEntry nextDay = nextDayFixture.FindEntry(
                nextDayCaster,
                nextDayState,
                AvatarSkillId,
                WorldTimeSystem.StepsPerDay
            );
            _test.True(
                nextDay.IsSelectable,
                $"跨到下一世界日的新战斗后晨光化身入口应再次可用。reason={nextDay.DisabledReason}"
            );
            using (
                BattleCommandLease nextDayLease = LeaseSelfCommand(
                    nextDayCaster,
                    nextDay.EntryRef.SkillEntryId,
                    AvatarSkillId
                )
            )
            {
                nextDayFixture.Runtime.IssueCommand(nextDayLease.Command)?.Dispose();
            }
            _test.Eq(nextDayCaster.GetCurrentAp(), 2, "次日新战斗恢复的晨光化身应可再次正式提交。");
        }

        caster.SetCurrentAp(4);
        using (BattleCommandLease staleLease = LeaseSelfCommand(caster, entry.EntryRef.SkillEntryId, AvatarSkillId))
            fixture.Runtime.IssueCommand(staleLease.Command)?.Dispose();
        _test.Eq(caster.GetCurrentAp(), 4, "同日重放旧晨光化身入口应拒绝且不扣 AP。");
    }

    private void TestAvatarFormEndsOnThresholdLossAndDoesNotReturnAfterRevive()
    {
        using (DawnEquipmentFixture fixture = DawnEquipmentFixture.Build(_snapshot))
        {
            BattleUnitState caster = fixture.BuildSetUnit(10);
            BattleUnitState enemy = Unit("avatar_threshold_enemy", "enemy", new Vector2I(6, 6), 100, "fiend");
            BattleState state = fixture.SetupBattle(caster, enemy);
            BattleAvailableSkillEntry entry = fixture.FindEntry(caster, state, AvatarSkillId, worldStep: 0);
            using (BattleCommandLease commandLease = LeaseSelfCommand(caster, entry.EntryRef.SkillEntryId, AvatarSkillId))
                fixture.Runtime.IssueCommand(commandLease.Command)?.Dispose();
            _test.True(caster.HasStatusEffect(AvatarStatusId), "十件套入口应先建立晨光化身状态。");

            BattleUnitState ninePieceProjection = fixture.BuildSetUnit(9);
            ninePieceProjection.CaptureEquipmentAbilityProjectionSeedTyped().ApplyTo(caster);
            caster.SetEquipmentView(ninePieceProjection.GetEquipmentView().DuplicateState());
            fixture.Runtime.ReconcileEquipmentTemporalState();
            _test.False(caster.HasStatusEffect(AvatarStatusId), "降至九件并撤回十件套来源投影后应清除晨光化身。");
        }

        using (DawnEquipmentFixture fixture = DawnEquipmentFixture.Build(_snapshot))
        {
            BattleUnitState caster = fixture.BuildSetUnit(10);
            BattleUnitState ally = Unit("avatar_revive_ally", "ally", new Vector2I(1, 2), 100);
            ally.attribute_snapshot.SetValue("willpower", 10);
            BattleUnitState enemy = Unit("avatar_revive_enemy", "enemy", new Vector2I(3, 1), 100, "fiend");
            BattleState state = fixture.SetupBattle(new[] { caster, ally }, new[] { enemy }, worldStep: 0);
            BattleAvailableSkillEntry entry = fixture.FindEntry(caster, state, AvatarSkillId, worldStep: 0);
            using (BattleCommandLease commandLease = LeaseSelfCommand(caster, entry.EntryRef.SkillEntryId, AvatarSkillId))
                fixture.Runtime.IssueCommand(commandLease.Command)?.Dispose();

            caster.MarkDead();
            fixture.Runtime.ReconcileEquipmentTemporalState();
            _test.False(caster.HasStatusEffect(AvatarStatusId), "来源死亡应清除晨光化身状态。");
            caster.ReviveWithHp(100, 100);
            fixture.Runtime.ReconcileEquipmentTemporalState();
            _test.False(caster.HasStatusEffect(AvatarStatusId), "复活不得自动恢复已清除的晨光化身。");
            _test.Eq(ResolveSaveBonus(fixture.Runtime, state, ally, enemy), 1,
                "复活且仍装备十件套时，常驻永明誓约豁免光环应恢复。");
        }
    }

    private SkillDefinition RequiredSkill(StringName skillId)
    {
        if (_snapshot?.Skills != null && _snapshot.Skills.TryGetValue(skillId, out SkillDefinition skill))
            return skill;
        throw new InvalidOperationException($"Production skill {skillId} was not loaded.");
    }

    private static CombatEffectDefinition RequiredDamageEffect(SkillDefinition skill) =>
        skill?.CombatProfile?.EffectDefinitions.Single(effect => effect.EffectKind == BattleEffectKind.Damage)
        ?? throw new InvalidOperationException("Expected one damage effect.");

    private BattleTestFixture CreateFixture(
        StringName battleId,
        Vector2I mapSize,
        IReadOnlyList<BattleUnitState> allies,
        IReadOnlyList<BattleUnitState> enemies,
        BattleDamageResolver damageResolver = null
    )
    {
        BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(battleId, mapSize, allies, enemies);
        fixture.Runtime.setup(
            null,
            _snapshot.Skills,
            item_defs: _snapshot.Items,
            trait_defs: _snapshot.Traits,
            equipment_ability_bindings: _snapshot.EquipmentAbilityBindings
        );
        if (damageResolver != null)
            BattleTestFixture.ConfigureDamageResolverForTests(fixture.Runtime, damageResolver);
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = allies[0].unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        return fixture;
    }

    private static BattleUnitState ReadyCaster(StringName id, Vector2I coord, SkillDefinition skill)
    {
        BattleUnitState unit = Unit(id, "ally", coord, 100);
        unit.SetCombatResources(100, 0, 0, 0, 4, 2);
        unit.AddKnownActiveSkill(skill.SkillId);
        unit.SetKnownSkillLevelTyped(skill.SkillId, 1);
        unit.attribute_snapshot.SetValue("action_points", 4);
        unit.attribute_snapshot.SetValue("willpower", 18);
        unit.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.SpellProficiencyBonus),
            3
        );
        return unit;
    }

    private static BattleUnitState Unit(
        StringName id,
        StringName faction,
        Vector2I coord,
        int hp,
        params StringName[] creatureTags
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentAp: 4, currentHp: hp);
        unit.source_member_id = id;
        unit.ReplaceCreatureTypeTagsTyped(creatureTags);
        return unit;
    }

    private static BattleCommand BuildAutomaticCommand(BattleUnitState caster, StringName entryId) =>
        new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = caster.unit_id,
            skill_entry_id = entryId,
            skill_id = DreadSkillId,
            target_coord = caster.GetAnchorCoord(),
            target_unit_ids = new StringNameList(),
        };

    private static BattleCommandLease LeaseAutomaticCommand(BattleUnitState caster, StringName entryId) =>
        new(BuildAutomaticCommand(caster, entryId));

    private static BattleCommandLease LeaseSelfCommand(
        BattleUnitState caster,
        StringName entryId,
        StringName skillId
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = caster.unit_id,
            skill_entry_id = entryId,
            skill_id = skillId,
            target_unit_id = caster.unit_id,
            target_coord = caster.GetAnchorCoord(),
        };
        command.AddTargetUnitId(caster.unit_id);
        return new BattleCommandLease(command);
    }

    private static int ResolveSaveBonus(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState target,
        BattleUnitState source
    )
    {
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "radiant",
            power: 1,
            saveDc: 20,
            saveAbility: "willpower",
            saveTag: "magic",
            savePartialOnSuccess: true
        );
        AttackEffectResolutionResult result = runtime.GetDamageResolver().ResolveEffects(
            source,
            target,
            new[] { effect },
            DamageResolutionContext.Empty()
                .WithBattleState(state)
                .WithSaveRollOverrides(new[] { 10 })
        );
        return result.SaveResults.Length == 1 ? result.SaveResults[0].Bonus : -999;
    }

    private void AssertTargetIds(BattlePreview preview, params StringName[] expected)
    {
        _test.Eq(preview?.TargetUnitIdsTyped.Count ?? -1, expected.Length, "自动目标数量应匹配。" );
        if (preview == null || preview.TargetUnitIdsTyped.Count != expected.Length)
            return;
        for (int index = 0; index < expected.Length; index++)
            _test.Eq(preview.TargetUnitIdsTyped[index], expected[index], $"自动目标顺序第 {index + 1} 项不符。" );
    }

    private static string JoinLogs(BattlePreview preview) =>
        preview == null ? "" : string.Join(" | ", preview.LogLinesTyped);

    private sealed class FixedSuccessfulSaveDamageResolver : FixedHitMaxDamageResolver
    {
        internal override AttackEffectResolutionResult ResolveEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            DamageResolutionContext damageContext
        ) => base.ResolveEffects(
            sourceUnit,
            targetUnit,
            effectDefinitions,
            (damageContext ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { 20 })
        );
    }

    private sealed class BattleCommandLease : IDisposable
    {
        internal BattleCommandLease(BattleCommand command) => Command = command;
        internal BattleCommand Command { get; }
        public void Dispose() => BattleTestFixture.DisposeBattleCommand(Command);
    }

    private sealed class DawnEquipmentFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private readonly PartyState _party;
        private readonly ContentSnapshot _snapshot;

        private DawnEquipmentFixture(
            CharacterManagementModule characters,
            PartyState party,
            BattleRuntimeModule runtime,
            ContentSnapshot snapshot
        )
        {
            _characters = characters;
            _party = party;
            Runtime = runtime;
            _snapshot = snapshot;
        }

        internal BattleRuntimeModule Runtime { get; }

        internal static DawnEquipmentFixture Build(
            ContentSnapshot snapshot,
            PartyState party = null,
            IReadOnlyList<StringName> additionalMemberIds = null
        )
        {
            party ??= BuildEmptyParty();
            if (additionalMemberIds != null)
            {
                foreach (StringName memberId in additionalMemberIds)
                    AddPartyMember(party, memberId);
            }
            CharacterManagementModule characters = new();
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
            BattleRuntimeModule runtime = new();
            runtime.setup(
                characters,
                snapshot.Skills,
                item_defs: snapshot.Items,
                trait_defs: snapshot.Traits,
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings
            );
            BattleTestFixture.ConfigureDamageResolverForTests(
                runtime,
                new FixedFailedSaveDamageResolver(new GArray { 8, 8, 8, 6, 6, 6, 6 }, new GArray())
            );
            return new DawnEquipmentFixture(characters, party, runtime, snapshot);
        }

        private static PartyState BuildEmptyParty()
        {
            PartyState party = new();
            PartyMemberState member = new()
            {
                member_id = "dawn_holder",
                display_name = "dawn_holder",
                progression = new UnitProgress
                {
                    unit_id = "dawn_holder",
                    display_name = "dawn_holder",
                },
                equipment_state = new EquipmentState(),
            };
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
            party.leader_member_id = member.member_id;
            party.main_character_member_id = member.member_id;
            return party;
        }

        private static void AddPartyMember(PartyState party, StringName memberId)
        {
            if (party == null || memberId == "" || party.GetMemberState(memberId) != null)
                return;

            PartyMemberState member = new()
            {
                member_id = memberId,
                display_name = memberId.ToString(),
                progression = new UnitProgress
                {
                    unit_id = memberId,
                    display_name = memberId.ToString(),
                },
                equipment_state = new EquipmentState(),
            };
            party.SetMemberState(member);
            party.active_member_ids.Add(memberId);
        }

        internal BattleUnitState BuildDreadEquippedUnit()
        {
            PartyMemberState member = _party.GetMemberState("dawn_holder");
            member.equipment_state = new EquipmentState();
            Equip(member, "hands", "armor_dawn_paladin_hands");
            Equip(member, "ring_1", "acc_dawn_paladin_ring_1_1");
            Equip(member, "special_trinket", "acc_dawn_paladin_trinket_1");
            BattleUnitState unit = Runtime._unit_factory
                .BuildAllyUnits(_party, null)
                .Single(candidate => candidate.source_member_id == "dawn_holder");
            unit.faction_id = "ally";
            unit.SetAnchorCoord(new Vector2I(1, 1));
            unit.SetCombatResources(100, 0, 0, 0, 4, 2);
            unit.attribute_snapshot.SetValue("action_points", 4);
            unit.attribute_snapshot.SetValue("willpower", 18);
            unit.attribute_snapshot.SetValue(
                AttributeService.ToStringName(AttributeIdKind.SpellProficiencyBonus),
                3
            );
            return unit;
        }

        internal BattleUnitState BuildSetUnit(int pieceCount)
        {
            PartyMemberState member = _party.GetMemberState("dawn_holder");
            member.equipment_state = new EquipmentState();
            IReadOnlyList<StringName> itemIds = _snapshot.GearSets["dawn_paladin_set"].MemberItemIds;
            int count = Math.Clamp(pieceCount, 0, itemIds.Count);
            for (int index = 0; index < count; index++)
            {
                ItemDefinition item = _snapshot.Items[itemIds[index]];
                StringName slotId = item.GetEquipmentSlotIdsTyped()[0];
                EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                    item.ItemId,
                    $"dawn_set_{item.ItemId}"
                );
                instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
                instance.current_durability = 200;
                member.equipment_state.SetEquippedEntry(
                    slotId,
                    item.ItemId,
                    item.GetEquipmentSlotIdsTyped(),
                    instance
                );
            }
            BattleUnitState unit = Runtime._unit_factory
                .BuildAllyUnits(_party, null)
                .Single(candidate => candidate.source_member_id == "dawn_holder");
            unit.faction_id = "ally";
            unit.SetAnchorCoord(new Vector2I(1, 1));
            unit.SetCombatResources(300, 100, 0, 0, 4, 2);
            unit.attribute_snapshot.SetValue("action_points", 4);
            unit.attribute_snapshot.SetValue("hp_max", 300);
            unit.attribute_snapshot.SetValue("mp_max", 100);
            unit.attribute_snapshot.SetValue("willpower", 18);
            unit.attribute_snapshot.SetValue("willpower_modifier", 4);
            unit.attribute_snapshot.SetValue(
                AttributeService.ToStringName(AttributeIdKind.SpellProficiencyBonus),
                3
            );
            unit.SetCurrentHp(300);
            unit.SetCurrentMp(100);
            return unit;
        }

        internal BattleUnitState BuildExistingPartyUnit()
        {
            BattleUnitState unit = Runtime._unit_factory
                .BuildAllyUnits(_party, null)
                .Single(candidate => candidate.source_member_id == "dawn_holder");
            unit.faction_id = "ally";
            unit.SetAnchorCoord(new Vector2I(1, 1));
            unit.SetCombatResources(300, 100, 0, 0, 4, 2);
            unit.attribute_snapshot.SetValue("action_points", 4);
            unit.attribute_snapshot.SetValue("hp_max", 300);
            unit.attribute_snapshot.SetValue("mp_max", 100);
            unit.attribute_snapshot.SetValue("willpower", 18);
            unit.attribute_snapshot.SetValue("willpower_modifier", 4);
            unit.attribute_snapshot.SetValue(
                AttributeService.ToStringName(AttributeIdKind.SpellProficiencyBonus),
                3
            );
            unit.SetCurrentHp(300);
            unit.SetCurrentMp(100);
            return unit;
        }

        internal BattleUnitState BuildPartyUnit(
            StringName memberId,
            Vector2I coord,
            int hp
        )
        {
            BattleUnitState unit = Runtime._unit_factory
                .BuildAllyUnits(_party, null)
                .Single(candidate => candidate.source_member_id == memberId);
            unit.faction_id = "ally";
            unit.SetAnchorCoord(coord);
            unit.SetCombatResources(hp, 0, 0, 0, 4, 2);
            unit.attribute_snapshot.SetValue("hp_max", hp);
            unit.attribute_snapshot.SetValue("action_points", 4);
            unit.attribute_snapshot.SetValue("willpower", 10);
            unit.SetCurrentHp(hp);
            return unit;
        }

        internal PartyState WriteBackParty(BattleState state)
        {
            var port = new CaptureWritebackPort();
            using var service = new GameRuntimeBattleWritebackService();
            service.Setup(port);
            GameRuntimeBattleWritebackService.BattleLocalWritebackResult result =
                service.CommitBattleLocalViewsToPartyStateTyped(state, _party);
            if (!result.Ok || port.CandidateParty == null)
            {
                throw new InvalidOperationException(
                    $"Dawn active-skill writeback failed: {result.ErrorCode}"
                );
            }
            return port.CandidateParty;
        }

        internal BattleState SetupBattle(BattleUnitState caster, BattleUnitState target)
            => SetupBattle(new[] { caster }, new[] { target }, worldStep: 0);

        internal BattleState SetupBattle(
            IReadOnlyList<BattleUnitState> allies,
            IReadOnlyList<BattleUnitState> enemies,
            int worldStep
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(
                "dawn_dread_equipment_origin",
                new Vector2I(8, 8)
            );
            BattleTestFixture.InstallUnits(state, allies, enemies);
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = worldStep }
                )
            );
            Runtime.SetupStateForTests(state);
            state.active_unit_id = allies[0].unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            return state;
        }

        internal BattleAvailableSkillEntry FindEntry(
            BattleUnitState caster,
            BattleState state,
            StringName skillId,
            int worldStep
        )
        {
            BattleSkillAvailabilityView view = new BattleSkillAvailabilityService(
                _snapshot.Skills,
                _snapshot.EquipmentAbilityBindings,
                _snapshot.Items
            ).BuildView(new BattleSkillAvailabilityQuery
            {
                User = caster,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                BattleState = state,
                WorldStep = worldStep,
            });
            return view.SkillEntries.Single(entry => entry.EntryRef.SkillId == skillId);
        }

        private static void Equip(PartyMemberState member, StringName slotId, StringName itemId)
        {
            member.equipment_state.SetEquippedEntry(
                slotId,
                itemId,
                new[] { slotId },
                EquipmentInstanceState.CreateInstance(itemId, $"eq_{slotId}")
            );
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characters?.Dispose();
        }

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
    }

}
