using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_ancient_emperor_coordinated_attacks_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "ancient_emperor_set";
    private static readonly StringName EdictSkillId =
        "equipment_ancient_emperor_edict";
    private static readonly StringName DomainSkillId =
        "equipment_ancient_emperor_domain";
    private readonly TestHarness _test = new();
    private ContentSnapshot _snapshot;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _snapshot = GameSessionTestFactory.GetProcessSnapshot();
            TestProductionEdictExecutesNearestThreeWithoutAllyCosts();
            TestLowHpPreviewUsesSequentialConditionalBudget();
            TestEdictRejectsZeroActorsWithoutCostOrUsage();
            TestDomainAllowsZeroActorsAndConsumesDailyGrant();
            TestDomainSourceLossClearsBuff();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(
            _test.Finish("Ancient emperor coordinated attacks regression")
        );
    }

    private void TestProductionEdictExecutesNearestThreeWithoutAllyCosts()
    {
        using EmperorFixture fixture = EmperorFixture.Build(_snapshot, pieceCount: 8);
        BattleUnitState commander = fixture.BuildHolder(new Vector2I(1, 4));
        BattleUnitState a = ArmedAlly("a_near", new Vector2I(3, 4));
        BattleUnitState b = ArmedAlly("b_tie", new Vector2I(4, 3));
        BattleUnitState c = ArmedAlly("c_tie", new Vector2I(4, 5));
        BattleUnitState d = ArmedAlly("d_capped", new Vector2I(5, 4));
        BattleUnitState target = BuildTarget(
            "edict_target",
            new Vector2I(4, 4),
            currentHp: 1000
        );
        BattleState state = fixture.SetupBattle(
            new[] { commander, a, b, c, d },
            new[] { target }
        );
        BattleAvailableSkillEntry entry = fixture.FindEntry(
            commander,
            state,
            EdictSkillId
        );
        _test.Eq(
            entry.EquipmentUsageOwnerKind,
            EquipmentAbilityUsageOwnerKind.GearSetBattle,
            "帝王8件敕令必须显式使用 GearSetBattle owner。"
        );
        _test.Eq(
            entry.EquipmentGearSetId,
            SetId,
            "生产 items→factory 投影必须保留稳定套装 id。"
        );
        _test.False(
            commander.GetEquipmentView().GetEntryForSlot("head") != null,
            "8件生产 fixture 应刻意缺少冠冕，验证派生来源可换锚。"
        );

        int hpBeforePreview = target.GetCurrentHp();
        BattleCommand command = Command(commander, target, entry);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, "存在合法友军时敕令 preview 应允许。");
            BattleEquipmentAbilityActionPreviewResult coordinated = preview
                ?.EquipmentAbilityPreviewTyped.Actions
                .Single(action => action.ActionKind == "coordinated_weapon_attacks");
            StringName[] actorIds = coordinated?.CoordinatedWeaponAttacks
                .Select(attack => attack.ActorUnitId)
                .ToArray() ?? Array.Empty<StringName>();
            AssertIds(actorIds, a.unit_id, b.unit_id, c.unit_id);
            _test.True(
                coordinated.CoordinatedWeaponAttacks.All(
                    attack => attack.DamagePreviews.Count > 0
                ),
                "每个冻结协同者都应提供 canonical damage preview。"
            );
            BattleAiScoreInput aiScore = BuildAiScore(
                fixture,
                state,
                commander,
                command,
                preview,
                EdictSkillId
            );
            _test.True(
                aiScore.estimated_damage > 0,
                "AI应消费合击首个确定段的嵌套伤害preview。"
            );
            _test.True(
                aiScore.effective_target_count > 0,
                "AI应把协同攻击的同一敌方目标计为有效目标。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        BattleEquipmentUsageOwnerKey previewOwner =
            EquipmentAbilityUsageRuntime.ResolveOwner(commander, entry);
        _test.Eq(
            state.GetEquipmentPeriodUses(previewOwner, "imperial_edict"),
            0,
            "嵌套协同 preview 不得污染真实次数账本。"
        );
        _test.Eq(
            target.GetCurrentHp(),
            hpBeforePreview,
            "嵌套协同 damage preview 不得污染真实目标HP。"
        );
        _test.True(
            fixture.FindEntry(commander, state, EdictSkillId).IsSelectable,
            "嵌套协同 preview 不得写入真实冷却。"
        );

        var before = new Dictionary<StringName, (int Ap, int Mp, int Stamina, int Progress)>();
        foreach (BattleUnitState ally in new[] { a, b, c, d })
        {
            before[ally.unit_id] = (
                ally.GetCurrentAp(),
                ally.GetCurrentMp(),
                ally.GetCurrentStamina(),
                ally.GetActionProgressTyped()
            );
        }
        int hpBefore = target.GetCurrentHp();
        using (BattleEventBatch batch = fixture.Runtime.IssueCommand(command))
        {
            IReadOnlyList<StringName> changed = batch?.ChangedUnitIdsTyped
                ?? Array.Empty<StringName>();
            _test.True(changed.Contains(a.unit_id), "最近友军应执行协同攻击。");
            _test.True(changed.Contains(b.unit_id), "同距按 id 较小友军应执行协同攻击。");
            _test.True(changed.Contains(c.unit_id), "第三名友军应执行协同攻击。");
            _test.False(changed.Contains(d.unit_id), "第四名合法友军不得突破3人上限。");
        }
        BattleTestFixture.DisposeBattleCommand(command);
        _test.True(target.GetCurrentHp() < hpBefore, "三次标准武器攻击应伤害同一冻结目标。");
        foreach (BattleUnitState ally in new[] { a, b, c, d })
        {
            (int ap, int mp, int stamina, int progress) = before[ally.unit_id];
            _test.Eq(ally.GetCurrentAp(), ap, $"{ally.unit_id}: 协同不扣 AP。");
            _test.Eq(ally.GetCurrentMp(), mp, $"{ally.unit_id}: 协同不扣 MP。");
            _test.Eq(ally.GetCurrentStamina(), stamina, $"{ally.unit_id}: 协同不扣 stamina。");
            _test.Eq(ally.GetActionProgressTyped(), progress, $"{ally.unit_id}: 协同不改行动进度。");
        }

        // Granted equipment actions retain the generic once-per-activation guard.
        // Start the next activation before asserting the independent 120 TU ledger.
        commander.ResetPerTurnCharges();

        BattleAvailableSkillEntry cooling = fixture.FindEntry(
            commander,
            state,
            EdictSkillId
        );
        _test.False(cooling.IsSelectable, "第一次敕令后120 TU内应进入冷却。");
        _test.Eq(
            cooling.DisabledReason,
            new StringName("equipment_skill_cooldown_active"),
            "冷却禁用原因应稳定。"
        );
        BattleUnitState reanchored = fixture.RebuildHolderWithCrown(
            commander.GetAnchorCoord()
        );
        BattleAvailableSkillEntry reanchoredCooling = fixture.FindEntry(
            reanchored,
            state,
            EdictSkillId
        );
        _test.True(
            reanchoredCooling.EntryRef.SourceEquipmentInstanceId
                != entry.EntryRef.SourceEquipmentInstanceId,
            "补冠冕并替换一件成员后，阈值来源装备锚应实际变化。"
        );
        _test.Eq(
            reanchoredCooling.EntryRef.SourceEquipmentEffectiveInstanceKey,
            entry.EntryRef.SourceEquipmentEffectiveInstanceKey,
            "套装阈值effective key应独立于来源装备换锚。"
        );
        _test.False(
            reanchoredCooling.IsSelectable,
            "换锚后同一 wearer/set 仍必须读到原120 TU冷却。"
        );
        commander.EnsureCooldownAnchorTyped(state.timeline.current_tu);
        commander.AdvanceCooldownClockToTyped(120, BattleTimeRules.TuGranularity);
        state.timeline.current_tu = 120;
        BattleAvailableSkillEntry readyAgain = fixture.FindEntry(
            commander,
            state,
            EdictSkillId
        );
        _test.True(readyAgain.IsSelectable, "恰好120 TU时第二次敕令应恢复。");
        BattleCommand second = Command(commander, target, readyAgain);
        using (BattleEventBatch _ = fixture.Runtime.IssueCommand(second)) { }
        BattleTestFixture.DisposeBattleCommand(second);
        _test.False(
            fixture.FindEntry(commander, state, EdictSkillId).IsSelectable,
            "第二次成功后本战2次额度应耗尽。"
        );
    }

    private void TestLowHpPreviewUsesSequentialConditionalBudget()
    {
        using EmperorFixture fixture = EmperorFixture.Build(_snapshot, pieceCount: 8);
        BattleUnitState commander = fixture.BuildHolder(new Vector2I(1, 4));
        BattleUnitState first = ArmedAlly("low_hp_first", new Vector2I(3, 4));
        BattleUnitState second = ArmedAlly("low_hp_second", new Vector2I(4, 3));
        BattleUnitState third = ArmedAlly("low_hp_third", new Vector2I(4, 5));
        BattleUnitState target = BuildTarget(
            "low_hp_target",
            new Vector2I(4, 4),
            currentHp: 5
        );
        BattleState state = fixture.SetupBattle(
            new[] { commander, first, second, third },
            new[] { target }
        );
        BattleAvailableSkillEntry entry = fixture.FindEntry(
            commander,
            state,
            EdictSkillId
        );
        BattleCommand command = Command(commander, target, entry);
        int hpBefore = target.GetCurrentHp();
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            BattleEquipmentAbilityActionPreviewResult coordinated = preview
                ?.EquipmentAbilityPreviewTyped.Actions
                .Single(action => action.ActionKind == "coordinated_weapon_attacks");
            IReadOnlyList<BattleCoordinatedWeaponAttackPreview> attacks = coordinated
                ?.CoordinatedWeaponAttacks
                ?? Array.Empty<BattleCoordinatedWeaponAttackPreview>();
            _test.Eq(attacks.Count, 3, "低HP目标仍应高亮三名冻结候选。 ");
            if (attacks.Count == 3)
            {
                _test.False(
                    attacks[0].ContinuationConditional,
                    "首击是合击的确定起始段，不应标为continuation。"
                );
                _test.True(
                    attacks.Skip(1).All(attack => attack.ContinuationConditional),
                    "后续两击必须显式依赖前击结果和反应分支。"
                );
                int sequentialHpDamage = attacks
                    .SelectMany(attack => attack.DamagePreviews)
                    .Sum(damage => Math.Max(damage?.HpDamage ?? 0, 0));
                _test.True(
                    sequentialHpDamage <= hpBefore,
                    "顺序detached preview不得把同一低HP目标的生命重复预算。"
                );
                BattleAiScoreInput aiScore = BuildAiScore(
                    fixture,
                    state,
                    commander,
                    command,
                    preview,
                    EdictSkillId
                );
                int firstStrikeHpDamage = attacks[0].DamagePreviews.Sum(
                    damage => Math.Max(damage?.HpDamage ?? 0, 0)
                );
                _test.True(aiScore.estimated_damage > 0, "首击应保留保守AI收益。 ");
                _test.True(
                    aiScore.estimated_damage <= firstStrikeHpDamage,
                    "AI不得把未知是否到达的后续两击无条件累加。"
                );
            }
            _test.Eq(target.GetCurrentHp(), hpBefore, "顺序preview不得污染真实低HP目标。 ");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void TestEdictRejectsZeroActorsWithoutCostOrUsage()
    {
        using EmperorFixture fixture = EmperorFixture.Build(_snapshot, pieceCount: 8);
        BattleUnitState commander = fixture.BuildHolder(new Vector2I(1, 1));
        BattleUnitState target = BuildTarget(
            "empty_target",
            new Vector2I(3, 1),
            currentHp: 500
        );
        BattleState state = fixture.SetupBattle(new[] { commander }, new[] { target });
        BattleAvailableSkillEntry entry = fixture.FindEntry(commander, state, EdictSkillId);
        BattleEquipmentUsageOwnerKey owner = EquipmentAbilityUsageRuntime.ResolveOwner(
            commander,
            entry
        );
        int apBefore = commander.GetCurrentAp();
        BattleCommand command = Command(commander, target, entry);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.False(preview?.allowed == true, "8件零合法友军 preview 必须拒绝。");
            BattleAiScoreInput aiScore = BuildAiScore(
                fixture,
                state,
                commander,
                command,
                preview,
                EdictSkillId
            );
            _test.Eq(aiScore.estimated_damage, 0, "零合法协同者不得产生AI伤害收益。");
            _test.Eq(
                aiScore.effective_target_count,
                0,
                "零合法协同者不得产生AI有效目标收益。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        using (BattleEventBatch _ = fixture.Runtime.IssueCommand(command)) { }
        BattleTestFixture.DisposeBattleCommand(command);
        _test.Eq(commander.GetCurrentAp(), apBefore, "拒绝不得扣施令者AP。");
        _test.Eq(
            state.GetEquipmentPeriodUses(owner, "imperial_edict"),
            0,
            "拒绝不得消耗2/battle账本。"
        );
        _test.True(
            fixture.FindEntry(commander, state, EdictSkillId).IsSelectable,
            "拒绝不得写入120 TU冷却。"
        );
    }

    private void TestDomainAllowsZeroActorsAndConsumesDailyGrant()
    {
        using EmperorFixture fixture = EmperorFixture.Build(_snapshot, pieceCount: 10);
        BattleUnitState commander = fixture.BuildHolder(new Vector2I(1, 1));
        ComboStrikePresentationFixture.ApplyWeapon(commander);
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(commander);
        BattleUnitState target = BuildTarget(
            "domain_target",
            new Vector2I(2, 1),
            currentHp: 500
        );
        BattleState state = fixture.SetupBattle(new[] { commander }, new[] { target });
        BattleAvailableSkillEntry edict = fixture.FindEntry(commander, state, EdictSkillId);
        BattleEquipmentUsageOwnerKey edictOwner = EquipmentAbilityUsageRuntime.ResolveOwner(
            commander,
            edict
        );
        BattleAvailableSkillEntry entry = fixture.FindEntry(commander, state, DomainSkillId);
        BattleCommand command = Command(commander, target, entry);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, "王域0友军仍应允许自身强化。");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        using (BattleEventBatch _ = fixture.Runtime.IssueCommand(command)) { }
        BattleTestFixture.DisposeBattleCommand(command);
        _test.True(
            commander.HasStatusEffect("ancient_emperor_domain"),
            "王域应先为施令者建立300 TU来源状态。"
        );
        _test.Eq(
            commander.GetStatusEffect("ancient_emperor_domain")?.duration ?? -1,
            300,
            "王域来源状态必须持续300 TU。"
        );
        _test.False(
            fixture.FindEntry(commander, state, DomainSkillId).IsSelectable,
            "王域每日一次应在成功提交后耗尽。"
        );
        _test.Eq(
            state.GetEquipmentPeriodUses(edictOwner, "imperial_edict"),
            0,
            "开启王域不得消耗八件套2/battle次数。"
        );
        _test.Eq(
            state.GetEquipmentPeriodCooldownRemainingTu(
                edictOwner,
                "imperial_edict",
                state.timeline.current_tu
            ),
            0,
            "开启王域不得建立八件套120 TU冷却。"
        );
        _test.True(
            fixture.FindEntry(commander, state, EdictSkillId).IsSelectable,
            "开启王域后八件套敕令仍应立即可用。"
        );

        BattleEquipmentAbilityBonusDamageDiceResult firstSegment = AssertDomainDice(
            fixture,
            state,
            commander,
            target,
            sourceEffectOrdinal: 0,
            criticalHit: false
        );
        BattleEquipmentAbilityBonusDamageDiceResult secondSegment = AssertDomainDice(
            fixture,
            state,
            commander,
            target,
            sourceEffectOrdinal: 1,
            criticalHit: false
        );
        _test.Eq(firstSegment.DiceCount, 2, "王域第一主伤害段应追加2D6。");
        _test.Eq(secondSegment.DiceCount, 2, "王域第二主伤害段也应追加2D6。");
        BattleEquipmentAbilityBonusDamageDiceResult critical = AssertDomainDice(
            fixture,
            state,
            commander,
            target,
            sourceEffectOrdinal: 0,
            criticalHit: true
        );
        _test.Eq(critical.DiceCount, 2, "暴击不得把王域装备加骰翻倍为4D6。");
        AttackEffectResolutionResult criticalResolution = fixture.Runtime
            .GetDamageResolver()
            .ResolveEffects(
                commander,
                target,
                _snapshot.Skills[WeaponAbilityCommandTestSupport.BasicAttackSkillId]
                    .CombatProfile.EffectDefinitions,
                DamageResolutionContext
                    .Create(
                        criticalHit: true,
                        attackSuccess: true,
                        secondaryHitSuccess: false,
                        skillId: WeaponAbilityCommandTestSupport.BasicAttackSkillId
                    )
                    .WithBattleState(state)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithAttackCheck()
                    .WithAttackAction(
                        new BattleAttackActionContext(
                            new BattleAttackActionId(2),
                            2,
                            BattleEffectOrigin.PlayerCommand(),
                            BattleAttackDeliveryKind.MeleeWeapon,
                            new BattleRootDamageCommandState(state)
                        )
                    )
            );
        DamageEventResult radiantCritical = criticalResolution.DamageEvents.Single(
            damage => damage.DamageTag == "radiant"
        );
        _test.Eq(
            radiantCritical.BonusDamageDice.Total,
            12,
            "canonical暴击结算中的王域2D6应固定最大为12。"
        );
        _test.Eq(
            radiantCritical.CriticalExtraBonusDamageDice.Total,
            0,
            "canonical暴击结算不得复制王域装备加骰。"
        );

        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> equipmentOrigin =
            QueryDomainDice(
                fixture,
                state,
                commander,
                target,
                sourceEffectOrdinal: 0,
                criticalHit: false,
                BattleEffectOrigin.EquipmentAbility(),
                BattleDamageOriginKind.EquipmentTriggeredSkill
            );
        _test.Eq(
            equipmentOrigin.Count,
            0,
            "equipment origin协同/追击不得递归获得王域2D6。"
        );

        int hpBefore = target.GetCurrentHp();
        BattleCommand basicAttack = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(
            commander,
            target
        );
        using (BattleEventBatch _ = fixture.Runtime.IssueCommand(basicAttack)) { }
        BattleTestFixture.DisposeBattleCommand(basicAttack);
        _test.True(
            hpBefore - target.GetCurrentHp() >= 12,
            "普通玩家主动近战主伤害应实际结算王域2D6（固定最大骰至少12伤害）。"
        );

        target.SetAnchorCoord(new Vector2I(6, 1));
        _test.Eq(
            QueryDomainDice(fixture, state, commander, target).Count,
            0,
            "目标超过4格时不得获得王域附伤。"
        );
        target.SetAnchorCoord(new Vector2I(2, 1));
        state.PutTemporaryEdgeFeature(
            new BattleTemporaryEdgeFeatureState
            {
                OriginCoord = new Vector2I(1, 1),
                Direction = Vector2I.Right,
                BindingId = "emperor_domain_los_wall",
                ActionId = "emperor_domain_los_wall",
                CreatedAtTu = state.timeline.current_tu,
                ExpiresAtTu = state.timeline.current_tu + 1000,
                Feature = BattleEdgeFeatureState.MakeWall(),
            },
            refreshExisting: false,
            maxActiveEdges: 0
        );
        _test.Eq(
            QueryDomainDice(fixture, state, commander, target).Count,
            0,
            "目标视线被墙阻断时不得获得王域附伤。"
        );

        AdvanceTimelineTu(fixture.Runtime, state, 295);
        _test.True(
            commander.HasStatusEffect("ancient_emperor_domain"),
            "王域在295 TU时不得提前失效。"
        );
        AdvanceTimelineTu(fixture.Runtime, state, 5);
        _test.False(
            commander.HasStatusEffect("ancient_emperor_domain"),
            "王域应在累计300 TU时清除。"
        );
        _test.Eq(
            QueryDomainDice(fixture, state, commander, target).Count,
            0,
            "王域到期后附伤查询必须为空。"
        );
    }

    private void TestDomainSourceLossClearsBuff()
    {
        using EmperorFixture fixture = EmperorFixture.Build(_snapshot, pieceCount: 10);
        BattleUnitState commander = fixture.BuildHolder(new Vector2I(1, 1));
        BattleUnitState target = BuildTarget(
            "domain_source_loss_target",
            new Vector2I(2, 1),
            currentHp: 500
        );
        BattleState state = fixture.SetupBattle(new[] { commander }, new[] { target });
        BattleAvailableSkillEntry domain = fixture.FindEntry(commander, state, DomainSkillId);
        BattleCommand command = Command(commander, target, domain);
        using (BattleEventBatch _ = fixture.Runtime.IssueCommand(command)) { }
        BattleTestFixture.DisposeBattleCommand(command);
        _test.True(commander.HasStatusEffect("ancient_emperor_domain"), "失源测试应先建立王域。");

        fixture.RemoveOneSetPieceAndRefresh(commander);
        _test.False(
            commander.HasStatusEffect("ancient_emperor_domain"),
            "十件套来源失效后应按provenance清除王域。"
        );
        _test.Eq(
            QueryDomainDice(fixture, state, commander, target).Count,
            0,
            "十件套来源失效后不得再查询到王域附伤。"
        );
    }

    private BattleEquipmentAbilityBonusDamageDiceResult AssertDomainDice(
        EmperorFixture fixture,
        BattleState state,
        BattleUnitState source,
        BattleUnitState target,
        int sourceEffectOrdinal,
        bool criticalHit
    )
    {
        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> dice = QueryDomainDice(
            fixture,
            state,
            source,
            target,
            sourceEffectOrdinal,
            criticalHit
        );
        _test.Eq(dice.Count, 1, "王域每个普通玩家主伤害段应只产出一条加骰结果。");
        BattleEquipmentAbilityBonusDamageDiceResult result = dice.Single();
        _test.Eq(result.DiceSides, 6, "王域附伤应使用D6。");
        _test.Eq(result.DamageType, new StringName("radiant"), "王域附伤类型应为radiant。");
        _test.True(
            result.DamageTags.Contains(new StringName("radiant")),
            "王域附伤应携带radiant标签。"
        );
        return result;
    }

    private static IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> QueryDomainDice(
        EmperorFixture fixture,
        BattleState state,
        BattleUnitState source,
        BattleUnitState target,
        int sourceEffectOrdinal = 0,
        bool criticalHit = false,
        BattleEffectOrigin origin = null,
        BattleDamageOriginKind damageOriginKind = BattleDamageOriginKind.MainDirectEffect
    )
    {
        BattleEffectOrigin resolvedOrigin = origin ?? BattleEffectOrigin.PlayerCommand();
        var rootState = new BattleRootDamageCommandState(state);
        var action = new BattleAttackActionContext(
            new BattleAttackActionId(1),
            1,
            resolvedOrigin,
            BattleAttackDeliveryKind.MeleeWeapon,
            rootState
        );
        return fixture.Runtime
            .GetEquipmentAbilityRuntimeService()
            .CollectBonusDamageDiceForEffect(
                new BattleEquipmentAbilityDirectDamageContext
                {
                    SourceUnit = source,
                    TargetUnit = target,
                    BattleState = state,
                    SkillId = WeaponAbilityCommandTestSupport.BasicAttackSkillId,
                    DamageCommandState = rootState,
                    DamageOriginKind = damageOriginKind,
                    SourceEffectOrdinal = sourceEffectOrdinal,
                    IsMainDirectEffect = true,
                    IncludesWeaponDamage = true,
                    HasAttackCheck = true,
                    AttackSucceeded = true,
                    CriticalHit = criticalHit,
                    AttackAction = action,
                    DeliveryKind = BattleAttackDeliveryKind.MeleeWeapon,
                }
            );
    }

    private static void AdvanceTimelineTu(
        BattleRuntimeModule runtime,
        BattleState state,
        int totalTu
    )
    {
        state.phase = "timeline_running";
        state.active_unit_id = "";
        state.timeline.ready_unit_ids.Clear();
        state.timeline.tu_per_tick = 5;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
            unit.SetActionThresholdTyped(1_000_000);
        using BattleEventBatch _ = runtime.advance(totalTu / state.timeline.tu_per_tick);
    }

    private BattleAiScoreInput BuildAiScore(
        EmperorFixture fixture,
        BattleState state,
        BattleUnitState actor,
        BattleCommand command,
        BattlePreview preview,
        StringName skillId
    )
    {
        using var scorer = new BattleAiScoreService();
        scorer.Setup(fixture.Runtime.GetDamageResolver());
        var context = new BattleAiContext
        {
            state = state,
            unit_state = actor,
            grid_service = fixture.Runtime.GetGridService(),
        };
        context.SetSkillDefinitions(_snapshot.Skills);
        SkillDefinition skill = _snapshot.Skills[skillId];
        return scorer.BuildSkillScoreInput(
            context,
            skill,
            command,
            preview,
            skill.CombatProfile?.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        );
    }

    private static BattleUnitState ArmedAlly(StringName id, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(
            id, "player", coord, currentAp: 3, currentHp: 200
        );
        unit.display_name = id.ToString();
        unit.SetCurrentMp(11);
        unit.SetCurrentStamina(17);
        unit.SetActionProgressTyped(42);
        ComboStrikePresentationFixture.ApplyWeapon(unit);
        return unit;
    }

    private static BattleUnitState BuildTarget(
        StringName id,
        Vector2I coord,
        int currentHp
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(
            id,
            "enemy",
            coord,
            currentAp: 2,
            currentHp: currentHp
        );
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 12);
        return unit;
    }

    private static BattleCommand Command(
        BattleUnitState commander,
        BattleUnitState target,
        BattleAvailableSkillEntry entry
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = commander.unit_id,
            skill_entry_id = entry.EntryRef.SkillEntryId,
            skill_id = entry.EntryRef.SkillId,
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        return command;
    }

    private void AssertIds(IReadOnlyList<StringName> actual, params StringName[] expected)
    {
        _test.Eq(actual?.Count ?? -1, expected.Length, "冻结协同者数量应匹配。 ");
        if (actual == null || actual.Count != expected.Length)
            return;
        for (int index = 0; index < expected.Length; index++)
            _test.Eq(actual[index], expected[index], $"冻结顺序[{index}]应按距离/id。 ");
    }

    private sealed class EmperorFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private readonly PartyState _party;
        private readonly ContentSnapshot _snapshot;

        private EmperorFixture(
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

        internal static EmperorFixture Build(ContentSnapshot snapshot, int pieceCount)
        {
            PartyState party = new();
            PartyMemberState member = new()
            {
                member_id = "emperor_holder",
                display_name = "emperor_holder",
                progression = new UnitProgress
                {
                    unit_id = "emperor_holder",
                    display_name = "emperor_holder",
                },
                equipment_state = new EquipmentState(),
            };
            GearSetDefinition set = snapshot.GearSets[SetId];
            IEnumerable<StringName> selectedItems = pieceCount == 8
                ? set.MemberItemIds
                    .Where(itemId => itemId != set.UsageAnchorItemId)
                    .Take(pieceCount)
                : set.MemberItemIds.Take(pieceCount);
            foreach (StringName itemId in selectedItems)
            {
                ItemDefinition item = snapshot.Items[itemId];
                StringName slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(
                    slot,
                    itemId,
                    item.GetEquipmentSlotIdsTyped(),
                    EquipmentInstanceState.CreateInstance(itemId, $"emperor:{itemId}")
                );
            }
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
            party.leader_member_id = member.member_id;
            party.main_character_member_id = member.member_id;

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
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings,
                basic_attack_skill_id: WeaponAbilityCommandTestSupport.BasicAttackSkillId
            );
            BattleTestFixture.ConfigureDamageResolverForTests(
                runtime,
                new FixedHitMaxDamageResolver()
            );
            BattleTestFixture.ConfigureHitResolverForTests(runtime, new FixedHitResolver());
            return new EmperorFixture(characters, party, runtime, snapshot);
        }

        internal BattleUnitState BuildHolder(Vector2I coord)
        {
            BattleUnitState unit = Runtime._unit_factory
                .BuildAllyUnits(_party, null)
                .Single(candidate => candidate.source_member_id == "emperor_holder");
            unit.faction_id = "player";
            unit.SetAnchorCoord(coord);
            unit.SetCombatResources(500, 100, 0, 0, 8, 2);
            unit.attribute_snapshot.SetValue("action_points", 8);
            unit.SetCurrentHp(500);
            unit.SetCurrentMp(100);
            return unit;
        }

        internal BattleUnitState RebuildHolderWithCrown(Vector2I coord)
        {
            PartyMemberState member = _party.GetMemberState("emperor_holder");
            GearSetDefinition set = _snapshot.GearSets[SetId];
            StringName displacedId = set.MemberItemIds
                .First(itemId =>
                    itemId != set.UsageAnchorItemId
                    && member.equipment_state.GetEntryForSlot(
                        _snapshot.Items[itemId].GetEquipmentSlotIdsTyped()[0]
                    )?.item_id == itemId
                );
            ItemDefinition displaced = _snapshot.Items[displacedId];
            member.equipment_state.ClearEntrySlot(
                displaced.GetEquipmentSlotIdsTyped()[0]
            );
            ItemDefinition crown = _snapshot.Items[set.UsageAnchorItemId];
            StringName crownSlot = crown.GetEquipmentSlotIdsTyped()[0];
            member.equipment_state.SetEquippedEntry(
                crownSlot,
                crown.ItemId,
                crown.GetEquipmentSlotIdsTyped(),
                EquipmentInstanceState.CreateInstance(
                    crown.ItemId,
                    "emperor:replacement_crown"
                )
            );
            return BuildHolder(coord);
        }

        internal void RemoveOneSetPieceAndRefresh(BattleUnitState holder)
        {
            GearSetDefinition set = _snapshot.GearSets[SetId];
            StringName equippedId = set.MemberItemIds.First(itemId =>
            {
                ItemDefinition item = _snapshot.Items[itemId];
                StringName slot = item.GetEquipmentSlotIdsTyped()[0];
                return holder.GetEquipmentView().GetEntryForSlot(slot)?.item_id == itemId;
            });
            ItemDefinition equipped = _snapshot.Items[equippedId];
            holder.GetEquipmentView().ClearSlot(equipped.GetEquipmentSlotIdsTyped()[0]);
            Runtime._unit_factory.RefreshEquipmentProjection(holder);
        }

        internal BattleState SetupBattle(
            IReadOnlyList<BattleUnitState> allies,
            IReadOnlyList<BattleUnitState> enemies
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(
                "ancient_emperor_coordinated",
                new Vector2I(10, 10)
            );
            BattleTestFixture.InstallUnits(state, allies, enemies);
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = 0 }
                )
            );
            Runtime.SetupStateForTests(state);
            state.active_unit_id = allies[0].unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            return state;
        }

        internal BattleAvailableSkillEntry FindEntry(
            BattleUnitState commander,
            BattleState state,
            StringName skillId
        ) => new BattleSkillAvailabilityService(
                _snapshot.Skills,
                _snapshot.EquipmentAbilityBindings,
                _snapshot.Items
            )
            .BuildView(
                new BattleSkillAvailabilityQuery
                {
                    User = commander,
                    IncludeKnownSkills = false,
                    IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                    BattleState = state,
                    WorldStep = 0,
                }
            )
            .SkillEntries.Single(entry => entry.EntryRef.SkillId == skillId);

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characters?.Dispose();
        }
    }
}
