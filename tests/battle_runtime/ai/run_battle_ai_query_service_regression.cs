using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_ai_query_service_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestQueryServiceConsumesTypedSkillIndexAndBuildsActionScore();
            TestQueryServiceReusesImmutableSkillRecordsAcrossDecisionsAndInvalidatesOnRevisionOrDispose();
            TestSharedSkillAvailabilityViewAcrossQueryContextAndConsumers();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Battle AI query service regression"));
    }

    private void TestQueryServiceConsumesTypedSkillIndexAndBuildsActionScore()
    {
        Fixture fixture = BuildFixture();
        bool callbackCalled = false;
        BattleAiScoreInput callbackScoreInput = null;

        var query = new BattleAiQueryService();
        query.Setup(
            fixture.State,
            fixture.GridService,
            fixture.Actor.unit_id,
            fixture.SkillDefinitions,
            (service, actionKind, actionLabel, scoreBucketId, command, preview, metadata) =>
            {
                callbackCalled = service == query;
                callbackScoreInput = new BattleAiScoreInput
                {
                    action_kind = actionKind,
                    action_label = actionLabel,
                    score_bucket_id = scoreBucketId,
                    command = command,
                    preview = preview,
                    runtime_action_metadata =
                        BattleAiScoreRuntimeMetadata.FromMetadata(metadata),
                };
                return callbackScoreInput;
            },
            null,
            unitId => unitId == fixture.Actor.unit_id
        );

        _test.Eq(query.GetActorId(), fixture.Actor.unit_id, "actor id 应从 Setup 规范化保存。");
        _test.Eq(
            query.GetActorSnapshot()?.unit_id ?? new StringName(""),
            fixture.Actor.unit_id,
            "actor snapshot 应从 battle state 构建。"
        );
        _test.Eq(
            query.GetLivingUnitSnapshotsTyped("enemy").Count,
            1,
            "enemy living snapshots 应基于 actor faction 解析。"
        );
        _test.True(
            query.IsUnitMovementBlocked(fixture.Actor.unit_id),
            "movement blocked callback 应通过 typed StringName 调用。"
        );
        _test.Eq(
            query.DistanceFromAnchorToTarget(
                fixture.Actor.GetAnchorCoord(),
                fixture.Actor.GetFootprintSize(),
                fixture.Target.unit_id
            ),
            2,
            "distance query 应通过 typed snapshot/grid 服务计算。"
        );

        _test.True(
            query.TryGetSkillRecordTyped(fixture.Skill.SkillId, out BattleAiQueryService.SkillRecord record),
            "QueryService 应从 typed skill-def index 生成 SkillRecord。"
        );
        _test.Eq(record.skill_id, fixture.Skill.SkillId, "SkillRecord.skill_id 应来自 typed SkillDefinition。");
        _test.Eq(record.range_value, 5, "SkillRecord.range_value 应读取有效技能范围。");
        _test.Eq(record.ai_tags.Count, 1, "SkillRecord.ai_tags 应使用 typed List<StringName>。");
        _test.Eq(record.ai_tags[0], new StringName("setup"), "SkillRecord.ai_tags 应保留技能 tag。");

        BattleCommand command = new()
        {
            command_type = BattleTypedNames.ToStringName(BattleCommandKind.Move),
            unit_id = fixture.Actor.unit_id,
            target_coord = new Vector2I(2, 1),
        };
        BattleAiScoreInput scoreInput = query.BuildActionScoreInput(
            "move",
            "query move",
            "positioning",
            command,
            new BattlePreview { move_cost = 1 },
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["runtime_action_metadata"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["generated"] = true,
                },
            }
        );

        _test.True(callbackCalled, "BuildActionScoreInput 应调用 typed C# callback。");
        _test.Eq(scoreInput, callbackScoreInput, "BuildActionScoreInput 应返回 callback score input。");
        _test.Eq(scoreInput?.action_kind ?? new StringName(""), new StringName("move"), "score action_kind 应透传。");
        _test.Eq(scoreInput?.action_label ?? "", "query move", "score action_label 应透传。");
        query.DisposeRuntime();
    }

    private void TestQueryServiceReusesImmutableSkillRecordsAcrossDecisionsAndInvalidatesOnRevisionOrDispose()
    {
        Fixture fixture = BuildFixture();
        var catalog = new MutableRevisionSkillCatalog(fixture.SkillDefinitions, revision: 1);
        var query = new BattleAiQueryService();

        query.Setup(
            fixture.State,
            fixture.GridService,
            fixture.Actor.unit_id,
            fixture.SkillDefinitions,
            null,
            null,
            null,
            catalog
        );
        _test.True(
            query.TryGetSkillRecordTyped(fixture.Skill.SkillId, out BattleAiQueryService.SkillRecord firstRecord),
            "首次决策应从不可变目录提取 SkillRecord。"
        );
        _test.Eq(query.SkillRecordExtractCount, 1, "首次提取应只构造 1 次 SkillRecord。");
        _test.Eq(
            query.AvailabilityViewBuildCount,
            1,
            "Setup 与 ExtractSkillRecord/GetUnitSkillLevel 应在同一次决策内共享同一份 AvailabilityView。"
        );

        query.ClearRuntimeBindings();
        _test.True(
            !query.HasRuntimeBindings,
            "每决策 ClearRuntimeBindings 必须清空 BattleState/snapshot/availability 等可变运行时引用。"
        );
        _test.True(
            query.GetActorSnapshot() == null,
            "ClearRuntimeBindings 后不得残留 actor snapshot。"
        );
        _test.True(
            query.HasCatalogBindings && query.CachedSkillRecordBucketCount == 1,
            "每决策 ClearRuntimeBindings 不得清空 L0 不可变目录引用与派生 SkillRecord 缓存。"
        );

        query.Setup(
            fixture.State,
            fixture.GridService,
            fixture.Actor.unit_id,
            fixture.SkillDefinitions,
            null,
            null,
            null,
            catalog
        );
        _test.True(
            query.TryGetSkillRecordTyped(fixture.Skill.SkillId, out BattleAiQueryService.SkillRecord secondRecord),
            "同目录/同 revision 重复决策应命中 SkillRecord 缓存。"
        );
        _test.True(
            ReferenceEquals(firstRecord, secondRecord),
            "同目录/同 revision 重复决策应直接复用已缓存 SkillRecord 实例。"
        );
        _test.Eq(
            query.SkillRecordExtractCount,
            1,
            "同目录/同 revision 重复决策不应重复提取 SkillRecord。"
        );

        catalog.BumpRevision();
        query.Setup(
            fixture.State,
            fixture.GridService,
            fixture.Actor.unit_id,
            fixture.SkillDefinitions,
            null,
            null,
            null,
            catalog
        );
        _test.True(
            query.TryGetSkillRecordTyped(fixture.Skill.SkillId, out BattleAiQueryService.SkillRecord thirdRecord),
            "catalog revision 变更后应重新提取 SkillRecord。"
        );
        _test.True(
            !ReferenceEquals(firstRecord, thirdRecord),
            "catalog revision 变更必须立即失效旧 SkillRecord 缓存。"
        );
        _test.Eq(query.SkillRecordExtractCount, 2, "revision 变更后提取次数应递增为 2。");

        var replacementDefinitions = new Dictionary<StringName, SkillDefinition>
        {
            [fixture.Skill.SkillId] = fixture.Skill,
        };
        query.Setup(
            fixture.State,
            fixture.GridService,
            fixture.Actor.unit_id,
            replacementDefinitions,
            null,
            null,
            null,
            catalog
        );
        _test.True(
            query.TryGetSkillRecordTyped(fixture.Skill.SkillId, out BattleAiQueryService.SkillRecord fourthRecord),
            "skillDefinitions 源引用切换后应重新提取 SkillRecord。"
        );
        _test.True(
            !ReferenceEquals(thirdRecord, fourthRecord),
            "skillDefinitions 源引用切换必须立即失效旧缓存。"
        );
        _test.Eq(query.SkillRecordExtractCount, 3, "源引用切换后提取次数应递增为 3。");

        query.DisposeRuntime();
        _test.True(!query.HasRuntimeBindings, "DisposeRuntime 后运行时绑定必须清空。");
        _test.True(!query.HasCatalogBindings, "DisposeRuntime 后 L0 目录缓存必须彻底清空。");
        _test.Eq(
            query.CachedSkillRecordBucketCount,
            0,
            "DisposeRuntime 后 SkillRecord 缓存桶必须清空。"
        );
    }

    private void TestSharedSkillAvailabilityViewAcrossQueryContextAndConsumers()
    {
        Fixture fixture = BuildFixture();
        var catalog = new MutableRevisionSkillCatalog(fixture.SkillDefinitions, revision: 1);
        var query = new BattleAiQueryService();
        var context = new BattleAiContext();
        var adapter = new BattleAiScoreContextAdapter();
        using var scoreService = new BattleAiScoreService();
        var helper = new BattleAiTypedActionHelper();

        try
        {
            context.ResetForDecision(
                fixture.State,
                fixture.Actor,
                fixture.GridService,
                null,
                fixture.SkillDefinitions,
                traceEnabled: false,
                skillCatalog: catalog
            );
            query.Setup(
                fixture.State,
                fixture.GridService,
                fixture.Actor.unit_id,
                fixture.SkillDefinitions,
                null,
                null,
                null,
                catalog
            );
            context.ai_query_service = query;

            _test.Eq(
                query.AvailabilityViewBuildCount,
                1,
                "QueryService.Setup 应仅为当前激活单位构建 1 份 AvailabilityView。"
            );

            BattleSkillAvailabilityView planningView = context.GetActorSkillAvailabilityView(
                BattleSkillAvailabilityConsumer.AiPlanning
            );
            BattleSkillAvailabilityView scoringView = ((IBattleAiScoreContext)context).GetSkillAvailabilityView(
                new BattleSkillAvailabilityQuery
                {
                    User = fixture.Actor,
                    Consumer = BattleSkillAvailabilityConsumer.AiScoring,
                    IncludeKnownSkills = true,
                    IncludeEquipmentSkills = true,
                    IncludeScopedAutoCast = false,
                    WorldStep = fixture.State.GetEnvironmentSnapshot()?.WorldStep ?? -1,
                    BattleState = fixture.State,
                }
            );
            _test.True(
                ReferenceEquals(planningView, scoringView),
                "同一次决策内 AiPlanning 与 AiScoring 应共享同一份只读 AvailabilityView。"
            );
            _test.Eq(
                context.AvailabilityViewBuildCount,
                0,
                "绑定同一目录的 QueryService 后，BattleAiContext 应直接复用 QueryService 已构建的视图。"
            );

            List<BattleAvailableSkillEntry> helperEntries = helper.ResolveAvailableSkillEntries(
                context,
                null
            );
            _test.Eq(helperEntries.Count, 1, "TypedActionHelper 应返回一致的可用技能入口。");
            _test.Eq(
                helperEntries[0].EntryRef.SkillId,
                fixture.Skill.SkillId,
                "TypedActionHelper 应保留目标技能 ID。"
            );
            _test.Eq(
                context.AvailabilityViewBuildCount,
                0,
                "TypedActionHelper 消费共享 AvailabilityView 不应触发重复构建。"
            );

            StringName knownEntryId = BattleSkillEntryIds.KnownSkill(fixture.Skill.SkillId);
            var selectedContext = new BattleAiSelectedSkillScoreContext(context, knownEntryId);
            _test.Eq(
                selectedContext.SkillId,
                fixture.Skill.SkillId,
                "SelectedSkillScoreContext 应通过共享视图解析技能 ID。"
            );
            _test.Eq(
                selectedContext.SkillLevel ?? -1,
                1,
                "SelectedSkillScoreContext 应解析当前技能等级。"
            );
            _test.Eq(
                context.AvailabilityViewBuildCount,
                0,
                "SelectedSkillScoreContext 构造不应触发重复 AvailabilityView 构建。"
            );

            BattleUnitState detachedActor = fixture.Actor.DuplicateForPreview();
            detachedActor.SetKnownSkillLevelTyped(fixture.Skill.SkillId, 4);
            BattleSkillAvailabilityView detachedView = ((IBattleAiScoreContext)context).GetSkillAvailabilityView(
                new BattleSkillAvailabilityQuery
                {
                    User = detachedActor,
                    Consumer = BattleSkillAvailabilityConsumer.AiScoring,
                    IncludeKnownSkills = true,
                    IncludeEquipmentSkills = true,
                    IncludeScopedAutoCast = false,
                    WorldStep = fixture.State.GetEnvironmentSnapshot()?.WorldStep ?? -1,
                    BattleState = fixture.State,
                }
            );
            _test.True(
                !ReferenceEquals(detachedView, planningView),
                "detached 单位实例不得误命中原活体单位的 AvailabilityView 缓存。"
            );
            _test.True(
                detachedView.TryResolveSkillEntry(knownEntryId, out BattleAvailableSkillEntry detachedEntry)
                    && detachedEntry.SkillLevel == 4,
                "detached 单位视图应保留其独立修改后的技能等级。"
            );
            _test.True(
                planningView.TryResolveSkillEntry(knownEntryId, out BattleAvailableSkillEntry liveEntry)
                    && liveEntry.SkillLevel == 1,
                "原活体单位视图应不受 detached 查询影响。"
            );

            adapter.Setup(
                scoreService,
                fixture.State,
                fixture.Actor,
                fixture.GridService,
                catalog,
                fixture.SkillDefinitions
            );
            var adapterQueryPlanning = new BattleSkillAvailabilityQuery
            {
                User = fixture.Actor,
                Consumer = BattleSkillAvailabilityConsumer.AiPlanning,
                IncludeKnownSkills = true,
                IncludeEquipmentSkills = true,
                IncludeScopedAutoCast = false,
                WorldStep = fixture.State.GetEnvironmentSnapshot()?.WorldStep ?? -1,
                BattleState = fixture.State,
            };
            var adapterQueryScoring = new BattleSkillAvailabilityQuery
            {
                User = fixture.Actor,
                Consumer = BattleSkillAvailabilityConsumer.AiScoring,
                IncludeKnownSkills = true,
                IncludeEquipmentSkills = true,
                IncludeScopedAutoCast = false,
                WorldStep = fixture.State.GetEnvironmentSnapshot()?.WorldStep ?? -1,
                BattleState = fixture.State,
            };
            BattleSkillAvailabilityView adapterView1 = ((IBattleAiScoreContext)adapter).GetSkillAvailabilityView(
                adapterQueryPlanning
            );
            BattleSkillAvailabilityView adapterView2 = ((IBattleAiScoreContext)adapter).GetSkillAvailabilityView(
                adapterQueryScoring
            );
            _test.True(
                ReferenceEquals(adapterView1, adapterView2),
                "BattleAiScoreContextAdapter 应在单次决策内共享 AvailabilityView。"
            );
            _test.Eq(
                adapter.AvailabilityViewBuildCount,
                1,
                "BattleAiScoreContextAdapter 重复查询应仅构建 1 次视图。"
            );
            adapter.ClearRuntimeBindings();
            _test.Eq(
                adapter.CachedAvailabilityViewCount,
                0,
                "BattleAiScoreContextAdapter.ClearRuntimeBindings 必须清空 AvailabilityView 缓存。"
            );

            context.ClearRuntimeBindings();
            query.ClearRuntimeBindings();
            _test.Eq(
                context.CachedAvailabilityViewCount,
                0,
                "BattleAiContext.ClearRuntimeBindings 必须清空 AvailabilityView 缓存。"
            );
            _test.True(!context.HasRuntimeBindings, "ClearRuntimeBindings 后 context 不得残留运行时绑定。");

            fixture.Actor.SetKnownSkillLevelTyped(fixture.Skill.SkillId, 3);
            context.ResetForDecision(
                fixture.State,
                fixture.Actor,
                fixture.GridService,
                null,
                fixture.SkillDefinitions,
                traceEnabled: false,
                skillCatalog: catalog
            );
            BattleSkillAvailabilityView nextDecisionView = context.GetActorSkillAvailabilityView(
                BattleSkillAvailabilityConsumer.AiPlanning
            );
            _test.True(
                !ReferenceEquals(nextDecisionView, planningView),
                "新决策不得跨决策复用上一次决策的 AvailabilityView。"
            );
            _test.True(
                nextDecisionView.TryResolveSkillEntry(knownEntryId, out BattleAvailableSkillEntry updatedEntry)
                    && updatedEntry.SkillLevel == 3,
                "新决策的 AvailabilityView 必须反映更新后的技能等级。"
            );
        }
        finally
        {
            adapter.ClearRuntimeBindings();
            context.DisposeRuntime();
            query.DisposeRuntime();
        }
    }

    private Fixture BuildFixture()
    {
        BattleState state = BuildFlatState(new Vector2I(5, 3));
        var gridService = new BattleGridService();
        BattleUnitState actor = BuildUnit("query_actor", "AI", "enemy", new Vector2I(1, 1));
        BattleUnitState target = BuildUnit("query_target", "Target", "player", new Vector2I(3, 1));
        AddUnitToState(gridService, state, actor, isEnemy: true);
        AddUnitToState(gridService, state, target, isEnemy: false);

        SkillDefinition skill = BuildSkill();
        var skillDefinitions = new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill };

        return new Fixture
        {
            State = state,
            GridService = gridService,
            Actor = actor,
            Target = target,
            Skill = skill,
            SkillDefinitions = skillDefinitions,
        };
    }

    private static BattleState BuildFlatState(Vector2I mapSize)
    {
        var state = new BattleState
        {
            battle_id = "ai_query_service_regression",
            phase = "unit_acting",
            map_size = mapSize,
            timeline = new BattleTimelineState(),
        };
        for (int y = 0; y < mapSize.Y; y++)
        {
            for (int x = 0; x < mapSize.X; x++)
            {
                var cell = new BattleCellState
                {
                    coord = new Vector2I(x, y),
                    base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.Land),
                    base_height = 4,
                    height_offset = 0,
                };
                cell.RecalculateRuntimeValues();
                state.SetCell(cell.coord, cell);
            }
        }
        state.RebuildCellColumns();
        return state;
    }

    private static BattleUnitState BuildUnit(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = displayName,
            faction_id = factionId,
        }.WithCombatResourcesForTest(
            hp: 20,
            mp: 20,
            stamina: 10,
            ap: 2,
            movePoints: 2,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        unit.attribute_snapshot.SetValue("hp_max", 20);
        unit.attribute_snapshot.SetValue("mp_max", 20);
        unit.attribute_snapshot.SetValue("stamina_max", 10);
        unit.attribute_snapshot.SetValue("action_points", 2);
        unit.AddKnownActiveSkill("query_skill");
        unit.SetKnownSkillLevelTyped("query_skill", 1);
        return unit;
    }

    private void AddUnitToState(
        BattleGridService gridService,
        BattleState state,
        BattleUnitState unit,
        bool isEnemy
    )
    {
        state.SetUnit(unit);
        if (isEnemy)
        {
            state.enemy_unit_ids.Add(unit.unit_id);
        }
        else
        {
            state.ally_unit_ids.Add(unit.unit_id);
        }
        _test.True(gridService.PlaceUnit(state, unit, unit.GetAnchorCoord(), true), $"测试单位 {unit.unit_id} 应能放入测试战场。");
    }

    private static SkillDefinition BuildSkill() =>
        TestSkillDefinitionProjection.BuildSkill(
            "query_skill",
            "Query Skill",
            TestSkillDefinitionProjection.BuildCombatProfile(
                "query_skill",
                targetMode: "ground",
                targetTeamFilter: "enemy",
                rangeValue: 5,
                areaPattern: "diamond",
                areaValue: 1,
                aiTags: new[] { new StringName("setup") },
                targetSelectionMode: BattleTypedNames.ToStringName(
                    BattleTargetSelectionMode.SingleUnit
                )
            )
        );

    private sealed class Fixture
    {
        public BattleState State;
        public BattleGridService GridService;
        public BattleUnitState Actor;
        public BattleUnitState Target;
        public SkillDefinition Skill;
        public Dictionary<StringName, SkillDefinition> SkillDefinitions;
    }

    private sealed class MutableRevisionSkillCatalog : ISkillCatalog
    {
        private readonly IReadOnlyDictionary<StringName, SkillDefinition> _skills;
        private long _revision;

        internal MutableRevisionSkillCatalog(
            IReadOnlyDictionary<StringName, SkillDefinition> skills,
            long revision
        )
        {
            _skills = skills ?? new Dictionary<StringName, SkillDefinition>();
            _revision = revision;
        }

        internal void BumpRevision() => _revision++;

        public long GetRevision() => _revision;

        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionsTyped() => _skills;

        public bool HasSkill(StringName skillId) =>
            skillId != "" && _skills.ContainsKey(skillId);

        public bool TryGetSkillDefinition(StringName skillId, out SkillDefinition skillDefinition)
        {
            skillDefinition = null;
            return skillId != "" && _skills.TryGetValue(skillId, out skillDefinition);
        }

        public SkillEffectiveCombatDefinition GetEffectiveCombatDefinition(
            StringName skillId,
            int skillLevel
        ) =>
            TryGetSkillDefinition(skillId, out SkillDefinition skill)
                ? SkillEffectiveCombatDefinition.BuildUncached(skill, skillLevel)
                : SkillEffectiveCombatDefinition.BuildMissing(skillLevel);

        public CombatSkillResourceCosts GetEffectiveResourceCostValues(
            StringName skillId,
            int skillLevel
        ) => GetEffectiveCombatDefinition(skillId, skillLevel).GetResourceCostsForTargetSlots(1);

        public int GetEffectiveAttackRollBonus(StringName skillId, int skillLevel) =>
            GetEffectiveCombatDefinition(skillId, skillLevel).AttackRollBonus;

        public StringName GetEffectiveAreaPattern(StringName skillId, int skillLevel) =>
            GetEffectiveCombatDefinition(skillId, skillLevel).AreaPattern;

        public int GetEffectiveAreaValue(StringName skillId, int skillLevel) =>
            GetEffectiveCombatDefinition(skillId, skillLevel).AreaValue;

        public int GetEffectiveRangeValue(StringName skillId, int skillLevel) =>
            GetEffectiveCombatDefinition(skillId, skillLevel).RangeValue;

        public int GetEffectiveMaxTargetCount(StringName skillId, int skillLevel) =>
            GetEffectiveCombatDefinition(skillId, skillLevel).MaxTargetCount;

        public IReadOnlyList<CombatCastVariantDefinition> GetUnlockedCastVariantDefinitions(
            StringName skillId,
            int skillLevel
        ) => GetEffectiveCombatDefinition(skillId, skillLevel).UnlockedCastVariants;
    }
}
