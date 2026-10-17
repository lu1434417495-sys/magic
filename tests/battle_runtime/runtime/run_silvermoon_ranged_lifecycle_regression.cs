using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_silvermoon_ranged_lifecycle_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestBattleLocalLedgerResetsAcrossBattles();
            TestRangedReactionCompletesBeforePostCommandEffects();
            TestLethalRangedReactionReleasesReservation();
            TestEnhancedScatterAtNightAndUnderArtificialMoonlight();
            TestExcludedDamageOriginsAndTargetsDoNotMutateLedger();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        RequestTestExit(_test.Finish("Silvermoon ranged lifecycle regression"));
    }

    private void TestBattleLocalLedgerResetsAcrossBattles()
    {
        using var fixture = new PersistentSilvermoonFixture();
        BattleUnitState firstTarget = SilvermoonSetTestFixture.Enemy("first_battle_target");
        fixture.StartBattle("silvermoon_lifecycle_first", firstTarget);

        BattleEquipmentRangedAugmentOptionSnapshot initial = fixture.Option(firstTarget);
        _test.Eq(initial?.RemainingUses ?? -1, 3,
            "第一场战斗应从三次共享齐射额度开始。");

        fixture.IssueFocus(firstTarget, initial.ModifierId);
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(firstTarget).Count, 1,
            "TU0命中后应建立持续60TU的月标。");

        fixture.State.timeline.current_tu = 60;
        fixture.ResetActivation();
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(firstTarget).Count, 0,
            "月标在TU60边界应已到期。");
        fixture.IssueFocus(firstTarget, initial.ModifierId);
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(firstTarget).Count, 0,
            "月标虽已到期，TU60仍处于120TU重建冷却内。");

        fixture.State.timeline.current_tu = 120;
        fixture.ResetActivation();
        fixture.IssueFocus(firstTarget, initial.ModifierId);
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(firstTarget).Count, 1,
            "月标在TU120冷却边界应允许重新建立。");
        _test.Eq(fixture.Option(firstTarget)?.RemainingUses ?? -1, 0,
            "同场三次集火应耗尽共享齐射额度。");

        BattleUnitState secondTarget = SilvermoonSetTestFixture.Enemy("first_battle_target");
        fixture.StartBattle("silvermoon_lifecycle_second", secondTarget);
        _test.True(fixture.LastWritebackOk,
            "第一场战斗结束时应先通过正式battle-local writeback提交Party视图。");
        BattleEquipmentRangedAugmentOptionSnapshot reset = fixture.Option(secondTarget);
        _test.Eq(reset?.RemainingUses ?? -1, 3,
            "同一Party与角色进入下一场战斗后，齐射额度必须恢复为三次。");
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(secondTarget).Count, 0,
            "下一场战斗不得继承上一场的月标。");

        using BattleEventBatch batch = fixture.Runtime.IssueCommand(
            fixture.Command("basic_attack", secondTarget));
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(secondTarget).Count, 1,
            "下一场TU0即可重新建立月标，上一场120TU冷却不得泄漏。");
    }

    private void TestRangedReactionCompletesBeforePostCommandEffects()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState defender = SilvermoonSetTestFixture.Enemy("orbit_defender");
        fixture.Setup(false, defender);
        var resolver = new RangedCompletionOrderDamageResolver();
        BattleTestFixture.ConfigureDamageResolverForTests(fixture.Runtime, resolver);
        ReadyArcaneOrbit(defender);

        BattleEquipmentRangedAugmentOptionSnapshot option = Option(fixture, defender);
        BattleCommand command = FocusCommand(fixture, defender, option.ModifierId);
        int sourceHp = fixture.Source.GetCurrentHp();
        int defenderHp = defender.GetCurrentHp();
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);

        _test.Eq(sourceHp - fixture.Source.GetCurrentHp(), 8,
            "轨道法珠应由真实弓攻击触发，并复制长弓1D8反击攻击者。");
        _test.Eq(defenderHp - defender.GetCurrentHp(), 76,
            "来源存活时，原攻击与反应结算后才应继续完成2D8与6D8集火。");
        int reactionIndex = IndexOfLog(batch, "轨道法珠");
        int markIndex = IndexOfLog(batch, "月标锁定");
        _test.True(reactionIndex >= 0 && markIndex > reactionIndex,
            "事件批次中轨道法珠反应必须先于后置月标创建完成。");
        _test.True(resolver.VolleyObservedCompletedReaction,
            "齐射伤害开始结算时，轨道法珠的独立反应攻击必须已经完成。");
        _test.True(resolver.VolleyObservedCreatedMark,
            "齐射伤害开始结算时，后置月标必须已经创建。");
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(defender).Count, 1,
            "反应排空且来源仍存活后应建立月标。");
        _test.Eq(Option(fixture, defender)?.RemainingUses ?? -1, 2,
            "反应排空后应只提交一次齐射额度。");
    }

    private void TestLethalRangedReactionReleasesReservation()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState defender = SilvermoonSetTestFixture.Enemy("lethal_orbit_defender");
        fixture.Setup(false, defender);
        fixture.Source.SetCurrentHp(1);
        ReadyArcaneOrbit(defender);

        BattleEquipmentRangedAugmentOptionSnapshot option = Option(fixture, defender);
        BattleCommand command = FocusCommand(fixture, defender, option.ModifierId);
        int defenderHp = defender.GetCurrentHp();
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);

        _test.False(fixture.Source.IsAlive(),
            "真实轨道法珠反应应能在原命令后置阶段前击倒攻击者。");
        _test.Eq(defenderHp - defender.GetCurrentHp(), 28,
            "反应击倒来源时只保留原命令12点主伤与16点首击月辉，不得追加6D8集火。");
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(defender).Count, 0,
            "来源在反应阶段死亡后不得创建月标。");
        _test.True(fixture.Source.EquipmentRangedCommandState == null,
            "来源死亡清理必须移除待完成的远程命令状态。");
        foreach (KeyValuePair<StringName, BattleEquipmentRangedSourceRuntimeState> entry
                 in fixture.Source.EquipmentRangedRuntimeState.Sources)
        {
            _test.Eq(entry.Value?.VolleyUses ?? 0, 0,
                "反应击杀来源时不得提交预留的齐射次数。");
            _test.Eq(entry.Value?.VolleyReservations ?? 0, 0,
                "反应击杀来源时必须释放齐射reservation。");
            _test.True(entry.Value == null || entry.Value.MarkTargetUnitId == "",
                "反应击杀来源时不得残留月标目标。");
        }
        _test.Eq(IndexOfLog(batch, "月标锁定"), -1,
            "反应击杀来源的事件批次不得出现后置月标日志。");
    }

    private void TestEnhancedScatterAtNightAndUnderArtificialMoonlight()
    {
        VerifyEnhancedScatter(night: true);
        VerifyEnhancedScatter(night: false);
    }

    private void VerifyEnhancedScatter(bool night)
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            $"enhanced_anchor_{night}", coord: new Vector2I(4, 3));
        BattleUnitState selectedA = SilvermoonSetTestFixture.Enemy(
            $"enhanced_a_{night}", coord: new Vector2I(4, 4));
        BattleUnitState selectedB = SilvermoonSetTestFixture.Enemy(
            $"enhanced_b_{night}", coord: new Vector2I(5, 3));
        fixture.Setup(night, anchor, selectedA, selectedB);
        if (!night)
        {
            BattleAvailableSkillEntry moonlight =
                fixture.EquipmentSkill("equipment_silvermoon_moonlight");
            var cast = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = fixture.Source.unit_id,
                skill_id = moonlight.EntryRef.SkillId,
                skill_entry_id = moonlight.EntryRef.SkillEntryId,
                target_coord = fixture.Source.GetAnchorCoord(),
            };
            cast.AddTargetCoord(cast.target_coord);
            using BattleEventBatch moonlightBatch = fixture.Runtime.IssueCommand(cast);
            fixture.ResetActivation();
        }

        BattleEquipmentRangedAugmentOptionSnapshot option = Option(fixture, anchor);
        _test.True(option?.Enhanced == true,
            $"{(night ? "夜晚" : "真实人工月光")}应启用强化散射档。");
        if (option == null)
            return;

        BattleCommand scatter = fixture.Command("basic_attack", anchor);
        scatter.equipment_ranged_augment_modifier_id = option.ModifierId;
        scatter.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Scatter;
        scatter.SetEquipmentRangedAugmentTargetUnitIds(new[]
        {
            selectedA.unit_id,
            selectedB.unit_id,
        });
        BattlePreview preview = fixture.Runtime.PreviewCommand(scatter);
        IReadOnlyList<BattleEquipmentRangedTargetDamagePreview> targets =
            preview.EquipmentRangedDamagePreviewTyped?.Targets
            ?? Array.Empty<BattleEquipmentRangedTargetDamagePreview>();
        _test.Eq(TargetMaximum(targets, anchor.unit_id), 52,
            "强化散射预览的锚点应包含主伤增量4、首击2D8与散射4D8。");
        _test.Eq(TargetMaximum(targets, selectedA.unit_id), 32,
            "强化散射预览应为第一个次目标计入独立4D8。");
        _test.Eq(TargetMaximum(targets, selectedB.unit_id), 32,
            "强化散射预览应为第二个次目标计入独立4D8。");

        int anchorHp = anchor.GetCurrentHp();
        int aHp = selectedA.GetCurrentHp();
        int bHp = selectedB.GetCurrentHp();
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(scatter);
        _test.Eq(anchorHp - anchor.GetCurrentHp(), 60,
            "强化散射锚点应承受12点主伤、16点首击月辉与32点4D8散射。");
        _test.Eq(aHp - selectedA.GetCurrentHp(), 32,
            "强化散射应对第一个次目标独立造成4D8。");
        _test.Eq(bHp - selectedB.GetCurrentHp(), 32,
            "强化散射应对第二个次目标独立造成4D8。");
        _test.Eq(Option(fixture, anchor)?.RemainingUses ?? -1, 2,
            "强化散射命中多个目标仍只消耗一次共享齐射额度。");
    }

    private void TestExcludedDamageOriginsAndTargetsDoNotMutateLedger()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState enemy = SilvermoonSetTestFixture.Enemy("origin_enemy");
        BattleUnitState friendly = SilvermoonSetTestFixture.Enemy(
            "origin_friendly", coord: new Vector2I(2, 3));
        friendly.faction_id = "ally";
        fixture.Setup(false, enemy, friendly);

        using (BattleEventBatch markBatch = fixture.Runtime.IssueCommand(
                   fixture.Command("basic_attack", enemy)))
        {
        }
        fixture.ResetActivation();
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(enemy).Count, 1,
            "来源排除测试应先通过真实命令建立一个可观察月标。");

        SkillDefinition skill = fixture.Skills["basic_attack"];
        IReadOnlyList<CombatEffectDefinition> effects = skill.CombatProfile.EffectDefinitions;
        BattleEquipmentRangedAugmentOptionSnapshot option = Option(fixture, enemy);
        BattleCommand command = FocusCommand(fixture, enemy, option.ModifierId);
        using var batch = new BattleEventBatch();
        BattleEquipmentRangedRuntimeService service =
            fixture.Runtime._equipmentRangedRuntimeService;
        _test.True(service.BeginCommand(fixture.Source, command, skill, effects, batch),
            "来源排除测试需要先建立真实齐射reservation。");
        IBattleEquipmentRangedRuntime port = service;
        var parentResult = new AttackEffectResolutionResult
        {
            Applied = true,
            AttackSuccess = true,
            Damage = 5,
            HpDamage = 5,
        };

        int enemyHp = enemy.GetCurrentHp();
        foreach (BattleDamageOriginKind origin in new[]
                 {
                     BattleDamageOriginKind.EquipmentDirectReaction,
                     BattleDamageOriginKind.EquipmentTriggeredSkill,
                     BattleDamageOriginKind.TimelineUpkeep,
                     BattleDamageOriginKind.Terrain,
                     BattleDamageOriginKind.Reflection,
                     BattleDamageOriginKind.SelfDamage,
                 })
        {
            DamageResolutionContext context = DamageResolutionContext.Create(
                    false, true, false, skillId: skill.SkillId)
                .WithBattleState(fixture.State)
                .WithAttackCheck()
                .WithDamageOriginKind(origin);
            _test.Eq(port.ResolveMainDirectDamageMultiplierPercent(
                    fixture.Source, enemy, context), 100,
                $"{origin}来源不得获得银月150%主伤倍率。");
            AttackEffectResolutionResult result = port.ResolveAfterMainDirectDamage(
                fixture.Source,
                enemy,
                effects,
                context,
                parentResult,
                enemy.GetAnchorCoord());
            _test.Eq(result.HpDamage, 5,
                $"{origin}来源不得追加2D8或月标伤害。");
        }

        DamageResolutionContext mainDirect = DamageResolutionContext.Create(
                false, true, false, skillId: skill.SkillId)
            .WithBattleState(fixture.State)
            .WithAttackCheck()
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        foreach (BattleUnitState invalidTarget in new[] { fixture.Source, friendly })
        {
            _test.Eq(port.ResolveMainDirectDamageMultiplierPercent(
                    fixture.Source, invalidTarget, mainDirect), 100,
                "自伤或友方目标不得获得银月150%主伤倍率。");
            AttackEffectResolutionResult result = port.ResolveAfterMainDirectDamage(
                fixture.Source,
                invalidTarget,
                effects,
                mainDirect,
                parentResult,
                invalidTarget.GetAnchorCoord());
            _test.Eq(result.HpDamage, 5,
                "自伤或友方目标不得追加2D8或月标伤害。");
        }

        _test.Eq(enemy.GetCurrentHp(), enemyHp,
            "排除来源的观察调用不得改写敌方生命。");
        _test.Eq(fixture.Source.EquipmentRangedCommandState?.HitTargetOrder.Count ?? -1, 0,
            "排除来源及自伤/友方目标不得登记为齐射命中目标。");
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(enemy).Count, 1,
            "排除来源及自伤/友方目标不得错误消费既有月标。");

        service.SealCommand(fixture.Source);
        service.CompleteReadyCommands(batch);
        _test.Eq(Option(fixture, enemy)?.RemainingUses ?? -1, 3,
            "只有排除来源及无效目标时，reservation应释放且不得提交齐射次数。");
        _test.Eq(fixture.Runtime.CollectEquipmentRangedMarksForTarget(enemy).Count, 1,
            "无有效主直接命中时不得创建或覆盖既有月标。");
    }

    private static BattleEquipmentRangedAugmentOptionSnapshot Option(
        SilvermoonSetTestFixture fixture,
        BattleUnitState target
    ) => fixture.Runtime.CollectEquipmentRangedAugmentOptions(
        fixture.Source,
        fixture.Skills["basic_attack"],
        fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
        target
    ).FirstOrDefault();

    private static BattleCommand FocusCommand(
        SilvermoonSetTestFixture fixture,
        BattleUnitState target,
        StringName modifierId
    )
    {
        BattleCommand command = fixture.Command("basic_attack", target);
        command.equipment_ranged_augment_modifier_id = modifierId;
        command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        return command;
    }

    private static void ReadyArcaneOrbit(BattleUnitState defender)
    {
        defender.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "arcane_orbit_ready",
            source_unit_id = defender.unit_id,
            source_skill_id = "mage_arcane_orbit",
            source_skill_level = 3,
            power = 1,
            stacks = 1,
            duration = 75,
            stack_behavior = "add",
            stack_limit = 3,
        });
    }

    private static int IndexOfLog(BattleEventBatch batch, string fragment)
    {
        IReadOnlyList<string> lines = batch?.LogLinesTyped ?? Array.Empty<string>();
        for (int index = 0; index < lines.Count; index++)
        {
            if (lines[index]?.Contains(fragment, StringComparison.Ordinal) == true)
                return index;
        }
        return -1;
    }

    private static int TargetMaximum(
        IReadOnlyList<BattleEquipmentRangedTargetDamagePreview> targets,
        StringName targetUnitId
    ) => targets.FirstOrDefault(target => target.TargetUnitId == targetUnitId)
        ?.IncrementalMaximumHpDamage ?? -1;

    private sealed partial class RangedCompletionOrderDamageResolver
        : FixedHitMaxDamageResolver
    {
        private readonly HashSet<StringName> _completedAttackSkills = new();

        internal bool VolleyObservedCompletedReaction { get; private set; }
        internal bool VolleyObservedCreatedMark { get; private set; }

        internal override AttackEffectResolutionResult ResolveAttackEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        )
        {
            AttackEffectResolutionResult result = base.ResolveAttackEffects(
                sourceUnit,
                targetUnit,
                effectDefinitions,
                attackCheck,
                attackContext);
            if (attackContext != null && attackContext.SkillId != "")
                _completedAttackSkills.Add(attackContext.SkillId);
            return result;
        }

        internal override AttackEffectResolutionResult ResolveEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            DamageResolutionContext context
        )
        {
            if (context?.SkillId == "equipment_ranged_volley")
            {
                VolleyObservedCompletedReaction =
                    _completedAttackSkills.Contains("mage_arcane_orbit");
                VolleyObservedCreatedMark = context.DamageApplicationHookBatch
                    ?.LogLinesTyped.Any(line => line.Contains(
                        "月标锁定", StringComparison.Ordinal)) == true;
            }
            return base.ResolveEffects(sourceUnit, targetUnit, effectDefinitions, context);
        }
    }

    private sealed class PersistentSilvermoonFixture : IDisposable
    {
        private CharacterManagementModule _characters;
        private PartyState _party;
        private BattleState _state;
        private bool _disposed;

        internal PersistentSilvermoonFixture()
        {
            Snapshot = GameSessionTestFactory.GetProcessSnapshot();
            _party = new PartyState();
            var equipment = new EquipmentState();
            foreach ((StringName itemId, StringName slotId) in SilvermoonSetTestFixture.Members)
            {
                equipment.SetEquippedEntry(
                    slotId,
                    itemId,
                    new[] { slotId },
                    EquipmentInstanceState.CreateInstance(itemId, $"silvermoon_lifecycle_{slotId}"));
            }
            equipment.SetEquippedEntry(
                "main_hand",
                "ash_longbow",
                new StringName[] { "main_hand", "off_hand" },
                EquipmentInstanceState.CreateInstance(
                    "ash_longbow", "silvermoon_lifecycle_weapon"));
            var progression = new UnitProgress
            {
                unit_id = "hero",
                display_name = "银月游侠",
            };
            progression.SetSkillProgress(new UnitSkillProgress
            {
                skill_id = "basic_attack",
                skill_level = 1,
                is_learned = true,
            });
            _party.SetMemberState(new PartyMemberState
            {
                member_id = "hero",
                display_name = "银月游侠",
                progression = progression,
                equipment_state = equipment,
            });
            _party.active_member_ids.Add("hero");
            _party.leader_member_id = "hero";

        }

        internal ContentSnapshot Snapshot { get; }
        internal BattleRuntimeModule Runtime { get; private set; }
        internal BattleState State => _state;
        internal BattleUnitState Source { get; private set; }
        internal bool LastWritebackOk { get; private set; }

        internal void StartBattle(StringName battleId, params BattleUnitState[] enemies)
        {
            if (_state != null)
            {
                var port = new CaptureWritebackPort();
                using var writeback = new GameRuntimeBattleWritebackService();
                writeback.Setup(port);
                GameRuntimeBattleWritebackService.BattleLocalWritebackResult result =
                    writeback.CommitBattleLocalViewsToPartyStateTyped(_state, _party);
                LastWritebackOk = result.Ok && port.CandidateParty != null;
                if (!LastWritebackOk)
                {
                    throw new InvalidOperationException(
                        $"Silvermoon battle-local writeback failed: {result.ErrorCode}");
                }
                _party = port.CandidateParty;
                BattleTestFixture.DisposeBattleFixture(Runtime, _state);
                Runtime = null;
                _state = null;
                _characters.Dispose();
                _characters = null;
            }

            CreateRuntime();

            Source = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
            Source.AddKnownActiveSkill("basic_attack");
            Source.SetKnownSkillLevelTyped("basic_attack", 1);
            Source.faction_id = "ally";
            Source.SetAnchorCoord(new Vector2I(1, 3));
            Source.attribute_snapshot.SetValue("hp_max", 1000);
            Source.attribute_snapshot.SetValue("mp_max", 500);
            Source.attribute_snapshot.SetValue("stamina_max", 500);
            Source.attribute_snapshot.SetValue("aura_max", 100);
            Source.attribute_snapshot.SetValue("constitution", 22);
            Source.attribute_snapshot.SetValue("attack_bonus", 8);
            Source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            Source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
            Source.SetCombatResources(1000, 500, 500, 100, 3, 4);

            _state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(12, 10));
            _state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 7 }));
            BattleTestFixture.InstallUnits(_state, new[] { Source }, enemies);
            Runtime.SetupStateForTests(_state);
            ResetActivation();
        }

        private void CreateRuntime()
        {
            _characters = new CharacterManagementModule();
            _characters.setup(
                _party,
                Snapshot.Skills,
                Snapshot.Professions,
                Snapshot.Achievements,
                Snapshot.Items,
                Snapshot.Quests,
                Snapshot.Traits,
                null,
                new ProgressionIdentityCatalogData(),
                Snapshot.GearSets);
            Runtime = new BattleRuntimeModule();
            Runtime.setup(
                _characters,
                Snapshot.Skills,
                item_defs: Snapshot.Items,
                trait_defs: Snapshot.Traits,
                equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);
            BattleTestFixture.ConfigureDamageResolverForTests(
                Runtime, new FixedHitMaxDamageResolver());
            Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
        }

        internal void ResetActivation()
        {
            Source.ResetPerTurnCharges();
            Source.ResetTurnStateForTurnStartTyped();
            Source.SetCombatResources(Source.GetCurrentHp(), Source.GetCurrentMp(), 500, 100, 3, 4);
            Source.SetCooldownTyped("basic_attack", 0);
            _state.PhaseKind = BattlePhaseKind.UnitActing;
            _state.active_unit_id = Source.unit_id;
        }

        internal BattleEquipmentRangedAugmentOptionSnapshot Option(BattleUnitState target)
        {
            SkillDefinition skill = Snapshot.Skills["basic_attack"];
            return Runtime.CollectEquipmentRangedAugmentOptions(
                Source,
                skill,
                skill.CombatProfile.EffectDefinitions,
                target).FirstOrDefault();
        }

        internal BattleCommand Command(StringName skillId, BattleUnitState target)
        {
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = Source.unit_id,
                skill_id = skillId,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
                target_unit_id = target.unit_id,
                target_coord = target.GetAnchorCoord(),
            };
            command.AddTargetUnitId(target.unit_id);
            return command;
        }

        internal void IssueFocus(BattleUnitState target, StringName modifierId)
        {
            BattleCommand command = Command("basic_attack", target);
            command.equipment_ranged_augment_modifier_id = modifierId;
            command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
            using BattleEventBatch batch = Runtime.IssueCommand(command);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            if (Runtime != null)
                BattleTestFixture.DisposeBattleFixture(Runtime, _state);
            Runtime = null;
            _state = null;
            _characters?.Dispose();
            _characters = null;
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
