using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed partial class GameRuntimeFacade
{
    private static readonly IReadOnlySet<StringName> EmptyActiveQuestEncounterAnchorIds =
        new HashSet<StringName>();

    private StringName _tracked_quest_id = "";
    private bool _tracking_suppressed;

    internal IReadOnlySet<StringName> GetActiveQuestEncounterAnchorIdsTyped()
    {
        if (_party_state == null)
            return EmptyActiveQuestEncounterAnchorIds;

        List<QuestState> activeQuests = _party_state.GetActiveQuestsTyped();
        if (activeQuests == null || activeQuests.Count == 0)
            return EmptyActiveQuestEncounterAnchorIds;

        IReadOnlyList<EncounterAnchorData> anchors = GetActiveWorldRuntimeData()?.EncounterAnchors;
        if (anchors == null || anchors.Count == 0)
            return EmptyActiveQuestEncounterAnchorIds;

        HashSet<StringName> matchedAnchorIds = null;
        for (int anchorIndex = 0; anchorIndex < anchors.Count; anchorIndex++)
        {
            EncounterAnchorData anchor = anchors[anchorIndex];
            if (
                anchor == null
                || anchor.is_cleared
                || anchor.entity_id == null
                || anchor.entity_id.IsEmpty
            )
            {
                continue;
            }

            for (int questIndex = 0; questIndex < activeQuests.Count; questIndex++)
            {
                QuestState quest = activeQuests[questIndex];
                if (quest == null || quest.quest_id == null || quest.quest_id.IsEmpty)
                    continue;
                if (QuestAcceptEncounterPlacement.IsAnchorForQuest(anchor.entity_id, quest.quest_id))
                {
                    matchedAnchorIds ??= new HashSet<StringName>();
                    matchedAnchorIds.Add(anchor.entity_id);
                    break;
                }
            }
        }

        return matchedAnchorIds ?? EmptyActiveQuestEncounterAnchorIds;
    }

    internal QuestJournalWindowData GetQuestJournalWindowDataTyped() =>
        GameRuntimeQuestJournalBuilder.Build(
            _party_state,
            _content_catalog,
            GetGenerationDefinition(),
            GetActiveWorldRuntimeData(),
            ResolveEffectiveTrackedQuestId()
        );

    internal StringName GetTrackedQuestIdTyped() => ResolveEffectiveTrackedQuestId();

    internal void SetTrackedQuestIdTyped(StringName questId)
    {
        if (questId == null || questId.IsEmpty)
        {
            _tracked_quest_id = "";
            _tracking_suppressed = true;
            return;
        }

        StringName currentTrackedId = ResolveEffectiveTrackedQuestId();
        if (questId == currentTrackedId)
        {
            _tracked_quest_id = "";
            _tracking_suppressed = true;
            return;
        }

        if (!IsQuestTrackable(questId))
            return;

        _tracked_quest_id = questId;
        _tracking_suppressed = false;
    }

    internal QuestJournalEntryData GetTrackedQuestEntryTyped()
    {
        StringName trackedId = ResolveEffectiveTrackedQuestId();
        if (
            trackedId == null
            || trackedId.IsEmpty
            || _party_state == null
            || _content_catalog == null
        )
        {
            return null;
        }
        return GameRuntimeQuestJournalBuilder.BuildSingleEntry(
            _party_state,
            _content_catalog,
            GetGenerationDefinition(),
            GetActiveWorldRuntimeData(),
            trackedId,
            isTracked: true
        );
    }

    internal int GetClaimableQuestCountTyped() =>
        _party_state?.GetClaimableQuestsTyped()?.Count ?? 0;

    internal RuntimeCommandResult CommandOpenQuestJournalTyped() => ExecuteLoggedCommandTyped(
        "quest.journal.open", "quest", new GDictionary(), () =>
        {
            if (_generation_definition == null || _party_state == null)
                return BuildCommandErrorResult("世界地图尚未初始化。");
            if (IsBattleActive() || IsModalWindowOpenInternal())
                return BuildCommandErrorResult("请先返回大地图，再查看任务日志。");
            SetRuntimeActiveModalKind(RuntimeModalKind.QuestJournal);
            UpdateStatusInternal("已打开任务日志。", enqueueToast: false);
            return BuildCommandOkResult();
        });

    private StringName ResolveEffectiveTrackedQuestId()
    {
        if (_party_state == null)
        {
            _tracked_quest_id = "";
            _tracking_suppressed = false;
            return new StringName("");
        }

        if (_tracked_quest_id != null && !_tracked_quest_id.IsEmpty)
        {
            if (IsQuestTrackable(_tracked_quest_id))
                return _tracked_quest_id;
            _tracked_quest_id = "";
        }

        List<QuestState> claimable = _party_state.GetClaimableQuestsTyped();
        List<QuestState> active = _party_state.GetActiveQuestsTyped();
        bool hasAnyTrackable =
            (claimable != null && claimable.Count > 0)
            || (active != null && active.Count > 0);
        if (!hasAnyTrackable)
        {
            _tracking_suppressed = false;
            return new StringName("");
        }
        if (_tracking_suppressed)
            return new StringName("");

        if (claimable != null)
        {
            for (int index = 0; index < claimable.Count; index++)
            {
                QuestState state = claimable[index];
                if (state != null && state.quest_id != null && !state.quest_id.IsEmpty)
                    return state.quest_id;
            }
        }
        if (active != null)
        {
            for (int index = 0; index < active.Count; index++)
            {
                QuestState state = active[index];
                if (state != null && state.quest_id != null && !state.quest_id.IsEmpty)
                    return state.quest_id;
            }
        }
        return new StringName("");
    }

    private bool IsQuestTrackable(StringName questId) =>
        _party_state != null
        && questId != null
        && !questId.IsEmpty
        && (_party_state.HasClaimableQuest(questId) || _party_state.HasActiveQuest(questId));
}
