using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

// Every supported objective kind must behave the same way in JSON import, definition
// projection, content validation and progress matching, as declared by QuestObjectiveContentRules.
public partial class run_quest_objective_kind_consistency_regression : LifecycleTestSceneTree
{
    private const string ProbeProfileId = "probe_profile";
    private static readonly StringName ProbeQuestId = "objective_kind_probe_quest";
    private static readonly StringName ProbeObjectiveId = "probe_objective";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        Run();
    }

    private void Run()
    {
        TestTraitInvariants();
        TestJsonSchemaBranchesFollowTraits();
        foreach (QuestObjectiveKind kind in QuestObjectiveContentRules.SupportedKinds)
        {
            TestJsonImportFollowsTraits(kind);
            TestProjectionFollowsTraits(kind);
            TestValidatorFollowsTraits(kind);
            TestProgressFollowsTraits(kind);
        }
        TestProgressEventBoundaryRejectsUnknownKind();
        RequestTestExit(_test.Finish("Quest objective kind consistency regression"));
    }

    private void TestTraitInvariants()
    {
        var tokens = new HashSet<string>();
        foreach (QuestObjectiveKind kind in QuestObjectiveContentRules.SupportedKinds)
        {
            string token = QuestObjectiveContentRules.ToToken(kind);
            _test.True(token != "" && tokens.Add(token), $"{kind} 必须有唯一非空 token。");
            _test.Eq(QuestObjectiveContentRules.FromToken(token), kind, $"{token} 应解析回 {kind}。");
            _test.Eq(
                QuestContentKinds.ToObjectiveKind(QuestContentKinds.ToStringName(kind)),
                kind,
                $"{kind} 的 StringName 投影应与规则表一致。"
            );
            QuestObjectiveKind progressKind = QuestObjectiveContentRules.ToProgressEventKind(kind);
            _test.True(
                ((IList<QuestObjectiveKind>)QuestObjectiveContentRules.SupportedKinds).Contains(progressKind),
                $"{kind} 的推进事件类型必须是受支持类型。"
            );
            if (QuestObjectiveContentRules.RequiresEncounterAnchor(kind))
            {
                _test.True(
                    QuestObjectiveContentRules.SupportsEncounterBinding(kind)
                        && QuestObjectiveContentRules.RequiresTargetId(kind),
                    $"{kind} 要求遭遇 anchor 时必须支持绑定并要求 target_id。"
                );
            }
        }
        _test.Eq(
            QuestObjectiveContentRules.FromToken("legacy_custom"),
            QuestObjectiveKind.Unknown,
            "未声明 token 不得解析成任何目标类型。"
        );
        _test.Eq(QuestObjectiveContentRules.ToToken(QuestObjectiveKind.Unknown), "", "Unknown 不得投影出 token。");
    }

    private void TestJsonSchemaBranchesFollowTraits()
    {
        IReadOnlyList<ContentJsonSchemaClosedKindBranch> branches =
            new QuestObjectiveClosedKindSpec().Branches;
        _test.Eq(
            branches.Count,
            QuestObjectiveContentRules.SupportedKinds.Count,
            "JSON objective 分支数应等于受支持目标类型数。"
        );
        foreach (QuestObjectiveKind kind in QuestObjectiveContentRules.SupportedKinds)
        {
            string token = QuestObjectiveContentRules.ToToken(kind);
            ContentJsonSchemaClosedKindBranch branch = null;
            foreach (ContentJsonSchemaClosedKindBranch candidate in branches)
            {
                if (candidate.Kind == token)
                    branch = candidate;
            }
            Type expected = QuestObjectiveContentRules.SupportsEncounterBinding(kind)
                ? typeof(QuestEnemyObjectivePayloadJsonDto)
                : typeof(QuestTargetObjectivePayloadJsonDto);
            _test.Eq(branch?.PayloadDtoType, expected, $"{token} 的 JSON payload 形状应跟随遭遇绑定性质。");
        }
    }

    private void TestJsonImportFollowsTraits(QuestObjectiveKind kind)
    {
        string token = QuestObjectiveContentRules.ToToken(kind);
        bool supportsBinding = QuestObjectiveContentRules.SupportsEncounterBinding(kind);

        IReadOnlyList<ContentJsonDiagnostic> bound = ImportDiagnostics(
            token,
            "\"encounter\":{\"profile_id\":\"" + ProbeProfileId + "\",\"display_name\":\"Probe\",\"growth_stage\":0}"
        );
        _test.Eq(
            bound.Count == 0,
            supportsBinding,
            $"{token} 的 JSON encounter 绑定应仅在支持绑定时通过: {Format(bound)}"
        );

        IReadOnlyList<ContentJsonDiagnostic> unbound = ImportDiagnostics(token, null);
        bool rejectedMissingBinding = false;
        foreach (ContentJsonDiagnostic diagnostic in unbound)
        {
            if (diagnostic.JsonPointer.EndsWith("/objectives/0/payload/encounter", StringComparison.Ordinal))
                rejectedMissingBinding = true;
        }
        _test.Eq(
            rejectedMissingBinding,
            QuestObjectiveContentRules.RequiresEncounterAnchor(kind),
            $"{token} 的 JSON 缺失绑定诊断应跟随 anchor 性质: {Format(unbound)}"
        );
    }

    private void TestProjectionFollowsTraits(QuestObjectiveKind kind)
    {
        string token = QuestObjectiveContentRules.ToToken(kind);

        string missingTarget = ProjectionFailure(token, "", null);
        _test.Eq(
            missingTarget.Contains(".target_id"),
            QuestObjectiveContentRules.RequiresTargetId(kind),
            $"{token} 投影对空 target_id 的拒绝应跟随规则表: {missingTarget}"
        );

        string bound = ProjectionFailure(token, ProbeProfileId, ProbeProfileId);
        _test.Eq(
            bound == "",
            QuestObjectiveContentRules.SupportsEncounterBinding(kind),
            $"{token} 投影对 encounter 绑定的接受应跟随规则表: {bound}"
        );

        string unbound = ProjectionFailure(token, ProbeProfileId, null);
        _test.Eq(
            unbound.Contains("encounter_profile_id' is required"),
            QuestObjectiveContentRules.RequiresEncounterAnchor(kind),
            $"{token} 投影对缺失绑定的拒绝应跟随 anchor 性质: {unbound}"
        );
    }

    private void TestValidatorFollowsTraits(QuestObjectiveKind kind)
    {
        string token = QuestObjectiveContentRules.ToToken(kind);

        List<string> missingTarget = Validate(BuildDefinition(token, "", ""));
        _test.Eq(
            HasObjectiveError(missingTarget, "缺少 target_id"),
            QuestObjectiveContentRules.RequiresTargetId(kind),
            $"{token} 校验对空 target_id 的拒绝应与投影一致: {Format(missingTarget)}"
        );

        List<string> bound = Validate(BuildDefinition(token, ProbeProfileId, ProbeProfileId));
        _test.Eq(
            HasObjectiveError(bound, "不支持绑定接取遭遇"),
            !QuestObjectiveContentRules.SupportsEncounterBinding(kind),
            $"{token} 校验对 encounter 绑定的拒绝应与投影一致: {Format(bound)}"
        );

        List<string> unbound = Validate(BuildDefinition(token, ProbeProfileId, ""));
        _test.Eq(
            HasObjectiveError(unbound, "必须绑定 encounter"),
            QuestObjectiveContentRules.RequiresEncounterAnchor(kind),
            $"{token} 校验对缺失绑定的拒绝应与投影一致: {Format(unbound)}"
        );
    }

    private void TestProgressFollowsTraits(QuestObjectiveKind kind)
    {
        string token = QuestObjectiveContentRules.ToToken(kind);
        bool requiresAnchor = QuestObjectiveContentRules.RequiresEncounterAnchor(kind);
        QuestObjectiveKind progressKind = QuestObjectiveContentRules.ToProgressEventKind(kind);
        StringName anchorId = QuestEncounterIdentity.BuildStableAnchorId(ProbeQuestId);
        QuestDefinition quest = BuildDefinition(
            token,
            ProbeProfileId,
            requiresAnchor ? ProbeProfileId : ""
        );

        (QuestProgressService service, PartyState partyState) = AcceptProbe(quest);
        _test.Eq(
            service.RecordProgress(ProbeQuestId, ProbeObjectiveId, 1),
            !QuestObjectiveContentRules.RequiresSingleBattleCompletion(kind) && !requiresAnchor,
            $"{token} 的直接推进许可应跟随单场/anchor 性质。"
        );

        (service, partyState) = AcceptProbe(quest);
        foreach (QuestObjectiveKind otherKind in QuestObjectiveContentRules.SupportedKinds)
        {
            if (otherKind == progressKind)
                continue;
            service.ApplyQuestProgressEventsTyped(new[] { TargetEvent(otherKind, anchorId) });
        }
        _test.False(
            partyState.HasClaimableQuest(ProbeQuestId),
            $"{token} 不得被其他目标类型的事件推进。"
        );

        service.ApplyQuestProgressEventsTyped(new[] { TargetEvent(progressKind, "unrelated_battle") });
        _test.Eq(
            partyState.HasClaimableQuest(ProbeQuestId),
            !requiresAnchor,
            $"{token} 对非本任务遭遇事件的接受应跟随 anchor 性质。"
        );

        (service, partyState) = AcceptProbe(quest);
        service.ApplyQuestProgressEventsTyped(new[] { TargetEvent(progressKind, anchorId) });
        _test.True(
            partyState.HasClaimableQuest(ProbeQuestId),
            $"{token} 应被其推进事件类型在本任务遭遇中完成。"
        );
    }

    private void TestProgressEventBoundaryRejectsUnknownKind()
    {
        _test.False(
            QuestProgressService.QuestProgressEventData.CreateProgressByObjectiveTarget(
                QuestObjectiveKind.Unknown,
                ProbeProfileId,
                1,
                1
            ).IsValid,
            "typed 推进事件不得以 Unknown 目标类型构造。"
        );
        _test.False(
            ProgressEventFromDictionary("legacy_custom").IsValid,
            "Dictionary 边界的未知 objective_type 按目标推进事件应被拒绝。"
        );
        foreach (QuestObjectiveKind kind in QuestObjectiveContentRules.SupportedKinds)
        {
            QuestProgressService.QuestProgressEventData eventData = ProgressEventFromDictionary(
                QuestObjectiveContentRules.ToToken(kind)
            );
            _test.True(
                eventData.IsValid && eventData.ObjectiveKind == kind,
                $"Dictionary 边界应把 {kind} token 解析为 typed 目标类型。"
            );
        }
    }

    private static IReadOnlyList<ContentJsonDiagnostic> ImportDiagnostics(
        string token,
        string encounterMember
    )
    {
        string payload =
            "{\"target_id\":\"" + ProbeProfileId + "\",\"target_value\":1"
            + (encounterMember == null ? "" : "," + encounterMember)
            + "}";
        string json =
            "{\"quest_id\":\"" + ProbeQuestId + "\",\"display_name\":\"Probe\",\"description\":\"\","
            + "\"provider_kind\":\"service_contract_board\",\"provider_interaction_id\":\"service_contract_board\","
            + "\"listing_channels\":[\"contract_board\"],\"listing_world_ids\":[],\"listing_settlement_ids\":[],"
            + "\"tags\":[],\"accept_requirements\":[],\"is_repeatable\":false,\"failure_policy\":\"terminal\","
            + "\"danger_tier_override\":0,\"accept_dialogue_text\":\"\",\"accept_feedback_success\":\"\","
            + "\"accept_feedback_failure\":\"\",\"accept_confirmation_text\":\"\","
            + "\"objectives\":[{\"objective_id\":\"" + ProbeObjectiveId + "\",\"kind\":\"" + token + "\",\"payload\":" + payload + "}],"
            + "\"rewards\":[{\"kind\":\"gold\",\"payload\":{\"amount\":10}}]}";
        var context = new JsonContentEntryContext(
            QuestJsonContentDomain.DomainId,
            ProbeQuestId.ToString(),
            "quest_objective_kind_consistency.json#probe",
            "/entries/0"
        );
        ContentImportStageResult<QuestJsonDto> parsed = QuestJsonImportParser.Parse(context, json);
        if (!parsed.HasValue)
            return parsed.Diagnostics;
        ContentImportStageResult<QuestImportModel> normalized = QuestJsonImportParser.Normalize(
            context,
            parsed.Value
        );
        if (!normalized.HasValue)
            return normalized.Diagnostics;
        return QuestImportValidator.Validate(context, normalized.Value);
    }

    private static string ProjectionFailure(string token, string targetId, string encounterProfileId)
    {
        var objective = new GDictionary
        {
            ["objective_id"] = ProbeObjectiveId,
            ["objective_type"] = token,
            ["target_id"] = targetId,
            ["target_value"] = 1,
        };
        if (encounterProfileId != null)
        {
            objective["encounter_profile_id"] = encounterProfileId;
            objective["encounter_display_name"] = "Probe";
        }
        QuestTestDefinitionBuilder builder = new()
        {
            quest_id = ProbeQuestId,
            display_name = "Probe",
            provider_interaction_id = "service_contract_board",
        };
        builder.objective_defs.Add(objective);
        builder.reward_entries.Add(new GDictionary { ["reward_type"] = "gold", ["amount"] = 10 });
        try
        {
            builder.ToDefinition();
            return "";
        }
        catch (InvalidDataException exception)
        {
            return exception.Message;
        }
    }

    private static QuestDefinition BuildDefinition(
        string token,
        string targetId,
        string encounterProfileId
    ) =>
        new(
            ProbeQuestId,
            "Probe",
            "",
            "service_contract_board",
            Array.Empty<StringName>(),
            Array.Empty<QuestAcceptRequirementDefinition>(),
            [
                new QuestObjectiveDefinition(
                    ProbeObjectiveId,
                    token,
                    targetId,
                    1,
                    encounterProfileId,
                    encounterProfileId == "" ? "" : "Probe",
                    0
                ),
            ],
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

    private static List<string> Validate(QuestDefinition quest) =>
        QuestContentValidator.ValidateTyped(
            new Dictionary<StringName, QuestDefinition> { [quest.QuestId] = quest },
            new Dictionary<StringName, ItemDefinition>(),
            new Dictionary<StringName, SkillDefinition>(),
            new Dictionary<StringName, EnemyTemplateDefinition>()
        );

    private static bool HasObjectiveError(IReadOnlyList<string> errors, string fragment)
    {
        foreach (string error in errors)
        {
            if (error.Contains(ProbeObjectiveId.ToString()) && error.Contains(fragment))
                return true;
        }
        return false;
    }

    private static (QuestProgressService, PartyState) AcceptProbe(QuestDefinition quest)
    {
        PartyMemberState member = new() { member_id = "hero", display_name = "Hero" };
        member.progression.unit_id = member.member_id;
        member.progression.display_name = member.display_name;
        PartyState partyState = new()
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
        };
        partyState.SetMemberState(member);
        partyState.active_member_ids.Add(member.member_id);
        QuestProgressService service = new();
        service.Setup(
            partyState,
            new Dictionary<StringName, QuestDefinition> { [quest.QuestId] = quest }
        );
        service.AcceptQuest(quest.QuestId, 1);
        return (service, partyState);
    }

    private static QuestProgressService.QuestProgressEventData TargetEvent(
        QuestObjectiveKind kind,
        StringName encounterId
    ) =>
        QuestProgressService.QuestProgressEventData.CreateProgressByObjectiveTarget(
            kind,
            ProbeProfileId,
            1,
            2,
            encounterId: encounterId,
            encounterKind: "single"
        );

    private static QuestProgressService.QuestProgressEventData ProgressEventFromDictionary(
        string objectiveType
    ) =>
        QuestProgressService.QuestProgressEventData.FromDictionary(
            new GDictionary
            {
                ["event_type"] = "progress",
                ["objective_type"] = objectiveType,
                ["target_id"] = ProbeProfileId,
                ["progress_delta"] = 1,
                ["world_step"] = 1,
            }
        );

    private static string Format(IReadOnlyList<ContentJsonDiagnostic> diagnostics)
    {
        var parts = new List<string>();
        foreach (ContentJsonDiagnostic diagnostic in diagnostics)
            parts.Add($"{diagnostic.RuleId}@{diagnostic.JsonPointer}: {diagnostic.Message}");
        return parts.Count == 0 ? "[]" : $"[{string.Join(" | ", parts)}]";
    }

    private static string Format(IReadOnlyList<string> errors) =>
        errors == null || errors.Count == 0 ? "[]" : $"[{string.Join(" | ", errors)}]";
}
