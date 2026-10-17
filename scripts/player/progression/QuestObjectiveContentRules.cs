using System;
using System.Collections.Generic;

internal enum QuestObjectiveKind
{
    Unknown = 0,
    SubmitItem,
    DefeatEnemy,
    DefeatEnemyInSingleBattle,
    EncounterSuccess,
    SettlementAction,
}

// Owns what each objective kind means. JSON import, definition projection, content validation
// and progress matching keep their own shape checks and diagnostics, but read these traits
// instead of re-listing kinds. Godot-free so the offline content CLI links the same table.
internal static class QuestObjectiveContentRules
{
    // An encounter-anchored objective completes once, when its bound encounter succeeds.
    internal const int EncounterAnchorTargetValue = 1;

    private readonly record struct ObjectiveKindTraits(
        string Token,
        bool RequiresTargetId,
        bool TargetsEnemyTemplate,
        bool SupportsEncounterBinding,
        bool RequiresEncounterAnchor,
        bool RequiresSingleBattleCompletion,
        QuestObjectiveKind ProgressEventKind
    );

    internal static IReadOnlyList<QuestObjectiveKind> SupportedKinds { get; } =
        Array.AsReadOnly(
            new[]
            {
                QuestObjectiveKind.SubmitItem,
                QuestObjectiveKind.DefeatEnemy,
                QuestObjectiveKind.DefeatEnemyInSingleBattle,
                QuestObjectiveKind.EncounterSuccess,
                QuestObjectiveKind.SettlementAction,
            }
        );

    private static ObjectiveKindTraits Traits(QuestObjectiveKind kind) => kind switch
    {
        QuestObjectiveKind.SubmitItem => new(
            "submit_item",
            RequiresTargetId: true,
            TargetsEnemyTemplate: false,
            SupportsEncounterBinding: false,
            RequiresEncounterAnchor: false,
            RequiresSingleBattleCompletion: false,
            ProgressEventKind: QuestObjectiveKind.SubmitItem
        ),
        QuestObjectiveKind.DefeatEnemy => new(
            "defeat_enemy",
            RequiresTargetId: false,
            TargetsEnemyTemplate: true,
            SupportsEncounterBinding: true,
            RequiresEncounterAnchor: false,
            RequiresSingleBattleCompletion: false,
            ProgressEventKind: QuestObjectiveKind.DefeatEnemy
        ),
        // Progressed by the per-battle defeat_enemy count, which must reach target_value at once.
        QuestObjectiveKind.DefeatEnemyInSingleBattle => new(
            "defeat_enemy_in_single_battle",
            RequiresTargetId: true,
            TargetsEnemyTemplate: true,
            SupportsEncounterBinding: true,
            RequiresEncounterAnchor: false,
            RequiresSingleBattleCompletion: true,
            ProgressEventKind: QuestObjectiveKind.DefeatEnemy
        ),
        // target_id is the bound encounter profile, not an enemy template.
        QuestObjectiveKind.EncounterSuccess => new(
            "encounter_success",
            RequiresTargetId: true,
            TargetsEnemyTemplate: false,
            SupportsEncounterBinding: true,
            RequiresEncounterAnchor: true,
            RequiresSingleBattleCompletion: false,
            ProgressEventKind: QuestObjectiveKind.EncounterSuccess
        ),
        QuestObjectiveKind.SettlementAction => new(
            "settlement_action",
            RequiresTargetId: true,
            TargetsEnemyTemplate: false,
            SupportsEncounterBinding: false,
            RequiresEncounterAnchor: false,
            RequiresSingleBattleCompletion: false,
            ProgressEventKind: QuestObjectiveKind.SettlementAction
        ),
        _ => new("", false, false, false, false, false, QuestObjectiveKind.Unknown),
    };

    internal static string ToToken(QuestObjectiveKind kind) => Traits(kind).Token;

    internal static QuestObjectiveKind FromToken(string value)
    {
        if (string.IsNullOrEmpty(value))
            return QuestObjectiveKind.Unknown;
        foreach (QuestObjectiveKind kind in SupportedKinds)
        {
            if (string.Equals(Traits(kind).Token, value, StringComparison.Ordinal))
                return kind;
        }
        return QuestObjectiveKind.Unknown;
    }

    internal static bool RequiresTargetId(QuestObjectiveKind kind) =>
        Traits(kind).RequiresTargetId;

    internal static bool TargetsEnemyTemplate(QuestObjectiveKind kind) =>
        Traits(kind).TargetsEnemyTemplate;

    // Whether the objective may carry an accept-time encounter binding
    // (encounter_profile_id / encounter_display_name / encounter_growth_stage).
    internal static bool SupportsEncounterBinding(QuestObjectiveKind kind) =>
        Traits(kind).SupportsEncounterBinding;

    // Binding is mandatory, target_id must equal the bound profile, target_value must be
    // EncounterAnchorTargetValue, and only an event carrying the quest's stable encounter
    // anchor may progress it; direct progress is rejected.
    internal static bool RequiresEncounterAnchor(QuestObjectiveKind kind) =>
        Traits(kind).RequiresEncounterAnchor;

    // Progress must arrive as one battle's count reaching target_value; direct and
    // quest-addressed partial progress is rejected.
    internal static bool RequiresSingleBattleCompletion(QuestObjectiveKind kind) =>
        Traits(kind).RequiresSingleBattleCompletion;

    // The objective type an untargeted progress event must carry to match this objective.
    internal static QuestObjectiveKind ToProgressEventKind(QuestObjectiveKind kind) =>
        Traits(kind).ProgressEventKind;
}
