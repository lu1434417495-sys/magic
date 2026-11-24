using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Read-only projection of the canonical journal. Opening/browsing never accepts or claims quests.
internal static class GameRuntimeQuestJournalBuilder
{
    private sealed class SettlementLookupRecord
    {
        internal SettlementLookupRecord(
            WorldMapSettlementRecordData settlement,
            StringName templateId,
            HashSet<StringName> interactionScriptIds
        )
        {
            Settlement = settlement;
            TemplateId = templateId;
            InteractionScriptIds = interactionScriptIds;
        }

        internal WorldMapSettlementRecordData Settlement { get; }
        internal StringName TemplateId { get; }
        internal HashSet<StringName> InteractionScriptIds { get; }
    }

    internal static QuestJournalWindowData Build(
        PartyState party,
        GameContentCatalog catalog,
        WorldGenerationDefinition generation
    ) => Build(party, catalog, generation, worldData: null, trackedQuestId: "");

    internal static QuestJournalWindowData Build(
        PartyState party,
        GameContentCatalog catalog,
        WorldGenerationDefinition generation,
        WorldRuntimeData worldData,
        StringName trackedQuestId
    )
    {
        if (party == null || catalog == null)
            return QuestJournalWindowData.Empty;

        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates =
            catalog.GetEnemyTemplateDefinitions();
        IReadOnlyList<SettlementLookupRecord> settlementRecords = BuildSettlementLookup(worldData);
        var entries = new List<QuestJournalEntryData>();

        foreach (QuestState state in party.GetClaimableQuestsTyped())
            Add(state.quest_id, state, QuestJournalStage.Claimable);
        foreach (QuestState state in party.GetActiveQuestsTyped())
            Add(state.quest_id, state, QuestJournalStage.Active);
        foreach (StringName id in party.GetCompletedQuestIdsTyped())
            Add(id, null, QuestJournalStage.Completed);
        foreach (QuestState state in party.GetFailedQuestsTyped())
            Add(state.quest_id, state, QuestJournalStage.Failed);

        return new QuestJournalWindowData(entries.AsReadOnly());

        void Add(StringName id, QuestState state, QuestJournalStage stage)
        {
            entries.Add(
                BuildEntryInternal(
                    id,
                    state,
                    stage,
                    party,
                    catalog,
                    generation,
                    worldData,
                    trackedQuestId,
                    enemyTemplates,
                    settlementRecords
                )
            );
        }
    }

    internal static QuestJournalEntryData BuildSingleEntry(
        PartyState party,
        GameContentCatalog catalog,
        WorldGenerationDefinition generation,
        WorldRuntimeData worldData,
        StringName questId,
        bool isTracked
    )
    {
        if (party == null || catalog == null || questId == null || questId.IsEmpty)
            return null;

        QuestState state = party.GetClaimableQuestState(questId);
        QuestJournalStage stage;
        if (state != null)
        {
            stage = QuestJournalStage.Claimable;
        }
        else if ((state = party.GetActiveQuestState(questId)) != null)
        {
            stage = QuestJournalStage.Active;
        }
        else if (party.HasCompletedQuest(questId))
        {
            stage = QuestJournalStage.Completed;
        }
        else if ((state = party.GetFailedQuestState(questId)) != null)
        {
            stage = QuestJournalStage.Failed;
        }
        else
        {
            return null;
        }

        return BuildEntryInternal(
            questId,
            state,
            stage,
            party,
            catalog,
            generation,
            worldData,
            isTracked ? questId : new StringName(""),
            catalog.GetEnemyTemplateDefinitions(),
            BuildSettlementLookup(worldData)
        );
    }

    private static QuestJournalEntryData BuildEntryInternal(
        StringName id,
        QuestState state,
        QuestJournalStage stage,
        PartyState party,
        GameContentCatalog catalog,
        WorldGenerationDefinition generation,
        WorldRuntimeData worldData,
        StringName trackedQuestId,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates,
        IReadOnlyList<SettlementLookupRecord> settlementRecords
    )
    {
        QuestDefinition quest = catalog.GetQuestDefTyped(id);
        if (quest == null)
            throw new InvalidOperationException($"Journal quest definition missing: {id}");

        string baseProvider = QuestDisplayTextFormatter.ResolveProviderName(quest, generation);
        string categoryLabel = QuestDisplayTextFormatter.ResolveCategoryLabel(quest);
        QuestDangerRatingResult dangerRating = QuestDangerRatingResolver.Resolve(
            quest,
            enemyTemplates
        );
        int dangerStars = dangerRating.IsRated ? dangerRating.Stars : 0;
        string dangerLabel = dangerRating.IsRated
            ? QuestDangerRatingResolver.BuildStarsLabel(dangerRating)
            : "";

        WorldMapSettlementRecordData providerSettlement = FindProviderSettlement(
            quest,
            state,
            generation,
            worldData,
            settlementRecords
        );
        string settlementName = (providerSettlement?.DisplayName ?? "").Trim();
        string providerDisplay = !string.IsNullOrEmpty(settlementName)
            ? $"{settlementName} · {baseProvider}"
            : baseProvider;
        string returnTarget = !string.IsNullOrEmpty(settlementName)
            ? $"{settlementName}的{baseProvider}"
            : baseProvider;

        EncounterAnchorData activeAnchor = stage == QuestJournalStage.Active
            ? FindActiveQuestEncounterAnchor(worldData, id)
            : null;

        bool hasTargetCoord = false;
        Vector2I targetCoord = default;
        string targetCoordLabel = "";
        if (stage == QuestJournalStage.Active && activeAnchor != null)
        {
            hasTargetCoord = true;
            targetCoord = activeAnchor.world_coord;
            targetCoordLabel = !string.IsNullOrWhiteSpace(activeAnchor.display_name)
                ? activeAnchor.display_name.Trim()
                : quest.DisplayName;
        }
        else if (
            providerSettlement != null
            && (
                stage == QuestJournalStage.Claimable
                || stage == QuestJournalStage.Active
                || (stage == QuestJournalStage.Failed && quest.CanRestartAfterFailure)
            )
        )
        {
            hasTargetCoord = true;
            targetCoord = providerSettlement.Origin;
            targetCoordLabel = providerDisplay;
        }

        string nextStep = stage switch
        {
            QuestJournalStage.Claimable => $"目标已完成，回到{returnTarget}处交谈并交付。",
            QuestJournalStage.Completed => "任务已完成，奖励已领取。",
            QuestJournalStage.Failed => quest.CanRestartAfterFailure
                ? $"本次任务已失败，可返回{returnTarget}处重新接取。"
                : "本次任务已失败。",
            _ => activeAnchor != null
                ? $"前往 {targetCoordLabel} ({targetCoord.X}, {targetCoord.Y}) 推进任务，完成后回到{returnTarget}处交谈。"
                : quest.Objectives.Any(o => o.ObjectiveKind == QuestObjectiveKind.SubmitItem)
                    ? $"收集所需物资后，回到{returnTarget}处交谈并提交。"
                    : $"完成下列目标后，回到{returnTarget}处交谈。",
        };

        var objectives = quest.Objectives.Select(o => new QuestJournalObjectiveData(
            QuestDisplayTextFormatter.DescribeObjective(o, catalog),
            stage is QuestJournalStage.Completed or QuestJournalStage.Claimable
                ? o.TargetValue
                : state?.GetObjectiveProgress(o.ObjectiveId) ?? 0,
            o.TargetValue,
            o.ObjectiveKind == QuestObjectiveKind.SubmitItem && stage == QuestJournalStage.Active
                ? CountWarehouseItem(party, o.TargetId)
                : -1
        )).ToArray();

        IReadOnlyList<string> rewards = QuestDisplayTextFormatter.DescribeRewards(
            quest,
            party,
            catalog
        );

        bool isTracked = stage is QuestJournalStage.Active or QuestJournalStage.Claimable
            && trackedQuestId != null
            && !trackedQuestId.IsEmpty
            && id == trackedQuestId;

        string failureReason = stage == QuestJournalStage.Failed && state != null
            ? DescribeFailureReason(state.failure_reason_id)
            : "";

        return new QuestJournalEntryData(
            id,
            quest.DisplayName,
            quest.Description,
            stage,
            providerDisplay,
            nextStep,
            Array.AsReadOnly(objectives),
            rewards,
            CategoryLabel: categoryLabel,
            DangerStars: dangerStars,
            DangerLabel: dangerLabel,
            IsRepeatable: quest.IsRepeatable,
            CanAbandon: quest.CanAbandon,
            IsTracked: isTracked,
            FailureReason: failureReason,
            SettlementName: settlementName,
            HasTargetCoord: hasTargetCoord,
            TargetCoord: targetCoord,
            TargetCoordLabel: targetCoordLabel
        );
    }

    private static IReadOnlyList<SettlementLookupRecord> BuildSettlementLookup(
        WorldRuntimeData worldData
    )
    {
        IReadOnlyList<WorldMapSettlementRecordData> settlements = worldData?.Settlements;
        if (settlements == null || settlements.Count == 0)
            return Array.Empty<SettlementLookupRecord>();

        var result = new List<SettlementLookupRecord>(settlements.Count);
        foreach (WorldMapSettlementRecordData settlement in settlements)
        {
            if (settlement == null)
                continue;
            Dictionary<string, object> snapshot = settlement.BuildSaveSnapshotPlain();
            string templateText = GameRuntimeSettlementCommandHandler.ReadPlainString(
                snapshot,
                "template_id"
            ).Trim();
            var interactions = new HashSet<StringName>();
            foreach (
                object rawService in GameRuntimeSettlementCommandHandler.ReadPlainList(
                    snapshot,
                    "available_services"
                )
            )
            {
                if (rawService is not IReadOnlyDictionary<string, object> service)
                    continue;
                string scriptId = GameRuntimeSettlementCommandHandler.ReadPlainString(
                    service,
                    "interaction_script_id"
                ).Trim();
                if (!string.IsNullOrEmpty(scriptId))
                    interactions.Add(new StringName(scriptId));
            }
            result.Add(
                new SettlementLookupRecord(
                    settlement,
                    new StringName(templateText),
                    interactions
                )
            );
        }
        return result;
    }

    private static WorldMapSettlementRecordData FindProviderSettlement(
        QuestDefinition quest,
        QuestState state,
        WorldGenerationDefinition generation,
        WorldRuntimeData worldData,
        IReadOnlyList<SettlementLookupRecord> settlementRecords
    )
    {
        if (
            quest == null
            || quest.ProviderInteractionId == null
            || quest.ProviderInteractionId.IsEmpty
            || settlementRecords == null
            || settlementRecords.Count == 0
        )
        {
            return null;
        }

        StringName activeWorldGenerationId = generation?.GenerationId ?? new StringName("");
        string preferredSettlementId = (state?.last_progress_context?.SettlementId ?? "").Trim();
        string startSettlementId = worldData?.HasPlayerStartSettlementId == true
            ? (worldData.PlayerStartSettlementId ?? "").Trim()
            : "";

        WorldMapSettlementRecordData firstMatch = null;
        WorldMapSettlementRecordData visitedMatch = null;
        WorldMapSettlementRecordData startMatch = null;

        foreach (SettlementLookupRecord record in settlementRecords)
        {
            if (!record.InteractionScriptIds.Contains(quest.ProviderInteractionId))
                continue;
            if (!QuestListingScopeRules.IsListed(quest, activeWorldGenerationId, record.TemplateId))
                continue;

            WorldMapSettlementRecordData settlement = record.Settlement;
            if (
                !string.IsNullOrEmpty(preferredSettlementId)
                && settlement.SettlementId == preferredSettlementId
            )
            {
                return settlement;
            }
            firstMatch ??= settlement;
            if (visitedMatch == null && settlement.SettlementState?.Visited == true)
                visitedMatch = settlement;
            if (
                startMatch == null
                && !string.IsNullOrEmpty(startSettlementId)
                && settlement.SettlementId == startSettlementId
            )
            {
                startMatch = settlement;
            }
        }

        return visitedMatch ?? startMatch ?? firstMatch;
    }

    private static EncounterAnchorData FindActiveQuestEncounterAnchor(
        WorldRuntimeData worldData,
        StringName questId
    )
    {
        IReadOnlyList<EncounterAnchorData> anchors = worldData?.EncounterAnchors;
        if (anchors == null || anchors.Count == 0 || questId == null || questId.IsEmpty)
            return null;

        for (int index = 0; index < anchors.Count; index++)
        {
            EncounterAnchorData anchor = anchors[index];
            if (
                anchor != null
                && !anchor.is_cleared
                && QuestAcceptEncounterPlacement.IsAnchorForQuest(anchor.entity_id, questId)
            )
            {
                return anchor;
            }
        }
        return null;
    }

    private static int CountWarehouseItem(PartyState party, StringName itemId)
    {
        if (party?.warehouse_state?.stacks == null || itemId == null || itemId.IsEmpty)
            return 0;
        int total = 0;
        foreach (WarehouseStackState stack in party.warehouse_state.stacks)
        {
            if (stack != null && !stack.IsEmpty() && stack.item_id == itemId)
                total += stack.quantity;
        }
        return total;
    }

    private static string DescribeFailureReason(StringName reasonId)
    {
        string token = (reasonId?.ToString() ?? "").Trim();
        if (string.IsNullOrEmpty(token))
            return "";
        return token switch
        {
            "protected_target_lost" => "保护目标未能存活",
            "deadline_expired" => "已超过任务期限",
            "battle_defeat" => "任务战斗落败",
            "battle_retreat" => "从任务战斗中撤退",
            "party_wiped" => "队伍全灭",
            "objective_failed" => "关键目标未能达成",
            "abandoned" => "任务已放弃",
            "target_escaped" => "目标已逃脱",
            _ => "未满足任务条件",
        };
    }

    internal static string ResolveProviderName(
        QuestDefinition quest,
        WorldGenerationDefinition generation
    ) => QuestDisplayTextFormatter.ResolveProviderName(quest, generation);
}
