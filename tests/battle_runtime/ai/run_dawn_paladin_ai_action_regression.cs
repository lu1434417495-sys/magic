using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_dawn_paladin_ai_action_regression : LifecycleTestSceneTree
{
    private static readonly StringName BrainId = "frontline_bulwark";
    private static readonly StringName SupportStateId = "support";
    private static readonly StringName AvatarSkillId = "equipment_dawn_paladin_avatar";
    private static readonly StringName AvatarStatusId = "dawn_paladin_avatar";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestTemporaryHpEffectiveTargetIdentityUnion();
            TestProductionAvatarCandidateIsChosenAndExecuted();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Dawn Paladin AI action regression"));
    }

    private void TestTemporaryHpEffectiveTargetIdentityUnion()
    {
        using var scoreService = new BattleAiScoreService();

        BattleAiScoreInput overlapping = BuildTemporaryHpScoreInput(
            new BattleTemporaryHitPointGrantPreviewResult("target_a", 0, 30, 30, 100),
            new BattleTemporaryHitPointGrantPreviewResult("target_b", 0, 30, 30, 100),
            new BattleTemporaryHitPointGrantPreviewResult("target_b", 0, 30, 30, 100)
        );
        overlapping.effective_target_count = 1;
        overlapping.ally_target_count = 1;
        overlapping.CountedEffectiveTargetIdsTyped.Add("target_a");
        overlapping.CountedAllyTargetIdsTyped.Add("target_a");
        scoreService.PopulateEquipmentTemporaryHitPointMetrics(overlapping);
        _test.Eq(
            overlapping.effective_target_count,
            2,
            "既有有效目标 A 与临时生命 A/B 应按目标并集计为 2。"
        );
        _test.Eq(
            overlapping.ally_target_count,
            2,
            "重复临时生命 grant 不应重复增加友方目标数。"
        );

        BattleAiScoreInput independent = BuildTemporaryHpScoreInput(
            new BattleTemporaryHitPointGrantPreviewResult("target_a", 0, 30, 30, 100),
            new BattleTemporaryHitPointGrantPreviewResult("target_b", 0, 30, 30, 100)
        );
        independent.effective_target_count = 1;
        independent.ally_target_count = 1;
        independent.CountedEffectiveTargetIdsTyped.Add("target_c");
        independent.CountedAllyTargetIdsTyped.Add("target_c");
        scoreService.PopulateEquipmentTemporaryHitPointMetrics(independent);
        _test.Eq(
            independent.effective_target_count,
            3,
            "既有有效目标 C 与独立临时生命 A/B 应按目标并集计为 3。"
        );
        _test.Eq(
            independent.ally_target_count,
            3,
            "独立的三个友方目标应各计一次。"
        );

        BattleAiScoreInput ignored = BuildTemporaryHpScoreInput(
            new BattleTemporaryHitPointGrantPreviewResult("target_zero", 30, 30, 30, 100)
        );
        ignored.preview.SetEquipmentAbilityPreview(
            new BattleEquipmentAbilityCommandPreviewResult
            {
                Triggered = true,
                Actions = new BattleEquipmentAbilityActionPreviewResult[]
                {
                    new()
                    {
                        Supported = true,
                        Applied = false,
                        TemporaryHitPointGrants = new[]
                        {
                            new BattleTemporaryHitPointGrantPreviewResult(
                                "target_zero",
                                30,
                                30,
                                30,
                                100
                            ),
                        },
                    },
                    new()
                    {
                        Supported = false,
                        Applied = true,
                        TemporaryHitPointGrants = new[]
                        {
                            new BattleTemporaryHitPointGrantPreviewResult(
                                "target_unsupported",
                                0,
                                30,
                                30,
                                100
                            ),
                        },
                    },
                },
            }
        );
        scoreService.PopulateEquipmentTemporaryHitPointMetrics(ignored);
        _test.Eq(
            ignored.effective_target_count,
            0,
            "零提升和 unsupported 临时生命 preview 不得增加有效目标。"
        );
        _test.Eq(
            ignored.estimated_temporary_hp_granted,
            0,
            "零提升和 unsupported 临时生命 preview 不得产生数值收益。"
        );
    }

    private static BattleAiScoreInput BuildTemporaryHpScoreInput(
        params BattleTemporaryHitPointGrantPreviewResult[] grants
    )
    {
        var preview = new BattlePreview { allowed = true };
        preview.SetEquipmentAbilityPreview(
            new BattleEquipmentAbilityCommandPreviewResult
            {
                Triggered = true,
                Actions = new BattleEquipmentAbilityActionPreviewResult[]
                {
                    new()
                    {
                        Supported = true,
                        Applied = true,
                        TemporaryHitPointGrants = grants,
                    },
                },
            }
        );
        return new BattleAiScoreInput { preview = preview };
    }

    private void TestProductionAvatarCandidateIsChosenAndExecuted()
    {
        using var fixture = new DawnAiFixture();
        BattleUnitState wearer = fixture.BuildFullSetWearer();
        BattleUnitState ally = DawnAiFixture.BuildUnit(
            "dawn_ai_ally",
            "player",
            new Vector2I(4, 3),
            hp: 120,
            maxHp: 300
        );
        BattleUnitState enemy = DawnAiFixture.BuildUnit(
            "dawn_ai_enemy",
            "enemy",
            new Vector2I(5, 3),
            hp: 300,
            maxHp: 300
        );
        fixture.Start(new[] { wearer, ally }, new[] { enemy });
        fixture.Runtime.ReplaceEnemyAiBrainsTyped(fixture.Snapshot.EnemyBrains);

        EnemyAiBrainDefinition brain = fixture.Snapshot.EnemyBrains[BrainId];
        using BattleAiRuntimeActionPlan plan = new BattleAiActionAssembler().BuildUnitActionPlan(
            wearer,
            brain,
            fixture.Snapshot.Skills,
            skillCatalog: null,
            fixture.Snapshot.EquipmentAbilityBindings,
            fixture.Snapshot.Items,
            fixture.State,
            fixture.State.GetEnvironmentSnapshot().WorldStep
        );
        _test.True(
            plan.TryGetSkillAffordanceRecordTyped(
                AvatarSkillId,
                out BattleAiSkillAffordanceRecord affordance
            ),
            "晨光化身应进入生产 AI affordance 计划。"
        );
        _test.True(
            affordance?.is_generatable == true
                && affordance.affordances.Contains(new StringName("self_or_ally_buff")),
            "晨光化身应作为可生成的 self_or_ally_buff 候选。"
        );
        BattleAiRuntimeActionEntry generated = plan
            .GetActionEntries(SupportStateId)
            .FirstOrDefault(entry =>
                entry?.Metadata.generated == true
                && entry.Metadata.skill_id == AvatarSkillId
            );
        _test.True(generated?.Action is UseUnitSkillActionDefinition,
            "support 状态应从生产装备授予生成晨光化身候选。"
        );

        fixture.Runtime._ensure_ai_action_plan_for_unit(wearer);
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(wearer);
        fixture.Runtime._bind_ai_helper_services_for_decision(wearer, context);
        context.trace_enabled = true;
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattleAiDecisionResult decisionResult = fixture.Runtime._ai_service
            .ChooseCommand(context, captureTrace: true);
        BattleAiDecision decision = decisionResult?.Decision;
        try
        {
            _test.Eq(
                decision?.command?.skill_id ?? new StringName(""),
                AvatarSkillId,
                $"低血友军场景下，正式 AI 决策应选择晨光化身。{FormatTurnTrace(decisionResult?.TurnTrace)}"
            );
            _test.True(
                decision?.command?.skill_entry_id != "",
                "AI 命令应保留装备授予 entry，供正式次数提交。"
            );
            _test.True(
                (decision?.skill_score_input ?? decision?.score_input)
                    ?.estimated_temporary_hp_granted > 0,
                "晨光化身候选应消费正式 preview 的临时生命增量。"
            );
            _test.Eq(
                (decision?.skill_score_input ?? decision?.score_input)
                    ?.effective_target_count ?? 0,
                2,
                "同一两名目标的状态与临时生命不得被重复计入有效目标数。"
            );
            BattleAiContext afterContext =
                fixture.Runtime._prepare_ai_context_for_decision(wearer);
            fixture.Runtime._bind_ai_helper_services_for_decision(wearer, afterContext);
            try
            {
                _test.True(
                    before.MatchesCurrentState(afterContext),
                    $"AI 候选与决策不得提前改变 AP、日次数或状态：{string.Join(" | ", before.CompareCurrentState(afterContext))}"
                );
            }
            finally
            {
                afterContext?.ClearRuntimeBindings();
                fixture.Runtime._runtime_services.ClearRuntimeBindings();
            }
            if (decision?.command == null)
                return;

            int apBefore = wearer.GetCurrentAp();
            BattleAiDecisionCommitter.Commit(wearer, decision);
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(decision.command);
            _test.True(batch != null, "晨光化身正式 AI 命令应返回事件批。" );
            _test.Eq(wearer.GetCurrentAp(), apBefore - 2, "晨光化身正式执行应消耗 2 AP。" );
            _test.True(
                wearer.GetStatusEffect(AvatarStatusId)?.stacks == 1,
                "晨光化身正式执行应施加生产状态。"
            );
            _test.True(
                BattleTemporaryHitPointService.Read(wearer, 0).Remaining > 0
                    && BattleTemporaryHitPointService.Read(ally, 0).Remaining > 0,
                "晨光化身正式执行应为范围内施法者和友军授予临时生命。"
            );
            _test.True(
                fixture.FindAvatarEntry()?.IsSelectable == false,
                "正式执行后，同一世界日的晨光化身应耗尽。"
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context?.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private static string FormatTurnTrace(BattleAiTurnTraceProjection turnTrace)
    {
        var summaries = new List<string>();
        foreach (AiActionTrace trace in turnTrace?.ActionTraces ?? Array.Empty<AiActionTrace>())
        {
            summaries.Add(
                $" action={trace.ActionId}, evaluations={trace.EvaluationCount}, previews_rejected={trace.PreviewRejectCount}, candidates={trace.CandidateCount}, blocks=[{string.Join(",", trace.BlockReasons.Select(entry => $"{entry.Key}:{entry.Value}"))}], counters=[{string.Join(",", trace.CandidateTraceCounters.Select(entry => $"{entry.Key}:{entry.Value}"))}]"
            );
        }
        return $" state={turnTrace?.StateId ?? ""}, action={turnTrace?.ActionId ?? ""}, command={turnTrace?.Command?.CommandType ?? ""};{string.Join(";", summaries)}";
    }

    private sealed class DawnAiFixture : IDisposable
    {
        private const int WorldStep = 27;
        private readonly PartyState _party = new();
        private readonly CharacterManagementModule _characters = new();
        private bool _disposed;

        internal ContentSnapshot Snapshot { get; } = GameSessionTestFactory.GetProcessSnapshot();
        internal BattleRuntimeModule Runtime { get; } = new();
        internal BattleUnitState Wearer { get; private set; }
        internal BattleState State => Runtime.GetState();

        internal DawnAiFixture()
        {
            _party.SetMemberState(new PartyMemberState
            {
                member_id = "dawn_ai_holder",
                display_name = "Dawn AI Holder",
                progression = new UnitProgress
                {
                    unit_id = "dawn_ai_holder",
                    display_name = "Dawn AI Holder",
                },
                equipment_state = new EquipmentState(),
            });
            _party.active_member_ids.Add("dawn_ai_holder");
            _party.leader_member_id = "dawn_ai_holder";
            _party.main_character_member_id = "dawn_ai_holder";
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
                Snapshot.GearSets
            );
            Runtime.setup(
                _characters,
                Snapshot.Skills,
                item_defs: Snapshot.Items,
                trait_defs: Snapshot.Traits,
                equipment_ability_bindings: Snapshot.EquipmentAbilityBindings
            );
        }

        internal BattleUnitState BuildFullSetWearer()
        {
            PartyMemberState member = _party.GetMemberState("dawn_ai_holder");
            var equipment = new EquipmentState();
            foreach (StringName itemId in Snapshot.GearSets["dawn_paladin_set"].MemberItemIds)
            {
                ItemDefinition item = Snapshot.Items[itemId];
                EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                    itemId,
                    $"dawn_ai:{itemId}"
                );
                instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
                instance.current_durability = 200;
                equipment.SetEquippedEntry(
                    item.EquipmentSlotIds[0],
                    itemId,
                    item.GetEquipmentSlotIdsTyped(),
                    instance
                );
            }
            member.equipment_state = equipment;
            Wearer = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
            Wearer.faction_id = "player";
            Wearer.SetAnchorCoord(new Vector2I(3, 3));
            Wearer.attribute_snapshot.SetValue(AttributeService.HP_MAX, 300);
            Wearer.attribute_snapshot.SetValue("mp_max", 100);
            Wearer.attribute_snapshot.SetValue("stamina_max", 100);
            Wearer.attribute_snapshot.SetValue("willpower", 18);
            Wearer.attribute_snapshot.SetValue("willpower_modifier", 4);
            Wearer.SetCombatResources(150, 100, 100, 0, 4, 4);
            Wearer.control_mode = "ai";
            Wearer.ai_brain_id = BrainId;
            Wearer.ai_state_id = SupportStateId;
            return Wearer;
        }

        internal void Start(
            IReadOnlyList<BattleUnitState> allies,
            IReadOnlyList<BattleUnitState> enemies
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(
                "dawn_paladin_ai_action",
                new Vector2I(10, 10)
            );
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = WorldStep }
                )
            );
            BattleTestFixture.InstallUnits(state, allies, enemies);
            Runtime.SetupStateForTests(state);
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = Wearer.unit_id;
        }

        internal BattleAvailableSkillEntry FindAvatarEntry() =>
            new BattleSkillAvailabilityService(
                Snapshot.Skills,
                Snapshot.EquipmentAbilityBindings,
                Snapshot.Items
            ).BuildView(new BattleSkillAvailabilityQuery
            {
                User = Wearer,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = WorldStep,
                BattleState = State,
            }).SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == AvatarSkillId);

        internal static BattleUnitState BuildUnit(
            string id,
            string faction,
            Vector2I coord,
            int hp,
            int maxHp
        )
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(
                id,
                faction,
                coord,
                currentHp: hp
            );
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
            unit.attribute_snapshot.SetValue("agility", 10);
            unit.attribute_snapshot.SetValue("constitution", 10);
            unit.attribute_snapshot.SetValue("armor_class", 10);
            unit.SetCurrentHp(hp);
            unit.SetEquipmentView(new EquipmentState());
            return unit;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime.GetState());
            _characters.Dispose();
        }
    }
}
