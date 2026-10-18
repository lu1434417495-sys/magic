using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_vipers_kiss_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "vipers_kiss_set";
    private static readonly StringName SummonSkillId = "equipment_viper_call_snakes";
    private static readonly StringName BindSkillId = "equipment_viper_snake_bind";
    private static readonly StringName ShedSkillId = "equipment_viper_shedding";
    private static readonly StringName AntidoteSkillId = "equipment_viper_antidote";
    private static readonly StringName ParalysisSkillId = "equipment_viper_toxin_paralysis";
    private static readonly StringName SleepSkillId = "equipment_viper_toxin_sleep";
    private static readonly StringName LethalSkillId = "equipment_viper_toxin_lethal";
    private static readonly StringName FangSkillId = "equipment_viper_fang_bite";
    private static readonly StringName CommandSkillId = "equipment_viper_command_snakes";
    private static readonly StringName SacredHealSkillId = "weapon_warhammer_sacred_heal";
    private static readonly StringName SnakeSkillId = "equipment_viper_snake_bite";
    private static readonly (StringName Item, StringName Slot)[] Members =
    {
        ("armor_vipers_kiss_head", "head"), ("armor_vipers_kiss_body", "body"),
        ("armor_vipers_kiss_hands", "hands"), ("armor_vipers_kiss_feet", "feet"),
        ("acc_vipers_kiss_cloak", "cloak"), ("acc_vipers_kiss_necklace", "necklace"),
        ("acc_vipers_kiss_ring_1", "ring_1"), ("acc_vipers_kiss_ring_2", "ring_2"),
        ("acc_vipers_kiss_trinket", "special_trinket"), ("acc_vipers_kiss_badge", "badge"),
    };
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionProjection();
            TestActualHpLossTagOwnership();
            TestProductionSetCombatBindings();
            TestRecoveryApplicabilityOptIn();
            TestProductionPoisonAntidote();
            TestProductionSleepLethalAndFangCommands();
            TestShedLegalityAndHealing();
            TestSummonNoSpaceRejectsBeforeCost();
            TestSummonSharedUseAndRealSnakeAttack();
            TestBindEscapesBeforeEachTick();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Viper's Kiss set regression"));
    }

    private void TestProductionProjection()
    {
        using Fixture fixture = Fixture.Build();
        _test.True(fixture.GearSets.ContainsKey(SetId), "production snapshot 应包含毒蛇之吻套装。");
        int total = 0;
        foreach ((StringName itemId, _) in Members)
        {
            _test.True(fixture.Items.TryGetValue(itemId, out ItemDefinition item), $"缺少套装成员 {itemId}。");
            if (item != null) total += item.BasePrice;
        }
        _test.Eq(total, 118000, "十件世界唯一装备总价应为118000。");
        ItemDefinition[] members = Members.Select(value => fixture.Items[value.Item]).ToArray();
        _test.Eq(SumModifier(members, "armor_ac_bonus"), 7, "十件套固定护甲应合计AC+7。");
        _test.Eq(SumModifier(members, "mp_max"), 10, "蛇笛应提供最大MP+10。");
        _test.Eq(SumModifier(members, "move_point_capacity_bonus"), 1, "长靴应提供移动点上限+1。");
        _test.Eq(SumModifier(members, "character_hp_max_percent_bonus"), 15, "鳞甲应提供纯人物最大生命+15%。");
        BattleUnitState holder = fixture.BuildSetUnit("projection");
        GearSetActivationSummary active = GearSetEvaluationService
            .Evaluate(holder.GetEquipmentView(), fixture.Items, fixture.GearSets)
            .ActiveSets.Single(value => value.GearSetId == SetId);
        _test.Eq(active.EquippedPieceCount, 10, "十件正式实例应激活完整套装。");
        _test.True(active.Thresholds.All(value => value.IsActive), "2/4/6/8/10件阈值应全部激活。");
        _test.True(fixture.Skills.ContainsKey(SummonSkillId) && fixture.Skills.ContainsKey(SnakeSkillId),
            "production snapshot 应包含召唤与魔蛇攻击技能。");
        EquipmentExplorationModifierSnapshot exploration = fixture.ResolveExploration();
        AssertCheckBonus(exploration, AbilityCheckKind.SleightOfHand, 3, "巧手");
        AssertCheckBonus(exploration, AbilityCheckKind.Nature, 4, "自然");
        AssertCheckBonus(exploration, AbilityCheckKind.Perception, 2, "感知");
    }

    private void TestActualHpLossTagOwnership()
    {
        var ordinaryPoison = new DamageEventResult
        {
            DamageTag = "poison",
            HpDamage = 24,
            OriginalTypeHpDamage = 24,
        };
        _test.True(
            BattleDamageResolver.HasOriginalTypeHpLoss(
                new[] { ordinaryPoison },
                "poison"
            ),
            "普通未转移毒伤的默认null转移目标不得阻断实际生命损失门槛。"
        );

        DamageEventResult redirectedPoison = ordinaryPoison;
        redirectedPoison.RedirectedToUnitId = "protector";
        redirectedPoison.PacketSegments = new[]
        {
            new BattleDamagePacketSegment("poison", 24, 24, 24),
        };
        _test.False(
            BattleDamageResolver.HasOriginalTypeHpLoss(
                new[] { redirectedPoison },
                "poison"
            ),
            "真正转移到保护者的毒伤不得替原目标满足实际生命损失门槛。"
        );

        var absorbedPoison = new DamageEventResult
        {
            DamageTag = "poison",
            HpDamage = 0,
            ShieldAbsorbed = 12,
            TemporaryHpAbsorbed = 12,
            OriginalTypeHpDamage = 0,
        };
        _test.False(
            BattleDamageResolver.HasOriginalTypeHpLoss(
                new[] { absorbedPoison },
                "poison"
            ),
            "仅由护盾或临时生命吸收的毒伤不得满足实际生命损失门槛。"
        );
    }

    private void AssertCheckBonus(EquipmentExplorationModifierSnapshot snapshot,
        AbilityCheckKind kind, int expected, string label)
    {
        int actual = AbilityCheckService.GetAppliedEquipmentBonuses(
            kind, snapshot.AbilityCheckBonuses, Array.Empty<StringName>()).Sum(value => value.Bonus);
        _test.Eq(actual, expected, $"正式装备检定消费者应取得{label}+{expected}。");
    }

    private static int SumModifier(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId)
            .Sum(modifier => modifier.Value);

    private void TestShedLegalityAndHealing()
    {
        using Fixture fixture = Fixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("shed");
        BattleState state = fixture.Setup("viper_shed", holder, Enemy("shed_enemy", new Vector2I(6, 6)));
        BattleAvailableSkillEntry entry = FindSkill(fixture, holder, state, ShedSkillId);
        BattleCommand command = SkillCommand(holder, holder, entry, ShedSkillId);
        _test.False(fixture.Runtime.PreviewCommand(command)?.allowed ?? true,
            "满血且没有可驱散有害状态时蜕皮应非法。");
        holder.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "poisoned", stacks = 1, duration = 120,
            counts_as_debuff_override = true, counts_as_debuff = true,
            dispellable_harmful_magic = true, self_save_tag = "poison",
        });
        _test.True(fixture.Runtime.PreviewCommand(command)?.allowed == true,
            "满血但有可驱散有害状态时蜕皮应合法。");
        holder.EraseStatusEffect("poisoned");
        holder.SetCurrentHp(50);
        _test.True(fixture.Runtime.PreviewCommand(command)?.allowed == true, "受伤时蜕皮应合法。");
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.Eq(holder.GetCurrentHp(), 70, "最大生命100时蜕皮应恢复20点生命。");
    }

    private void TestRecoveryApplicabilityOptIn()
    {
        using Fixture fixture = Fixture.Build();
        _test.True(
            fixture.Skills[AntidoteSkillId].CombatProfile.RequireApplicableRecoveryTarget,
            "解毒剂应显式启用恢复目标资格检查。"
        );
        _test.True(
            fixture.Skills[ShedSkillId].CombatProfile.RequireApplicableRecoveryTarget,
            "蜕皮应显式启用恢复目标资格检查。"
        );
        foreach (StringName skillId in new[] { AntidoteSkillId, ShedSkillId })
        {
            _test.True(
                fixture.Skills[skillId].CombatProfile.EffectDefinitions.Count > 0
                    && fixture.Skills[skillId].CombatProfile.EffectDefinitions.All(effect =>
                        effect.EffectKind
                            is BattleEffectKind.Heal or BattleEffectKind.DispelMagic),
                $"启用恢复目标资格检查的正式技能 {skillId} 应只包含治疗/驱散效果。"
            );
        }
        _test.False(
            fixture.Skills[SacredHealSkillId].CombatProfile.RequireApplicableRecoveryTarget,
            "既有神圣治疗不应被新资格规则隐式改变。"
        );

        BattleUnitState healer = fixture.BuildSetUnit("legacy_heal");
        healer.AddKnownActiveSkill(SacredHealSkillId);
        healer.SetKnownSkillLevelTyped(SacredHealSkillId, 1);
        BattleState state = fixture.Setup(
            "viper_legacy_full_hp_heal",
            healer,
            Enemy("legacy_heal_enemy", new Vector2I(7, 7))
        );
        BattleSkillAvailabilityView view = new BattleSkillAvailabilityService(
            fixture.Skills,
            fixture.Bindings
        ).BuildView(new BattleSkillAvailabilityQuery
        {
            User = healer,
            IncludeKnownSkills = true,
            IncludeEquipmentSkills = false,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
            WorldStep = 0,
            BattleState = state,
        });
        _test.True(
            TryFind(view, SacredHealSkillId, out BattleAvailableSkillEntry entry)
                && fixture.Runtime.PreviewCommand(
                    SkillCommand(healer, healer, entry, SacredHealSkillId)
                )?.allowed == true,
            "未选择opt-in的既有纯治疗在满血目标上仍应保持原有合法性。"
        );
    }

    private void TestProductionPoisonAntidote()
    {
        using (Fixture fixture = Fixture.Build())
        {
            BattleUnitState holder = fixture.BuildSetUnit(
                "paralysis_antidote",
                new[] { Members[2] }
            );
            BattleUnitState target = Enemy("paralysis_antidote_target", new Vector2I(4, 3));
            BattleState state = fixture.Setup("viper_paralysis_antidote", holder, target);
            BattleAvailableSkillEntry paralysis = FindSkill(
                fixture,
                holder,
                state,
                ParalysisSkillId
            );
            using BattleEventBatch apply = fixture.Runtime.IssueCommand(
                SkillCommand(holder, target, paralysis, ParalysisSkillId)
            );
            _test.Eq(
                target.GetStatusEffect("paralyzed")?.self_save_tag ?? new StringName(""),
                new StringName("poison"),
                "真实麻痹毒触状态应保留其poison豁免标签。"
            );

            target.faction_id = holder.faction_id;
            holder.ResetPerTurnCharges();
            holder.SetCurrentAp(20);
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = holder.unit_id;
            BattleAvailableSkillEntry antidote = FindSkill(
                fixture,
                holder,
                state,
                AntidoteSkillId
            );
            BattleCommand command = SkillCommand(holder, target, antidote, AntidoteSkillId);
            _test.True(
                fixture.Runtime.PreviewCommand(command)?.allowed == true,
                "真实麻痹毒状态应使满血目标成为解毒剂合法目标。"
            );
            using BattleEventBatch cleanse = fixture.Runtime.IssueCommand(command);
            _test.False(target.HasStatusEffect("paralyzed"), "解毒剂应清除真实麻痹毒触状态。");
        }

        using (Fixture fixture = Fixture.Build())
        {
            BattleUnitState holder = fixture.BuildSetUnit(
                "set4_antidote",
                Members.Take(4).ToArray()
            );
            BattleUnitState target = Enemy("set4_antidote_target", new Vector2I(4, 3));
            BattleState state = fixture.Setup("viper_set4_antidote", holder, target);
            fixture.Runtime.GetDamageResolver().ResolveEffects(
                holder,
                target,
                new[] { BattleRuntimeEffectDefinitions.Damage("physical_pierce", 0, 0, 0, power: 1) },
                MeleeCommandContext(state, holder, target, 111)
            );
            _test.Eq(
                target.GetStatusEffect("poisoned")?.self_save_tag ?? new StringName(""),
                new StringName("poison"),
                "真实四件套追毒状态应保留其poison豁免标签。"
            );

            target.faction_id = holder.faction_id;
            holder.ResetPerTurnCharges();
            holder.SetCurrentAp(20);
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = holder.unit_id;
            BattleAvailableSkillEntry antidote = FindSkill(
                fixture,
                holder,
                state,
                AntidoteSkillId
            );
            using BattleEventBatch cleanse = fixture.Runtime.IssueCommand(
                SkillCommand(holder, target, antidote, AntidoteSkillId)
            );
            _test.False(target.HasStatusEffect("poisoned"), "解毒剂应清除真实四件套中毒状态。");
        }
    }

    private void TestProductionSleepLethalAndFangCommands()
    {
        using (Fixture fixture = Fixture.Build(new GArray { 1, 1, 1, 1 }))
        {
            BattleUnitState holder = fixture.BuildSetUnit("sleep_command", new[] { Members[2] });
            BattleUnitState target = Enemy("sleep_command_target", new Vector2I(4, 3));
            BattleState state = fixture.Setup("viper_sleep_command", holder, target);
            BattleAvailableSkillEntry entry = FindSkill(fixture, holder, state, SleepSkillId);
            BattleCommand command = SkillCommand(holder, target, entry, SleepSkillId);
            _test.True(fixture.Runtime.PreviewCommand(command)?.allowed == true,
                "睡眠毒触应通过正式命令预览。" );
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            BattleStatusEffectState sleeping = target.GetStatusEffect("sleeping");
            _test.True(sleeping != null, "睡眠毒触命中且固定豁免失败时应施加 sleeping。" );
            _test.Eq(sleeping?.duration ?? -1, 120, "睡眠毒触应持续120 TU。" );
            _test.True(sleeping?.break_on_positive_damage == true,
                "睡眠毒触应保留实际正伤害唤醒合同。" );

            fixture.Runtime.GetDamageResolver().ResolveEffects(
                holder,
                target,
                new[] { BattleRuntimeEffectDefinitions.Damage("physical_pierce", 0, 0, 0, power: 1) },
                DamageResolutionContext.ForSkill("viper_sleep_wake_probe")
                    .WithBattleState(state)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
            );
            _test.False(target.HasStatusEffect("sleeping"), "实际生命伤害应唤醒睡眠毒触目标。" );
        }

        using (Fixture fixture = Fixture.Build(new GArray { 1, 1 }))
        {
            BattleUnitState holder = fixture.BuildSetUnit("lethal_command", new[] { Members[2] });
            BattleUnitState target = Enemy("lethal_command_target", new Vector2I(4, 3));
            BattleState state = fixture.Setup("viper_lethal_command", holder, target);
            BattleAvailableSkillEntry entry = FindSkill(fixture, holder, state, LethalSkillId);
            BattleCommand command = SkillCommand(holder, target, entry, LethalSkillId);
            _test.True(fixture.Runtime.PreviewCommand(command)?.allowed == true,
                "致命毒触应通过正式命令预览。" );
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.Eq(target.GetCurrentHp(), 98, "致命毒触固定最小骰应造成2D6=2点毒伤。" );
            _test.Eq(holder.GetCurrentAp(), 19, "致命毒触正式命令应消耗1 AP。" );
        }

        using (Fixture fixture = Fixture.Build(new GArray { 8, 8, 8, 8, 8 }))
        {
            BattleUnitState holder = fixture.BuildSetUnit("fang_command", new[] { Members[5] });
            BattleUnitState target = Enemy("fang_command_target", new Vector2I(4, 3));
            BattleState state = fixture.Setup("viper_fang_command", holder, target);
            BattleAvailableSkillEntry entry = FindSkill(fixture, holder, state, FangSkillId);
            BattleCommand command = SkillCommand(holder, target, entry, FangSkillId);
            _test.True(fixture.Runtime.PreviewCommand(command)?.allowed == true,
                "毒牙撕咬应通过正式命令预览。" );
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.Eq(target.GetCurrentHp(), 60,
                "毒牙撕咬固定最大骰应造成2D8穿刺与3D8毒伤，共40点。" );
            AttackEffectResolutionResult fangResult =
                ((FailedSaveRollResolver)fixture.Runtime.GetDamageResolver()).LastAttackResult;
            DamageEventResult poisonDamage = (fangResult.DamageEvents
                    ?? Array.Empty<DamageEventResult>())
                .Single(damageEvent => damageEvent.DamageTag == "poison");
            _test.Eq(poisonDamage.HpDamage, 24,
                "毒牙撕咬的3D8毒素分段应实际扣除24点生命。" );
            _test.Eq(poisonDamage.OriginalTypeHpDamage, 24,
                "未转换的毒素分段应把24点实际生命损失归属于poison原类型。" );
            _test.Eq(target.GetStatusEffect("poisoned")?.duration ?? -1, 120,
                "毒伤实际入血且固定豁免失败时应中毒120 TU。" );
            _test.Eq(target.GetStatusEffect("paralyzed")?.duration ?? -1, 30,
                "毒牙撕咬同次豁免失败应追加麻痹30 TU。" );
            _test.Eq(holder.GetCurrentAp(), 18, "毒牙撕咬正式命令应消耗2 AP。" );
        }
    }

    private void TestProductionSetCombatBindings()
    {
        using Fixture fixture = Fixture.Build(new GArray
        {
            6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6,
        });
        BattleUnitState holder = fixture.BuildSetUnit("combat_bindings");
        BattleUnitState enemy = Enemy("combat_binding_target", new Vector2I(4, 3));
        BattleState state = fixture.Setup("viper_combat_bindings", holder, enemy);
        CombatEffectDefinition physical = BattleRuntimeEffectDefinitions.Damage(
            "physical_pierce",
            0,
            0,
            0,
            power: 1
        );

        AttackEffectResolutionResult clean = fixture.Runtime.GetDamageResolver().ResolveEffects(
            holder,
            enemy,
            new[] { physical },
            MeleeCommandContext(state, holder, enemy, 101)
        );
        _test.Eq(
            PoisonBonusDiceCount(clean),
            2,
            "production十件套普通近战应由最高替换档提供基础2D6毒伤。"
        );

        enemy.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "poisoned",
            duration = 120,
            stacks = 1,
        });
        AttackEffectResolutionResult poisoned = fixture.Runtime.GetDamageResolver().ResolveEffects(
            holder,
            enemy,
            new[] { physical },
            MeleeCommandContext(state, holder, enemy, 102)
        );
        _test.Eq(
            PoisonBonusDiceCount(poisoned),
            4,
            "目标在根命令起手已中毒时应取得基础2D6与乘毒2D6。"
        );

        int holderHp = holder.GetCurrentHp();
        fixture.Runtime.GetDamageResolver().ResolveEffects(
            enemy,
            holder,
            new[] { BattleRuntimeEffectDefinitions.Damage("poison", 0, 0, 0, power: 20) },
            DamageResolutionContext.ForSkill("viper_immunity_probe")
                .WithBattleState(state)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
        );
        _test.Eq(holder.GetCurrentHp(), holderHp, "production十件套应对毒伤提供真实免疫档。" );

        enemy.EraseStatusEffect("poisoned");
        holder.ResetPerTurnCharges(); holder.SetCurrentAp(20); state.active_unit_id = holder.unit_id;
        BattleAvailableSkillEntry domainEntry = FindSkill(
            fixture,
            holder,
            state,
            "equipment_viper_toxic_domain"
        );
        using BattleEventBatch domain = fixture.Runtime.IssueCommand(
            SkillCommand(holder, holder, domainEntry, "equipment_viper_toxic_domain")
        );
        _test.True(holder.HasStatusEffect("viper_venom_avatar"),
            "production十件套开启毒域应建立万毒化身状态。" );
        _test.Eq(
            BattleEquipmentDefenseRules.ArmorClassBonus(
                state,
                holder,
                fixture.Runtime.GetGridService()
            ),
            2,
            "production十件毒域应提供AC+2。"
        );
        // Activation may poison this nearby target. Isolate the avatar's base
        // replacement tier; the independent poisoned-target group is tested above.
        enemy.EraseStatusEffect("poisoned");
        AttackEffectResolutionResult avatar = fixture.Runtime.GetDamageResolver().ResolveEffects(
            holder,
            enemy,
            new[] { physical },
            MeleeCommandContext(state, holder, enemy, 103)
        );
        _test.Eq(
            PoisonBonusDiceCount(avatar),
            3,
            "万毒化身期间基础近战毒骰应由2D6替换为3D6。"
        );
        holder.ResetPerTurnCharges();
        BattleSkillAvailabilityView usedView = BuildView(fixture, holder, state);
        _test.True(
            TryFind(usedView, "equipment_viper_toxic_domain", out BattleAvailableSkillEntry usedDomain)
                && !usedDomain.IsSelectable
                && usedDomain.DisabledReason == "equipment_skill_usage_exhausted",
            "毒域提交后同一装备实例的每战入口应关闭。"
        );
    }

    private static int PoisonBonusDiceCount(AttackEffectResolutionResult result) =>
        (result.DamageEvents ?? Array.Empty<DamageEventResult>())
            .Where(damageEvent =>
                damageEvent.DamageTag == "poison"
                && damageEvent.DamageSourceGroup == "vipers_kiss"
                && damageEvent.BonusDamageDice.Count > 0)
            .Sum(damageEvent => damageEvent.BonusDamageDice.Count);

    private static DamageResolutionContext MeleeCommandContext(
        BattleState state,
        BattleUnitState source,
        BattleUnitState target,
        long actionId
    ) => DamageResolutionContext.Create(
            criticalHit: false,
            attackSuccess: true,
            secondaryHitSuccess: false,
            skillId: "viper_production_melee_probe"
        )
        .WithBattleState(state)
        .WithDamageOriginKind(
            BattleDamageOriginContentRules.ResolveProducerOrigin(
                BattleDamageOriginKind.MainDirectEffect,
                source,
                target
            )
        )
        .WithAttackCheck()
        .WithDamageRollMode("average")
        .WithAttackAction(new BattleAttackActionContext(
            new BattleAttackActionId(actionId),
            actionId,
            BattleEffectOrigin.PlayerCommand(),
            BattleAttackDeliveryKind.MeleeWeapon,
            new BattleRootDamageCommandState(state)
        ));

    private void TestSummonSharedUseAndRealSnakeAttack()
    {
        using Fixture fixture = Fixture.Build(new GArray { 1, 1, 4, 3 });
        BattleUnitState holder = fixture.BuildSetUnit("summon");
        holder.SetAnchorCoord(new Vector2I(3, 3));
        BattleUnitState enemy = Enemy("snake_target", new Vector2I(6, 3));
        BattleState state = fixture.Setup("viper_summon", holder, enemy);
        BattleAvailableSkillEntry summonEntry = FindSkill(fixture, holder, state, SummonSkillId);
        BattleAvailableSkillEntry bindEntry = FindSkill(fixture, holder, state, BindSkillId);
        long summonSeed = FindSummonRollForEightSeed();
        TrueRandomSeedService.ConfigureDeterministicForTests(summonSeed);
        long expectedNextRandom = TrueRandomSeedService.GenerateSeed();
        TrueRandomSeedService.ConfigureDeterministicForTests(summonSeed);
        _test.True(
            fixture.Runtime.PreviewCommand(
                SkillCommand(holder, holder, summonEntry, SummonSkillId)
            )?.allowed == true,
            "唤蛇正式预览应保持合法。"
        );
        _test.Eq(
            TrueRandomSeedService.GenerateSeed(),
            expectedNextRandom,
            "唤蛇preview不得推进正式随机源。"
        );
        TrueRandomSeedService.ConfigureDeterministicForTests(summonSeed);
        try
        {
            using BattleEventBatch summonBatch = fixture.Runtime.IssueCommand(
                SkillCommand(holder, holder, summonEntry, SummonSkillId));
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
        }
        List<BattleUnitState> snakes = state.GetUnitsTyped().Where(unit =>
            unit?.IsAlive() == true && unit.ai_blackboard?.summoned == true
            && unit.ai_blackboard.summon_source_unit_id == holder.unit_id
            && unit.ai_blackboard.summon_state_key == "viper_snakes").ToList();
        _test.Eq(snakes.Count, 8, "固定正式随机源后2D4召唤应达到8条容量上限。");
        holder.ResetPerTurnCharges(); holder.SetCurrentAp(20); state.active_unit_id = holder.unit_id;
        BattleAvailableSkillEntry commandEntry = FindSkill(
            fixture, holder, state, CommandSkillId);
        using BattleEventBatch commandBatch = fixture.Runtime.IssueCommand(
            SkillCommand(holder, enemy, commandEntry, CommandSkillId));
        _test.Eq(
            state.GetUnitsTyped().Count(unit =>
                unit?.IsAlive() == true
                && unit.ai_blackboard?.summoned == true
                && unit.ai_blackboard.summon_source_unit_id == holder.unit_id
                && unit.ai_blackboard.summon_state_key == "viper_snakes"),
            8,
            "满8条蛇时指挥技能不应误触召唤或改变召唤数量。"
        );
        _test.True(snakes.All(unit => unit.ai_blackboard.summon_command_target_unit_id == enemy.unit_id),
            "指挥蛇群应把可见6格内敌人写入全部同源蛇的优先目标。");
        BattleUnitState snake = FindSnakeWithAdjacentTarget(
            fixture.Runtime,
            state,
            snakes,
            enemy
        );
        _test.True(snake != null && snake.KnowsActiveSkill(SnakeSkillId), "召唤蛇应真实掌握魔蛇撕咬。");
        if (snake != null)
        {
            _test.Eq(snake.attribute_snapshot.GetValue(AttributeService.HP_MAX), 10, "召唤蛇HP应为10。");
            _test.Eq(snake.GetCurrentAp(), 1, "召唤蛇AP应为1。");
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = snake.unit_id;
            snake.ResetPerTurnCharges(); snake.SetCurrentAp(1); snake.SetCurrentMovePoints(3);
            int before = enemy.GetCurrentHp();
            fixture.Runtime.ReplaceEnemyAiBrainsTyped(fixture.EnemyBrains);
            fixture.Runtime._ensure_ai_action_plan_for_unit(snake);
            BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(snake);
            fixture.Runtime._bind_ai_helper_services_for_decision(snake, context);
            BattleAiDecision decision = fixture.Runtime._ai_service.ChooseCommand(context, captureTrace: true)?.Decision;
            _test.Eq(decision?.command?.skill_id ?? new StringName(""), SnakeSkillId,
                "正式AI在相邻受指挥目标前应选择魔蛇撕咬。");
            if (decision?.command != null)
            {
                BattleAiDecisionCommitter.Commit(snake, decision);
                using BattleEventBatch attack = fixture.Runtime.IssueCommand(decision.command);
            }
            context?.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
            _test.True(enemy.GetCurrentHp() < before, "召唤蛇应通过正式技能命令造成穿刺与毒伤。");
        }
        holder.ResetPerTurnCharges();
        BattleSkillAvailabilityView exhausted = BuildView(fixture, holder, state);
        _test.True(TryFind(exhausted, BindSkillId, out BattleAvailableSkillEntry shared)
            && !shared.IsSelectable && shared.DisabledReason == "equipment_skill_usage_exhausted",
            "唤蛇后蛇群缠绕应因共享每日一次而不可用。");
        state.RemoveUnit(holder.unit_id);
        Advance(fixture.Runtime, state, 5);
        _test.False(snakes.Any(unit => unit.IsAlive()), "召唤来源离场后同源蛇应在时间轴清理点全部消散。");
    }

    private static long FindSummonRollForEightSeed()
    {
        for (int seed = 1; seed <= 10_000; seed++)
        {
            TrueRandomSeedService.ConfigureDeterministicForTests(seed);
            int first = TrueRandomSeedService.RandiRange(1, 4);
            int second = TrueRandomSeedService.RandiRange(1, 4);
            if (
                first == 4
                && second == 4
            )
            {
                TrueRandomSeedService.ClearDeterministicForTests();
                return seed;
            }
        }
        TrueRandomSeedService.ClearDeterministicForTests();
        throw new InvalidOperationException("无法为2D4召唤找到确定性的8条蛇测试种子。");
    }

    private void TestSummonNoSpaceRejectsBeforeCost()
    {
        using Fixture fixture = Fixture.Build(new GArray { 4, 4 });
        BattleUnitState holder = fixture.BuildSetUnit("no_space");
        holder.SetAnchorCoord(Vector2I.Zero);
        BattleState state = WeaponAbilityCommandTestSupport.BuildFlatState(
            "viper_no_space", holder, null, 0, 0, Vector2I.One);
        fixture.Runtime.SetupStateForTests(state); holder.ResetPerTurnCharges(); holder.SetCurrentAp(20);
        BattleSkillAvailabilityView view = BuildView(fixture, holder, state);
        _test.True(TryFind(view, SummonSkillId, out BattleAvailableSkillEntry entry)
            && !entry.IsSelectable && entry.DisabledReason == "summon_no_legal_space",
            "没有任何合法落点时召唤入口应正式禁用。");
        int ap = holder.GetCurrentAp();
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(
            SkillCommand(holder, holder, entry, SummonSkillId));
        _test.Eq(holder.GetCurrentAp(), ap, "无空间拒绝不得消耗AP。");
        _test.False(state.GetUnitsTyped().Any(unit => unit?.ai_blackboard?.summoned == true),
            "无空间拒绝不得产生部分召唤物。");
    }

    private void TestBindEscapesBeforeEachTick()
    {
        using (Fixture fixture = Fixture.Build(new GArray { 1, 6, 6 }))
        {
            BattleUnitState holder = fixture.BuildSetUnit("bind_escape");
            BattleUnitState enemy = Enemy("bind_escape_target", new Vector2I(3, 1));
            BattleState state = fixture.Setup("viper_bind_escape", holder, enemy);
            BattleAvailableSkillEntry entry = FindSkill(fixture, holder, state, BindSkillId);
            using BattleEventBatch bind = fixture.Runtime.IssueCommand(SkillCommand(holder, enemy, entry, BindSkillId));
            BattleStatusEffectState status = enemy.GetStatusEffect("restrained");
            _test.True(status != null && status.self_save_dc > 0, "缠绕应冻结成长力量挣脱DC。");
            if (status != null)
            {
                status.self_save_roll_override = 20; enemy.SetStatusEffect(status);
                int hp = enemy.GetCurrentHp(); Advance(fixture.Runtime, state, 60);
                _test.Eq(enemy.GetCurrentHp(), hp, "60TU挣脱成功应先移除状态且不结算毒伤。");
                _test.False(enemy.HasStatusEffect("restrained"), "成功挣脱后束缚应消失。");
            }
        }
        using (Fixture fixture = Fixture.Build(new GArray { 1, 6, 6, 6, 6 }))
        {
            BattleUnitState holder = fixture.BuildSetUnit("bind_terminal");
            BattleUnitState enemy = Enemy("bind_terminal_target", new Vector2I(3, 1));
            BattleState state = fixture.Setup("viper_bind_terminal", holder, enemy);
            BattleAvailableSkillEntry entry = FindSkill(fixture, holder, state, BindSkillId);
            using BattleEventBatch bind = fixture.Runtime.IssueCommand(SkillCommand(holder, enemy, entry, BindSkillId));
            BattleStatusEffectState status = enemy.GetStatusEffect("restrained");
            if (status == null) { _test.Fail("终点测试应施加束缚。"); return; }
            status.self_save_roll_override = 1; enemy.SetStatusEffect(status);
            Advance(fixture.Runtime, state, 120);
            _test.True(enemy.GetCurrentHp() < 100, "60与120TU挣脱失败应结算持续毒伤。");
            _test.False(enemy.HasStatusEffect("restrained"), "120TU终点应先结算挣脱/伤害再到期。");
        }
    }

    private static void Advance(BattleRuntimeModule runtime, BattleState state, int tu)
    {
        state.timeline.tu_per_tick = 5;
        foreach (BattleUnitState unit in state.GetUnitsTyped()) unit.SetActionThresholdTyped(1_000_000);
        if (state.PhaseKind == BattlePhaseKind.UnitActing
            && state.TryGetUnitTyped(state.active_unit_id, out BattleUnitState active))
        {
            using BattleEventBatch end = runtime.IssueCommand(
                new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = active.unit_id });
            if (state.PhaseKind == BattlePhaseKind.ChoosingFacing)
            {
                using BattleEventBatch facing = runtime.IssueCommand(new BattleCommand
                {
                    CommandKind = BattleCommandKind.ConfirmFacing,
                    unit_id = active.unit_id,
                    Facing = active.Facing,
                });
            }
        }
        if (state.PhaseKind != BattlePhaseKind.TimelineRunning || state.timeline.frozen)
            throw new InvalidOperationException($"时间轴推进前应结束行动，实际phase={state.PhaseKind} frozen={state.timeline.frozen}。");
        using BattleEventBatch batch = runtime.advance(tu / 5);
    }

    private static BattleUnitState FindSnakeWithAdjacentTarget(
        BattleRuntimeModule runtime,
        BattleState state,
        IReadOnlyList<BattleUnitState> snakes,
        BattleUnitState target
    )
    {
        Vector2I[] offsets = { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left };
        foreach (BattleUnitState snake in snakes ?? Array.Empty<BattleUnitState>())
        {
            if (snake?.IsAlive() != true)
                continue;
            foreach (Vector2I offset in offsets)
            {
                Vector2I coord = snake.GetAnchorCoord() + offset;
                if (
                    runtime.GetGridService().CanPlaceFootprint(
                        state,
                        coord,
                        Vector2I.One,
                        target.unit_id,
                        target
                    )
                    && runtime.GetGridService().MoveUnit(state, target, coord)
                )
                {
                    return snake;
                }
            }
        }
        return null;
    }

    private static BattleAvailableSkillEntry FindSkill(Fixture fixture, BattleUnitState holder,
        BattleState state, StringName skillId)
    {
        if (!TryFind(BuildView(fixture, holder, state), skillId, out BattleAvailableSkillEntry entry))
            throw new InvalidOperationException($"missing Viper equipment skill {skillId}");
        if (!entry.IsSelectable) throw new InvalidOperationException($"disabled {skillId}: {entry.DisabledReason}");
        return entry;
    }

    private static BattleSkillAvailabilityView BuildView(Fixture fixture, BattleUnitState holder, BattleState state) =>
        new BattleSkillAvailabilityService(fixture.Skills, fixture.Bindings).BuildView(new BattleSkillAvailabilityQuery
        {
            User = holder, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection, WorldStep = 0, BattleState = state,
        });

    private static bool TryFind(BattleSkillAvailabilityView view, StringName skillId, out BattleAvailableSkillEntry result)
    {
        result = view?.SkillEntries?.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);
        return result != null;
    }

    private static BattleCommand SkillCommand(BattleUnitState user, BattleUnitState target,
        BattleAvailableSkillEntry entry, StringName skillId)
    {
        BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(user, target, entry, skillId);
        command.target_coord = target.GetAnchorCoord();
        return command;
    }

    private static BattleUnitState Enemy(StringName id, Vector2I coord)
    {
        BattleUnitState unit = new BattleUnitState { unit_id = id, display_name = id.ToString(), faction_id = "enemy" }
            .WithCombatResourcesForTest(hp: 100, stamina: 20, ap: 2, isAlive: true);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.SetAnchorCoord(coord); unit.SetEquipmentView(new EquipmentState()); return unit;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters; private readonly PartyState _party;
        private Fixture(CharacterManagementModule characters, PartyState party, BattleRuntimeModule runtime, ContentSnapshot snapshot)
        { _characters = characters; _party = party; Runtime = runtime; Items = snapshot.Items; GearSets = snapshot.GearSets; Skills = snapshot.Skills; Traits = snapshot.Traits; Bindings = snapshot.EquipmentAbilityBindings; EnemyBrains = snapshot.EnemyBrains; }
        internal BattleRuntimeModule Runtime { get; }
        internal IReadOnlyDictionary<StringName, ItemDefinition> Items { get; }
        internal IReadOnlyDictionary<StringName, GearSetDefinition> GearSets { get; }
        internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }
        internal IReadOnlyDictionary<StringName, TraitDefinition> Traits { get; }
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings { get; }
        internal IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> EnemyBrains { get; }
        internal static Fixture Build(GArray rolls = null)
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot(); PartyState party = new();
            party.SetMemberState(new PartyMemberState { member_id = "hero", display_name = "Hero", progression = new UnitProgress { unit_id = "hero", display_name = "Hero" }, equipment_state = new EquipmentState() });
            party.active_member_ids.Add("hero"); party.leader_member_id = "hero";
            CharacterManagementModule characters = new();
            characters.setup(party, snapshot.Skills, snapshot.Professions, snapshot.Achievements, snapshot.Items, snapshot.Quests, snapshot.Traits, null, new ProgressionIdentityCatalogData(), snapshot.GearSets);
            BattleRuntimeModule runtime = new();
            runtime.setup(characters, snapshot.Skills, item_defs: snapshot.Items, trait_defs: snapshot.Traits, equipment_ability_bindings: snapshot.EquipmentAbilityBindings);
            runtime.ConfigureDamageResolverForTests(new FailedSaveRollResolver(rolls ?? new GArray { 1, 1, 1, 1 }));
            runtime.ConfigureHitResolverForTests(new FixedHitResolver(20));
            return new Fixture(characters, party, runtime, snapshot);
        }
        internal BattleUnitState BuildSetUnit(
            string label,
            IEnumerable<(StringName Item, StringName Slot)> equippedMembers = null
        )
        {
            EquipmentState equipment = new();
            foreach ((StringName item, StringName slot) in equippedMembers ?? Members)
                equipment.SetEquippedEntry(slot, item, new GStringNameArray { slot }, EquipmentInstanceState.CreateInstance(item, $"eq_{label}_{item}"));
            _party.GetMemberState("hero").equipment_state = equipment;
            BattleUnitState unit = Runtime._unit_factory.BuildAllyUnits(_party, new GDictionary()).Single();
            unit.faction_id = "ally"; unit.SetAnchorCoord(new Vector2I(3, 3));
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100); unit.SetCurrentHp(100); unit.SetCurrentAp(20);
            return unit;
        }
        internal BattleState Setup(StringName id, BattleUnitState holder, BattleUnitState enemy)
        {
            BattleState state = WeaponAbilityCommandTestSupport.BuildFlatState(id, holder, enemy, 0, 0, new Vector2I(9, 9));
            Runtime.SetupStateForTests(state); holder.ResetPerTurnCharges(); return state;
        }
        internal EquipmentExplorationModifierSnapshot ResolveExploration()
        {
            EquipmentState equipment = _party.GetMemberState("hero").equipment_state;
            return EquipmentExplorationModifierResolver.Resolve(
                _characters.BuildEffectiveTraitProjectionForEquipmentView("hero", equipment),
                equipment, Bindings, Traits, Items);
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState()); _characters.Dispose(); }
    }

    private sealed partial class FailedSaveRollResolver : FixedRollDamageResolver
    {
        internal FailedSaveRollResolver(GArray rolls) : base(rolls) { }
        internal AttackEffectResolutionResult LastAttackResult { get; private set; }
        internal override AttackEffectResolutionResult ResolveAttackEffects(
            BattleUnitState source,
            BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        )
        {
            attackContext ??= new AttackContext();
            attackContext.AddSaveRollOverride(1);
            attackContext.AddSaveRollOverride(1);
            attackContext.AddSaveRollOverride(1);
            attackContext.AddSaveRollOverride(1);
            LastAttackResult = base.ResolveAttackEffects(
                source,
                target,
                effects,
                attackCheck,
                attackContext
            );
            return LastAttackResult;
        }
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context) =>
            base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { 1, 1, 1, 1 }));
    }
}
