using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_objective_click_priority_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName RescueActorId = "priority_rescue_target";
    private static readonly StringName SkillId = "priority_fixture_heal";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestDefaultSkillDoesNotStealRescueClick();
            TestExplicitSkillSelectionKeepsPriority();
        }
        catch (Exception exception)
        {
            _test.Fail(
                $"Unhandled battle objective click priority regression exception: {exception}"
            );
        }

        RequestTestExit(_test.Finish("Battle objective click priority regression"));
    }

    private void TestDefaultSkillDoesNotStealRescueClick()
    {
        using Fixture fixture = CreateFixture("objective_click_defaults_to_interact");
        int hpBefore = fixture.Target.GetCurrentHp();

        BattleRefreshMode refresh = fixture.Selection.AttemptBattleMoveTo(
            fixture.Target.GetAnchorCoord()
        );

        _test.Eq(refresh, BattleRefreshMode.Full, "救援交互应按真实命令路径触发完整刷新。");
        _test.Eq(fixture.Port.IssueCount, 1, "单次目标点击只能发出一条命令。");
        _test.Eq(
            fixture.Port.LastIssuedCommandKind,
            BattleCommandKind.Interact,
            "未显式选择技能时，相邻救援目标点击应优先发出交互命令。"
        );
        _test.Eq(
            fixture.Port.LastIssuedSkillId,
            new StringName(""),
            "救援交互不得消耗角色当前可用的默认技能。"
        );
        _test.Eq(
            fixture.Target.GetCurrentHp(),
            hpBefore,
            "救援点击不得误施放默认治疗技能。"
        );
        _test.True(
            fixture.State.ObjectiveRuntimeState
                is BattleRescueObjectiveRuntimeState rescueObjective
                && rescueObjective.TargetSecured,
            "真实交互命令应在同一点击中把救援目标标记为 secured。"
        );
    }

    private void TestExplicitSkillSelectionKeepsPriority()
    {
        using Fixture fixture = CreateFixture("explicit_skill_keeps_priority");
        int hpBefore = fixture.Target.GetCurrentHp();

        BattleSelectionCommandResult selectionResult =
            fixture.Selection.SelectBattleSkillSlotTyped(0);
        _test.True(selectionResult.Ok, "夹具技能应能通过正式技能栏选择入口被显式选中。");

        BattleRefreshMode refresh = fixture.Selection.AttemptBattleMoveTo(
            fixture.Target.GetAnchorCoord()
        );

        _test.Eq(refresh, BattleRefreshMode.Full, "显式技能命令应按真实命令路径触发完整刷新。");
        _test.Eq(fixture.Port.IssueCount, 1, "显式技能目标点击只能发出一条命令。");
        _test.Eq(
            fixture.Port.LastIssuedCommandKind,
            BattleCommandKind.Skill,
            "显式选择技能后，同一救援目标点击仍应发出技能命令。"
        );
        _test.Eq(
            fixture.Port.LastIssuedSkillId,
            SkillId,
            "显式技能点击应执行玩家选择的技能。"
        );
        _test.True(
            fixture.Target.GetCurrentHp() > hpBefore,
            "显式选择的治疗技能应通过真实 runtime 生效。"
        );
        _test.True(
            fixture.State.ObjectiveRuntimeState
                is BattleRescueObjectiveRuntimeState rescueObjective
                && !rescueObjective.TargetSecured,
            "施放显式技能不得同时完成救援交互。"
        );
    }

    private static Fixture CreateFixture(StringName battleId)
    {
        BattleUnitState actor = BattleTestFixture.BuildUnit(
            $"{battleId}_actor",
            "player",
            new Vector2I(1, 1),
            currentAp: 2,
            currentHp: 20
        );
        actor.source_member_id = $"{battleId}_member";
        actor.ControlModeKind = BattleUnitControlMode.Manual;
        actor.AddKnownActiveSkill(SkillId);
        actor.SetKnownSkillLevelTyped(SkillId, 1);

        BattleUnitState target = BattleTestFixture.BuildUnit(
            $"{battleId}_target",
            "player",
            new Vector2I(2, 1),
            currentHp: 20
        );
        target.source_member_id = "";
        target.encounter_actor_id = RescueActorId;
        target.ControlModeKind = BattleUnitControlMode.Ai;
        target.SetCurrentHp(10);

        BattleUnitState enemy = BattleTestFixture.BuildUnit(
            $"{battleId}_enemy",
            "enemy",
            new Vector2I(5, 1),
            currentHp: 20
        );

        SkillDefinition skill = BuildCompetingSkill();
        var catalog = new SingleSkillCatalog(skill);
        var definitions = new Dictionary<StringName, SkillDefinition>
        {
            [SkillId] = skill,
        };
        BattleTestFixture battle = BattleTestFixture.CreateFlatBattle(
            battleId,
            new Vector2I(6, 3),
            new[] { actor, target },
            new[] { enemy }
        );
        battle.Runtime.setup(
            skill_definitions: definitions,
            skill_catalog: catalog
        );
        battle.Runtime.SetupStateForTests(battle.State);
        battle.State.active_unit_id = actor.unit_id;
        if (
            !battle.Runtime.InitializeBattleObjective(
                new BattleRescueObjectiveDefinition(RescueActorId)
            )
        )
        {
            battle.Dispose();
            throw new InvalidOperationException("Failed to initialize rescue objective fixture.");
        }

        return new Fixture(battle, actor, target, catalog);
    }

    private static SkillDefinition BuildCompetingSkill() =>
        TestSkillDefinitionProjection.BuildSkill(
            SkillId,
            "Priority Fixture Heal",
            TestSkillDefinitionProjection.BuildCombatProfile(
                SkillId,
                effects: new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "heal",
                        effectTargetTeamFilter: "ally",
                        power: 8
                    ),
                },
                targetTeamFilter: "ally",
                rangeValue: 1,
                apCost: 1
            )
        );

    private sealed class Fixture : IDisposable
    {
        private readonly BattleTestFixture _battle;

        internal Fixture(
            BattleTestFixture battle,
            BattleUnitState actor,
            BattleUnitState target,
            ISkillCatalog catalog
        )
        {
            _battle = battle;
            Actor = actor;
            Target = target;
            Port = new TestBattleSelectionPort(battle, actor, catalog);
            Selection = new GameRuntimeBattleSelection();
            Selection.Setup(Port);
        }

        internal BattleState State => _battle.State;
        internal BattleUnitState Actor { get; }
        internal BattleUnitState Target { get; }
        internal TestBattleSelectionPort Port { get; }
        internal GameRuntimeBattleSelection Selection { get; }

        public void Dispose()
        {
            Selection.Dispose();
            _battle.Dispose();
        }
    }

    private sealed class SingleSkillCatalog : ISkillCatalog
    {
        private readonly IReadOnlyDictionary<StringName, SkillDefinition> _definitions;

        internal SingleSkillCatalog(SkillDefinition skillDefinition)
        {
            _definitions = new Dictionary<StringName, SkillDefinition>
            {
                [skillDefinition.SkillId] = skillDefinition,
            };
        }

        public long GetRevision() => 1;

        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionsTyped() =>
            _definitions;

        public bool HasSkill(StringName skillId) => _definitions.ContainsKey(skillId);

        public bool TryGetSkillDefinition(
            StringName skillId,
            out SkillDefinition skillDefinition
        ) => _definitions.TryGetValue(skillId, out skillDefinition);

        public SkillEffectiveCombatDefinition GetEffectiveCombatDefinition(
            StringName skillId,
            int skillLevel
        ) =>
            TryGetSkillDefinition(skillId, out SkillDefinition skillDefinition)
                ? SkillEffectiveCombatDefinition.BuildUncached(skillDefinition, skillLevel)
                : SkillEffectiveCombatDefinition.BuildMissing(skillLevel);

        public CombatSkillResourceCosts GetEffectiveResourceCostValues(
            StringName skillId,
            int skillLevel
        ) => GetEffectiveCombatDefinition(skillId, skillLevel).ResourceCosts;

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

    private sealed class TestBattleSelectionPort : IGameRuntimeBattleSelectionPort
    {
        private static readonly IReadOnlyDictionary<
            StringName,
            EquipmentAbilityBindingDefinition
        > EmptyBindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>();
        private readonly BattleTestFixture _fixture;
        private readonly BattleUnitState _actor;
        private readonly ISkillCatalog _skillCatalog;
        private readonly List<Vector2I> _targetCoords = new();
        private readonly List<StringName> _targetUnitIds = new();
        private StringName _selectedSkillId = "";
        private StringName _selectedSkillEntryId = "";
        private StringName _selectedSkillVariantId = "";
        private int _selectedWindupTier = 1;
        private GameRuntimeBattleSelectionStage _selectionStage =
            GameRuntimeBattleSelectionStage.Target;
        private StringName _lastManualUnitId = "";
        private Vector2I _selectedCoord = new(-1, -1);

        internal TestBattleSelectionPort(
            BattleTestFixture fixture,
            BattleUnitState actor,
            ISkillCatalog skillCatalog
        )
        {
            _fixture = fixture;
            _actor = actor;
            _skillCatalog = skillCatalog;
        }

        internal int IssueCount { get; private set; }
        internal BattleCommandKind LastIssuedCommandKind { get; private set; } =
            BattleCommandKind.Unknown;
        internal StringName LastIssuedSkillId { get; private set; } = "";

        public Vector2I GetBattleSelectedCoord() => _selectedCoord;

        public BattleUnitState GetManualBattleUnit() => _actor;

        public BattleUnitState GetRuntimeBattleActiveUnit() => _actor;

        public BattleUnitState GetRuntimeBattleUnitAtCoord(Vector2I coord)
        {
            foreach (BattleUnitState unit in _fixture.State.GetUnitsTyped())
            {
                if (unit?.OccupiesCoord(coord) == true)
                    return unit;
            }
            return null;
        }

        public BattleUnitState GetRuntimeBattleUnitById(StringName unitId) =>
            _fixture.State.GetUnit(unitId);

        public BattleState GetBattleState() => _fixture.State;

        public BattleGridService GetBattleGridService() =>
            _fixture.Runtime.GetGridService();

        public ISkillCatalog GetSkillCatalog() => _skillCatalog;

        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() => EmptyBindings;
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            new Dictionary<StringName, ItemDefinition>();

        public BattleEquipmentSpellOptionSnapshot QueryEquipmentSpellOption(
            BattleUnitState unit,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects
        ) => BattleEquipmentSpellOptionSnapshot.None;

        public StringName GetSelectedEquipmentSpellModifierId() => "";

        public void SetSelectedEquipmentSpellModifierId(StringName modifierId) { }

        public IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
            QueryEquipmentRangedAugmentOptions(
                BattleUnitState unit,
                SkillDefinition skill,
                IReadOnlyList<CombatEffectDefinition> effects,
                BattleUnitState anchor
            ) => Array.Empty<BattleEquipmentRangedAugmentOptionSnapshot>();

        public bool CanSelectEquipmentRangedScatterAdditionalTarget(
            BattleUnitState source,
            BattleUnitState anchor,
            BattleUnitState candidate,
            IReadOnlyCollection<StringName> selectedIds,
            int radius
        ) => false;

        public StringName GetSelectedEquipmentRangedAugmentModifierId() => "";
        public void SetSelectedEquipmentRangedAugmentModifierId(StringName modifierId) { }
        public BattleEquipmentRangedAugmentMode GetSelectedEquipmentRangedAugmentMode() =>
            BattleEquipmentRangedAugmentMode.None;
        public void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode mode) { }
        public StringName GetSelectedEquipmentRangedAugmentAnchorUnitId() => "";
        public void SetSelectedEquipmentRangedAugmentAnchorUnitId(StringName unitId) { }
        public IReadOnlyList<StringName> GetSelectedEquipmentRangedAugmentTargetUnitIds() =>
            Array.Empty<StringName>();
        public void SetSelectedEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> targetUnitIds) { }
        public Vector2I GetQueuedSourceRetreatDirection() => Vector2I.Zero;
        public void SetQueuedSourceRetreatDirection(Vector2I direction) { }
        public Vector2I GetQueuedForcedMoveDestinationCoord() => new(-1, -1);
        public void SetQueuedForcedMoveDestinationCoord(Vector2I coord) { }

        public int GetBattleWorldStep() => 0;

        public BattlePreview PreviewBattleCommand(BattleCommand command) =>
            _fixture.Runtime.PreviewCommand(command);

        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => "";

        public BattleRefreshMode IssueBattleCommand(BattleCommand command)
        {
            IssueCount++;
            LastIssuedCommandKind = command?.CommandKind ?? BattleCommandKind.Unknown;
            LastIssuedSkillId = command?.skill_id ?? new StringName("");
            using BattleEventBatch batch = _fixture.Runtime.IssueCommand(command);
            return BattleRefreshMode.Full;
        }

        public void RefreshBattleSelectionState() { }

        public void UpdateStatus(string message) { }

        public string FormatCoord(Vector2I coord) => coord.ToString();

        public bool IsBattleActive() =>
            _fixture.State.phase != BattleTypedNames.ToStringName(BattlePhaseKind.BattleEnded);

        public StringName GetSelectedSkillId() => _selectedSkillId;

        public StringName GetSelectedSkillEntryId() => _selectedSkillEntryId;

        public void SetSelectedSkillEntryId(StringName skillEntryId) =>
            _selectedSkillEntryId = skillEntryId;

        public void SetSelectedSkillId(StringName skillId) =>
            _selectedSkillId = skillId;

        public StringName GetSelectedSkillVariantId() => _selectedSkillVariantId;

        public void SetSelectedSkillVariantId(StringName variantId) =>
            _selectedSkillVariantId = variantId;

        public int GetSelectedWindupTier() => _selectedWindupTier;

        public void SetSelectedWindupTier(int tier) =>
            _selectedWindupTier = Math.Max(tier, 1);

        public GameRuntimeBattleSelectionStage GetSelectionStage() => _selectionStage;

        public void SetSelectionStage(GameRuntimeBattleSelectionStage stage) =>
            _selectionStage = stage;

        public StringName GetLastManualUnitId() => _lastManualUnitId;

        public void SetLastManualUnitId(StringName unitId) =>
            _lastManualUnitId = unitId;

        public IReadOnlyList<Vector2I> GetTargetCoords() => _targetCoords;

        public void SetTargetCoords(IEnumerable<Vector2I> targetCoords)
        {
            _targetCoords.Clear();
            _targetCoords.AddRange(targetCoords ?? Array.Empty<Vector2I>());
        }

        public IReadOnlyList<StringName> GetTargetUnitIds() => _targetUnitIds;

        public void SetTargetUnitIds(IEnumerable<StringName> targetUnitIds)
        {
            _targetUnitIds.Clear();
            _targetUnitIds.AddRange(targetUnitIds ?? Array.Empty<StringName>());
        }

        public void SetBattleSelectedCoord(Vector2I coord) => _selectedCoord = coord;
    }
}
