using System;
using System.Collections.Generic;
using Godot;

public partial class run_quest_encounter_success_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _snapshot;

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        TestKindRoundTrip();
        TestValidEncounterSuccessSkipsEnemyReferenceValidation();
        TestMissingEncounterIsRejected();
        TestBindingMustMatchTargetAndSingleCompletion();

        RequestTestExit(_test.Finish("Quest encounter success content regression"));
    }

    private void TestKindRoundTrip()
    {
        _test.Eq(
            QuestContentKinds.ToObjectiveKind("encounter_success"),
            QuestObjectiveKind.EncounterSuccess,
            "encounter_success 应投影为独立 objective kind。"
        );
        _test.Eq(
            QuestContentKinds.ToStringName(QuestObjectiveKind.EncounterSuccess),
            new StringName("encounter_success"),
            "EncounterSuccess 应稳定投影回 JSON kind。"
        );
    }

    private void TestValidEncounterSuccessSkipsEnemyReferenceValidation()
    {
        QuestDefinition quest = BuildQuest(
            new QuestObjectiveDefinition(
                "survive_wolf_wilds",
                "encounter_success",
                "wolf_wilds",
                1,
                "wolf_wilds",
                "狼群遭遇",
                1
            )
        );
        List<string> errors = Validate(quest);
        _test.False(
            errors.Exists(error => error.Contains("missing enemy")),
            $"encounter_success target_id 是 encounter id，不应走 enemy template 校验: {Format(errors)}"
        );
        _test.False(
            errors.Exists(error => error.Contains("encounter_success")),
            $"合法 encounter_success 内容不应触发契约错误: {Format(errors)}"
        );
        _test.False(
            errors.Exists(error => error.Contains("missing battle encounter")),
            $"正式 wolf_wilds encounter 应通过发布引用校验: {Format(errors)}"
        );
    }

    private void TestMissingEncounterIsRejected()
    {
        QuestDefinition quest = BuildQuest(
            new QuestObjectiveDefinition(
                "missing_encounter",
                "encounter_success",
                "missing_encounter_profile",
                1,
                "missing_encounter_profile",
                "缺失遭遇",
                0
            )
        );
        List<string> errors = Validate(quest);
        _test.True(
            errors.Exists(error => error.Contains("missing battle encounter")),
            $"发布校验应拒绝不存在的 encounter profile: {Format(errors)}"
        );
    }

    private void TestBindingMustMatchTargetAndSingleCompletion()
    {
        QuestDefinition mismatched = BuildQuest(
            new QuestObjectiveDefinition(
                "mismatched_binding",
                "encounter_success",
                "different_profile",
                2,
                "wolf_wilds",
                "狼群遭遇",
                1
            )
        );
        List<string> errors = Validate(mismatched);
        _test.True(
            errors.Exists(error => error.Contains("target_id 必须等于")),
            $"encounter_success target_id 必须与 encounter profile_id 一致: {Format(errors)}"
        );
        _test.True(
            errors.Exists(error => error.Contains("target_value 必须为 1")),
            $"encounter_success 必须是单次完成目标: {Format(errors)}"
        );
    }

    private List<string> Validate(QuestDefinition quest) =>
        QuestContentValidator.ValidateTyped(
            new Dictionary<StringName, QuestDefinition> { [quest.QuestId] = quest },
            _snapshot.Items,
            _snapshot.Skills,
            _snapshot.EnemyTemplates,
            Array.Empty<string>(),
            _snapshot.BattleEncounters,
            _snapshot.EncounterRosters
        );

    private static QuestDefinition BuildQuest(QuestObjectiveDefinition objective) =>
        new(
            "encounter_success_test_quest",
            "Encounter Success Test",
            "Encounter success content fixture.",
            "service_contract_board",
            Array.Empty<StringName>(),
            Array.Empty<QuestAcceptRequirementDefinition>(),
            [objective],
            [
                new QuestRewardDefinition(
                    "gold",
                    10,
                    "",
                    0,
                    "",
                    Array.Empty<QuestPendingRewardEntryDefinition>()
                ),
            ],
            false,
            "service_contract_board",
            [new StringName("contract_board")],
            "",
            "",
            "",
            ""
        );

    private static string Format(IReadOnlyList<string> errors) =>
        errors == null || errors.Count == 0 ? "[]" : $"[{string.Join(" | ", errors)}]";
}
