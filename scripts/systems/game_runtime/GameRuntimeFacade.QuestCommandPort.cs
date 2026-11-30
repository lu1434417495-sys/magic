using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

public sealed partial class GameRuntimeFacade : IGameRuntimeQuestCommandPort
{
    private static readonly IReadOnlyDictionary<StringName, QuestDefinition>
        EmptyQuestDefinitions = new ReadOnlyDictionary<StringName, QuestDefinition>(
            new Dictionary<StringName, QuestDefinition>()
        );

    private readonly QuestAcceptRequirementEvaluator _questAcceptEvaluator = new();

    bool IGameRuntimeQuestCommandPort.IsAvailable() => _character_management != null;

    QuestCommandDefData IGameRuntimeQuestCommandPort.GetQuestCommandDefData(
        StringName questId
    )
    {
        QuestDefinition questDefinition = GetQuestDef(questId);
        return QuestCommandDefData.FromQuestDefinition(
            questDefinition,
            QuestMutatesWorldOnClaim(questDefinition)
        );
    }

    QuestCommandStateData IGameRuntimeQuestCommandPort.GetQuestCommandStateData(
        StringName questId
    )
    {
        PartyState partyState = _party_state;
        return new QuestCommandStateData(
            partyState?.HasActiveQuest(questId) ?? false,
            partyState?.HasClaimableQuest(questId) ?? false,
            partyState?.HasCompletedQuest(questId) ?? false,
            partyState?.HasFailedQuest(questId) ?? false
        );
    }

    int IGameRuntimeQuestCommandPort.GetWorldStep() => GetWorldStep();

    RuntimeCommandResult IGameRuntimeQuestCommandPort.ValidateQuestAccess(StringName questId, bool accepting)
    {
        QuestDefinition definition = GetQuestDef(questId);
        if (definition == null)
            return RuntimeCommandResult.Failure("任务不存在。", RuntimeCommandCode.NotFound);
        if (IsBattleActive())
            return RuntimeCommandResult.Failure("战斗中不能接取或交付任务。", RuntimeCommandCode.InvalidState);
        // A provider-less programmatic definition is a domain fixture. Published
        // production definitions are validated to always name their provider.
        if (definition.ProviderKind != "")
        {
            WorldMapSettlementRecordData currentSettlement = null;
            foreach (WorldMapSettlementRecordData candidate in GetActiveWorldRuntimeData()?.Settlements
                ?? Array.Empty<WorldMapSettlementRecordData>())
            {
                if (candidate.SettlementId == _active_settlement_id)
                {
                    currentSettlement = candidate;
                    break;
                }
            }
            Vector2I location = _settlement_entry_active ? _settlement_entry_target_coord : _player_coord;
            if (currentSettlement == null
                || !new Rect2I(currentSettlement.Origin, currentSettlement.FootprintSize).HasPoint(location))
                return RuntimeCommandResult.Failure("请到任务发布地点接取或交付。", RuntimeCommandCode.InvalidState);
            using GodotProjectionLease<Godot.Collections.Dictionary> settlementLease = GetSettlementRecordLease(_active_settlement_id);
            Godot.Collections.Dictionary settlement = settlementLease.Value;
            StringName templateId = QuestCommandDataReader.ReadStringName(settlement, "template_id");
            if (!QuestListingScopeRules.IsListed(definition, GetGenerationDefinition()?.GenerationId ?? "", templateId))
                return RuntimeCommandResult.Failure("这项任务不属于当前地域。", RuntimeCommandCode.InvalidState);
            bool hasProvider = false;
            using Godot.Collections.Array services = QuestCommandDataReader.ReadArray(settlement, "available_services");
            foreach (Godot.Collections.Dictionary service in QuestCommandDataReader.ReadDictionaryItems(services))
            {
                using (service)
                {
                    if (QuestCommandDataReader.ReadStringName(service, "interaction_script_id") == definition.ProviderInteractionId)
                        hasProvider = true;
                }
            }
            if (!hasProvider)
                return RuntimeCommandResult.Failure("当前地点没有这项任务的发布者。", RuntimeCommandCode.InvalidState);
        }
        if (accepting)
        {
            QuestAcceptAvailabilityResult availability = _questAcceptEvaluator.Evaluate(
                definition, new QuestAcceptContext { PartyState = _party_state, QuestDefs = GetQuestDefinitionsForAccess() });
            if (!availability.CanAccept)
                return RuntimeCommandResult.Failure(availability.DisabledReason, RuntimeCommandCode.InvalidState);
        }
        return RuntimeCommandResult.Success();
    }

    private IReadOnlyDictionary<StringName, QuestDefinition> GetQuestDefinitionsForAccess() =>
        GetContentCatalogTyped()?.GetQuestDefsTyped() ?? EmptyQuestDefinitions;

    private bool QuestMutatesWorldOnClaim(QuestDefinition questDefinition)
    {
        if (questDefinition == null)
            return false;
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs =
            GetContentCatalogTyped()?.GetItemDefsTyped();
        foreach (QuestRewardDefinition reward in questDefinition.Rewards)
        {
            if (reward == null || reward.RewardKind != QuestRewardKind.Item || reward.ItemId == "")
                continue;
            ItemDefinition itemDefinition = _party_warehouse_service?.GetItemDef(reward.ItemId);
            if (itemDefinition == null && itemDefs != null)
                itemDefs.TryGetValue(reward.ItemId, out itemDefinition);
            // Equipment rewards either withdraw an original from WorldRuntimeData.UniqueEquipmentPool
            // or allocate an equipment instance serial on WorldRuntimeData; non-equipment rewards
            // (gold, consumables, materials, skill books, character rewards) mutate PartyState only.
            if (itemDefinition != null && itemDefinition.IsEquipment())
                return true;
        }
        return false;
    }

    string IGameRuntimeQuestCommandPort.GetItemDisplayName(StringName itemId) =>
        GetItemDisplayName(itemId);

    bool IGameRuntimeQuestCommandPort.AcceptQuestAndSyncParty(
        StringName questId,
        bool allowReaccept
    )
    {
        CharacterManagementModule characterManagement = _character_management;
        if (characterManagement == null)
            return false;
        bool accepted = characterManagement.AcceptQuest(
            questId,
            GetWorldStep(),
            allowReaccept
        );
        if (accepted)
            SetPartyState(characterManagement.GetPartyState());
        return accepted;
    }

    bool IGameRuntimeQuestCommandPort.AbandonQuestAndSyncParty(StringName questId)
    {
        CharacterManagementModule characterManagement = _character_management;
        if (characterManagement == null)
            return false;
        bool abandoned = characterManagement.AbandonQuest(questId);
        if (abandoned)
            SetPartyState(characterManagement.GetPartyState());
        return abandoned;
    }

    RuntimeTransactionRollbackState
        IGameRuntimeQuestCommandPort.CaptureQuestRollbackState(
            RuntimeTransaction transaction
        ) => RuntimeTransactionRollbackState.Capture(this, transaction);

    QuestAcceptEncounterSpawnResult
        IGameRuntimeQuestCommandPort.TryAddQuestAcceptEncounter(
            StringName questId,
            StringName encounterProfileId,
            string encounterDisplayName,
            int encounterGrowthStage,
            StringName encounterAnchorId
        )
    {
        if (
            questId == null
            || questId.IsEmpty
            || encounterProfileId == null
            || encounterProfileId.IsEmpty
            || string.IsNullOrWhiteSpace(encounterDisplayName)
            || encounterGrowthStage < 0
        )
        {
            return QuestAcceptEncounterSpawnResult.Failure("任务遭遇绑定不完整。");
        }
        if (!_battle_encounter_definitions.ContainsKey(encounterProfileId))
        {
            return QuestAcceptEncounterSpawnResult.Failure(
                $"未找到任务遭遇 {encounterProfileId}。"
            );
        }

        StringName anchorId =
            encounterAnchorId != null && !encounterAnchorId.IsEmpty
                ? encounterAnchorId
                : QuestAcceptEncounterPlacement.BuildStableAnchorId(questId);
        WorldStartingAreaRules startingArea = _world_map_data_context.GetStartingAreaRules();
        EncounterAnchorData existingAnchor =
            _world_map_data_context.GetEncounterAnchorById(anchorId);
        if (existingAnchor != null)
        {
            if (existingAnchor.encounter_profile_id != encounterProfileId)
            {
                return QuestAcceptEncounterSpawnResult.Failure(
                    $"任务遭遇锚点 {anchorId} 已被其它遭遇占用。"
                );
            }
            if (!existingAnchor.is_cleared)
            {
                if (!startingArea.Allows(existingAnchor.world_coord, encounterProfileId, encounterGrowthStage))
                    return QuestAcceptEncounterSpawnResult.Failure("任务遭遇超过出生区域的挑战等级上限。");
                return existingAnchor.growth_stage == encounterGrowthStage
                    ? QuestAcceptEncounterSpawnResult.ExistingAnchor(anchorId, existingAnchor.world_coord)
                    : QuestAcceptEncounterSpawnResult.Failure(
                        $"任务遭遇锚点 {anchorId} 的 growth stage 与当前任务配置不一致。"
                    );
            }

            // Reaccepting/restarting a quest must not reuse an already-cleared
            // marker: that would leave the newly active objective with no
            // battle to enter. The surrounding quest-accept transaction owns
            // rollback, so a later placement/add/commit failure restores this
            // cleared anchor from the captured world snapshot.
            _world_map_data_context.RemoveEncounterAnchorById(anchorId);
        }

        Vector2I center =
            _settlement_entry_active
            && _grid_system.IsCellInsideWorld(_settlement_entry_target_coord)
                ? _settlement_entry_target_coord
                : _player_coord;
        bool centerAllowed = startingArea.Allows(
            center,
            encounterProfileId,
            encounterGrowthStage
        );
        Func<Vector2I, bool> isCandidateAvailable = candidate =>
            candidate != _player_coord
            && startingArea.Allows(candidate, encounterProfileId, encounterGrowthStage)
            && _grid_system.GetOccupantRoot(candidate).Length == 0
            && _world_map_data_context.IsEncounterPlacementCoordAvailable(candidate);
        Vector2I encounterCoord;
        bool foundCoord = centerAllowed
            ? QuestAcceptEncounterPlacement.TryFindAvailableCoord(
                _grid_system,
                center,
                isCandidateAvailable,
                out encounterCoord
            )
            : QuestAcceptEncounterPlacement.TryFindAvailableCoordOutsideBounds(
                _grid_system,
                center,
                startingArea.Bounds,
                isCandidateAvailable,
                out encounterCoord
            );
        if (!foundCoord)
        {
            return QuestAcceptEncounterSpawnResult.Failure(
                "没有符合出生区域挑战等级限制的任务遭遇空格。"
            );
        }

        var encounterAnchor = new EncounterAnchorData
        {
            entity_id = anchorId,
            display_name = encounterDisplayName.Trim(),
            world_coord = encounterCoord,
            faction_id = "hostile",
            region_tag = "",
            vision_range = 1,
            is_cleared = false,
            encounter_kind = EncounterAnchorData.ToStringName(EncounterAnchorKind.Single),
            encounter_profile_id = encounterProfileId,
            growth_stage = encounterGrowthStage,
            suppressed_until_step = 0,
        };
        return _world_map_data_context.TryAddEncounterAnchor(encounterAnchor)
            ? QuestAcceptEncounterSpawnResult.AddedAnchor(anchorId, encounterCoord)
            : QuestAcceptEncounterSpawnResult.Failure("任务遭遇锚点添加失败。");
    }

    void IGameRuntimeQuestCommandPort.RemoveQuestAcceptEncounter(
        StringName encounterAnchorId
    )
    {
        if (encounterAnchorId != null && !encounterAnchorId.IsEmpty)
            _world_map_data_context.RemoveEncounterAnchorById(encounterAnchorId);
    }

    bool IGameRuntimeQuestCommandPort.HasQuestAcceptEncounters(StringName questId)
    {
        if (questId == null || questId.IsEmpty)
            return false;
        IReadOnlyList<EncounterAnchorData> anchors = GetActiveWorldRuntimeData()?.EncounterAnchors;
        if (anchors == null || anchors.Count == 0)
            return false;
        for (int index = 0; index < anchors.Count; index++)
        {
            EncounterAnchorData anchor = anchors[index];
            if (
                anchor != null
                && QuestAcceptEncounterPlacement.IsAnchorForQuest(anchor.entity_id, questId)
            )
                return true;
        }
        return false;
    }

    int IGameRuntimeQuestCommandPort.RemoveAllQuestAcceptEncounters(StringName questId)
    {
        if (questId == null || questId.IsEmpty)
            return 0;
        IReadOnlyList<EncounterAnchorData> anchors = GetActiveWorldRuntimeData()?.EncounterAnchors;
        if (anchors == null || anchors.Count == 0)
            return 0;
        List<StringName> anchorIdsToRemove = null;
        for (int index = 0; index < anchors.Count; index++)
        {
            EncounterAnchorData anchor = anchors[index];
            if (
                anchor != null
                && QuestAcceptEncounterPlacement.IsAnchorForQuest(anchor.entity_id, questId)
            )
            {
                anchorIdsToRemove ??= new List<StringName>();
                anchorIdsToRemove.Add(anchor.entity_id);
            }
        }
        if (anchorIdsToRemove == null)
            return 0;
        for (int index = 0; index < anchorIdsToRemove.Count; index++)
            _world_map_data_context.RemoveEncounterAnchorById(anchorIdsToRemove[index]);
        return anchorIdsToRemove.Count;
    }

    RuntimeCommitResult IGameRuntimeQuestCommandPort.CommitQuestTransaction(
        RuntimeTransaction transaction,
        StringName reason
    ) => CommitRuntimeTransaction(transaction, reason);

    void IGameRuntimeQuestCommandPort.RollbackQuestTransaction(
        RuntimeTransaction transaction,
        RuntimeTransactionRollbackState rollbackState
    ) => transaction?.Rollback(this, rollbackState);

    QuestProgressApplyResultData IGameRuntimeQuestCommandPort.ApplyDirectQuestProgressAndSyncParty(
        StringName questId,
        StringName objectiveId,
        int progressDelta,
        QuestProgressCommandPayloadData progressPayload
    )
    {
        CharacterManagementModule characterManagement = _character_management;
        if (characterManagement == null)
            return new QuestProgressApplyResultData();
        QuestProgressApplyResultData summary =
            characterManagement.ApplyDirectQuestProgressTyped(
                questId,
                objectiveId,
                Mathf.Max(progressDelta, 0),
                progressPayload.WorldStep,
                progressPayload.HasTargetValue,
                progressPayload.TargetValue,
                progressPayload.BuildContextData()
            );
        SetPartyState(characterManagement.GetPartyState());
        return summary;
    }

    bool IGameRuntimeQuestCommandPort.CompleteQuestAndSyncParty(StringName questId)
    {
        CharacterManagementModule characterManagement = _character_management;
        if (characterManagement == null)
            return false;
        bool completed = characterManagement.CompleteQuest(questId, GetWorldStep());
        if (completed)
            SetPartyState(characterManagement.GetPartyState());
        return completed;
    }

    QuestSubmitItemResultData IGameRuntimeQuestCommandPort.SubmitItemObjectiveAndSyncParty(
        StringName questId,
        StringName objectiveId
    )
    {
        CharacterManagementModule characterManagement = _character_management;
        if (characterManagement == null)
            return QuestSubmitItemResultData.Failed("runtime_unavailable");
        QuestSubmitItemResultData result = characterManagement.SubmitItemObjectiveTyped(
            questId,
            objectiveId,
            GetWorldStep()
        );
        if (result.Ok)
            SetPartyState(characterManagement.GetPartyState());
        return result;
    }

    QuestClaimResultData IGameRuntimeQuestCommandPort.ClaimQuestRewardAndSyncParty(
        StringName questId
    )
    {
        CharacterManagementModule characterManagement = _character_management;
        if (characterManagement == null)
            return QuestClaimResultData.Failed("runtime_unavailable");
        QuestClaimResultData result = characterManagement.ClaimQuestRewardTyped(
            questId,
            GetWorldStep(),
            _world_map_data_context?.RootRuntimeData?.UniqueEquipmentPool,
            itemId => CanAcquireWorldUniqueEquipment(itemId)
        );
        if (result.Ok)
            SetPartyState(characterManagement.GetPartyState());
        return result;
    }

    Error IGameRuntimeQuestCommandPort.PersistQuestPartyState() =>
        (Error)PersistPartyStateInternal();

    void IGameRuntimeQuestCommandPort.UpdateStatus(string message) =>
        UpdateStatusInternal(message, WorldNotificationKind.Quest);
}

internal static class QuestAcceptEncounterPlacement
{
    private const int MaxPlacementRadius = 8;

    private readonly struct BoundaryAnchorCandidate
    {
        internal readonly Vector2I Coord;
        internal readonly int Distance;
        internal readonly int Priority;

        internal BoundaryAnchorCandidate(Vector2I coord, int distance, int priority)
        {
            Coord = coord;
            Distance = distance;
            Priority = priority;
        }
    }

    internal static StringName BuildStableAnchorId(StringName questId) =>
        QuestEncounterIdentity.BuildStableAnchorId(questId);

    internal static StringName BuildAnchorId(
        StringName questId,
        StringName objectiveId,
        int bindingIndex
    )
    {
        StringName baseAnchorId = BuildStableAnchorId(questId);
        if (baseAnchorId == null || baseAnchorId.IsEmpty || bindingIndex <= 0)
            return baseAnchorId;
        string suffix =
            objectiveId != null && !objectiveId.IsEmpty
                ? objectiveId.ToString()
                : bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new StringName($"{baseAnchorId}_{suffix}");
    }

    internal static bool IsAnchorForQuest(StringName anchorId, StringName questId)
    {
        if (anchorId == null || anchorId.IsEmpty || questId == null || questId.IsEmpty)
            return false;
        StringName baseAnchorId = BuildStableAnchorId(questId);
        if (anchorId == baseAnchorId)
            return true;
        string anchorText = anchorId.ToString();
        string prefix = $"{baseAnchorId}_";
        return anchorText.StartsWith(prefix, StringComparison.Ordinal)
            && anchorText.Length > prefix.Length;
    }

    internal static bool TryFindAvailableCoord(
        WorldMapGridSystem gridSystem,
        Vector2I center,
        Func<Vector2I, bool> isAvailable,
        out Vector2I result,
        int maxPlacementRadius = MaxPlacementRadius
    )
    {
        result = new Vector2I(-1, -1);
        if (gridSystem == null || isAvailable == null)
            return false;

        for (int radius = 1; radius <= maxPlacementRadius; radius++)
        {
            int minX = center.X - radius;
            int maxX = center.X + radius;
            int minY = center.Y - radius;
            int maxY = center.Y + radius;
            if (
                TryCandidate(
                    gridSystem,
                    isAvailable,
                    new Vector2I(center.X, maxY),
                    out result
                )
            )
                return true;
            for (int offset = 1; offset <= radius; offset++)
            {
                if (
                    TryCandidate(
                        gridSystem,
                        isAvailable,
                        new Vector2I(center.X - offset, maxY),
                        out result
                    )
                )
                    return true;
                if (
                    TryCandidate(
                        gridSystem,
                        isAvailable,
                        new Vector2I(center.X + offset, maxY),
                        out result
                    )
                )
                    return true;
            }
            if (
                TryCandidate(
                    gridSystem,
                    isAvailable,
                    new Vector2I(center.X, minY),
                    out result
                )
            )
                return true;
            for (int offset = 1; offset <= radius; offset++)
            {
                if (
                    TryCandidate(
                        gridSystem,
                        isAvailable,
                        new Vector2I(center.X - offset, minY),
                        out result
                    )
                )
                    return true;
                if (
                    TryCandidate(
                        gridSystem,
                        isAvailable,
                        new Vector2I(center.X + offset, minY),
                        out result
                    )
                )
                    return true;
            }
            for (int y = minY + 1; y < maxY; y++)
            {
                if (TryCandidate(gridSystem, isAvailable, new Vector2I(minX, y), out result))
                    return true;
                if (
                    maxX != minX
                    && TryCandidate(
                        gridSystem,
                        isAvailable,
                        new Vector2I(maxX, y),
                        out result
                    )
                )
                    return true;
            }
        }
        return false;
    }

    internal static bool TryFindAvailableCoordOutsideBounds(
        WorldMapGridSystem gridSystem,
        Vector2I center,
        Rect2I excludedBounds,
        Func<Vector2I, bool> isAvailable,
        out Vector2I result,
        int maxPlacementRadius = MaxPlacementRadius
    )
    {
        result = new Vector2I(-1, -1);
        if (gridSystem == null || isAvailable == null)
            return false;
        if (excludedBounds.Size.X <= 0 || excludedBounds.Size.Y <= 0)
            return TryFindAvailableCoord(gridSystem, center, isAvailable, out result, maxPlacementRadius);

        int radiusLimit = Math.Max(maxPlacementRadius, 0);
        int clampedX = Math.Clamp(center.X, excludedBounds.Position.X, excludedBounds.End.X - 1);
        int clampedY = Math.Clamp(center.Y, excludedBounds.Position.Y, excludedBounds.End.Y - 1);

        var anchors = new BoundaryAnchorCandidate[4]
        {
            new(
                new Vector2I(clampedX, excludedBounds.End.Y),
                Math.Abs(excludedBounds.End.Y - center.Y),
                0
            ),
            new(
                new Vector2I(clampedX, excludedBounds.Position.Y - 1),
                Math.Abs(center.Y - (excludedBounds.Position.Y - 1)),
                1
            ),
            new(
                new Vector2I(excludedBounds.Position.X - 1, clampedY),
                Math.Abs(center.X - (excludedBounds.Position.X - 1)),
                2
            ),
            new(
                new Vector2I(excludedBounds.End.X, clampedY),
                Math.Abs(excludedBounds.End.X - center.X),
                3
            ),
        };
        for (int i = 1; i < anchors.Length; i++)
        {
            BoundaryAnchorCandidate current = anchors[i];
            int j = i - 1;
            while (
                j >= 0
                && (
                    anchors[j].Distance > current.Distance
                    || (
                        anchors[j].Distance == current.Distance
                        && anchors[j].Priority > current.Priority
                    )
                )
            )
            {
                anchors[j + 1] = anchors[j];
                j--;
            }
            anchors[j + 1] = current;
        }

        Vector2I worldSize = gridSystem.GetWorldSizeCells();
        for (int i = 0; i < anchors.Length; i++)
        {
            Vector2I anchor = anchors[i].Coord;
            if (
                anchor.X + radiusLimit < 0
                || anchor.X - radiusLimit >= worldSize.X
                || anchor.Y + radiusLimit < 0
                || anchor.Y - radiusLimit >= worldSize.Y
            )
                continue;
            if (
                TryCandidateOutsideBounds(
                    gridSystem,
                    excludedBounds,
                    isAvailable,
                    anchor,
                    out result
                )
            )
                return true;
            for (int radius = 1; radius <= radiusLimit; radius++)
            {
                if (
                    TryFindInRingSkippingBounds(
                        gridSystem,
                        anchor,
                        excludedBounds,
                        isAvailable,
                        radius,
                        out result
                    )
                )
                    return true;
            }
        }

        // Fallback: expand along the entire outer perimeter of excludedBounds when all
        // four nearest boundary neighborhoods are blocked.
        for (int margin = 0; margin <= radiusLimit; margin++)
        {
            int minX = excludedBounds.Position.X - 1 - margin;
            int maxX = excludedBounds.End.X + margin;
            int minY = excludedBounds.Position.Y - 1 - margin;
            int maxY = excludedBounds.End.Y + margin;
            if (TryScanHorizontalEdge(gridSystem, isAvailable, maxY, minX, maxX, center.X, out result))
                return true;
            if (TryScanHorizontalEdge(gridSystem, isAvailable, minY, minX, maxX, center.X, out result))
                return true;
            if (
                TryScanVerticalEdge(
                    gridSystem,
                    isAvailable,
                    minX,
                    minY + 1,
                    maxY - 1,
                    center.Y,
                    out result
                )
            )
                return true;
            if (
                TryScanVerticalEdge(
                    gridSystem,
                    isAvailable,
                    maxX,
                    minY + 1,
                    maxY - 1,
                    center.Y,
                    out result
                )
            )
                return true;
        }

        return false;
    }

    private static bool TryFindInRingSkippingBounds(
        WorldMapGridSystem gridSystem,
        Vector2I center,
        Rect2I excludedBounds,
        Func<Vector2I, bool> isAvailable,
        int radius,
        out Vector2I result
    )
    {
        result = new Vector2I(-1, -1);
        int minX = center.X - radius;
        int maxX = center.X + radius;
        int minY = center.Y - radius;
        int maxY = center.Y + radius;
        if (
            TryCandidateOutsideBounds(
                gridSystem,
                excludedBounds,
                isAvailable,
                new Vector2I(center.X, maxY),
                out result
            )
        )
            return true;
        for (int offset = 1; offset <= radius; offset++)
        {
            if (
                TryCandidateOutsideBounds(
                    gridSystem,
                    excludedBounds,
                    isAvailable,
                    new Vector2I(center.X - offset, maxY),
                    out result
                )
            )
                return true;
            if (
                TryCandidateOutsideBounds(
                    gridSystem,
                    excludedBounds,
                    isAvailable,
                    new Vector2I(center.X + offset, maxY),
                    out result
                )
            )
                return true;
        }
        if (
            TryCandidateOutsideBounds(
                gridSystem,
                excludedBounds,
                isAvailable,
                new Vector2I(center.X, minY),
                out result
            )
        )
            return true;
        for (int offset = 1; offset <= radius; offset++)
        {
            if (
                TryCandidateOutsideBounds(
                    gridSystem,
                    excludedBounds,
                    isAvailable,
                    new Vector2I(center.X - offset, minY),
                    out result
                )
            )
                return true;
            if (
                TryCandidateOutsideBounds(
                    gridSystem,
                    excludedBounds,
                    isAvailable,
                    new Vector2I(center.X + offset, minY),
                    out result
                )
            )
                return true;
        }
        for (int y = minY + 1; y < maxY; y++)
        {
            if (
                TryCandidateOutsideBounds(
                    gridSystem,
                    excludedBounds,
                    isAvailable,
                    new Vector2I(minX, y),
                    out result
                )
            )
                return true;
            if (
                maxX != minX
                && TryCandidateOutsideBounds(
                    gridSystem,
                    excludedBounds,
                    isAvailable,
                    new Vector2I(maxX, y),
                    out result
                )
            )
                return true;
        }
        return false;
    }

    private static bool TryScanHorizontalEdge(
        WorldMapGridSystem gridSystem,
        Func<Vector2I, bool> isAvailable,
        int y,
        int minX,
        int maxX,
        int preferredX,
        out Vector2I result
    )
    {
        result = new Vector2I(-1, -1);
        Vector2I worldSize = gridSystem.GetWorldSizeCells();
        if (y < 0 || y >= worldSize.Y)
            return false;
        int clampedMinX = Math.Max(0, minX);
        int clampedMaxX = Math.Min(worldSize.X - 1, maxX);
        if (clampedMinX > clampedMaxX)
            return false;
        int anchorX = Math.Clamp(preferredX, clampedMinX, clampedMaxX);
        if (TryCandidate(gridSystem, isAvailable, new Vector2I(anchorX, y), out result))
            return true;
        int maxOffset = Math.Max(anchorX - clampedMinX, clampedMaxX - anchorX);
        for (int offset = 1; offset <= maxOffset; offset++)
        {
            int leftX = anchorX - offset;
            if (
                leftX >= clampedMinX
                && TryCandidate(gridSystem, isAvailable, new Vector2I(leftX, y), out result)
            )
                return true;
            int rightX = anchorX + offset;
            if (
                rightX <= clampedMaxX
                && TryCandidate(gridSystem, isAvailable, new Vector2I(rightX, y), out result)
            )
                return true;
        }
        return false;
    }

    private static bool TryScanVerticalEdge(
        WorldMapGridSystem gridSystem,
        Func<Vector2I, bool> isAvailable,
        int x,
        int minY,
        int maxY,
        int preferredY,
        out Vector2I result
    )
    {
        result = new Vector2I(-1, -1);
        Vector2I worldSize = gridSystem.GetWorldSizeCells();
        if (x < 0 || x >= worldSize.X)
            return false;
        int clampedMinY = Math.Max(0, minY);
        int clampedMaxY = Math.Min(worldSize.Y - 1, maxY);
        if (clampedMinY > clampedMaxY)
            return false;
        int anchorY = Math.Clamp(preferredY, clampedMinY, clampedMaxY);
        if (TryCandidate(gridSystem, isAvailable, new Vector2I(x, anchorY), out result))
            return true;
        int maxOffset = Math.Max(anchorY - clampedMinY, clampedMaxY - anchorY);
        for (int offset = 1; offset <= maxOffset; offset++)
        {
            int upY = anchorY - offset;
            if (
                upY >= clampedMinY
                && TryCandidate(gridSystem, isAvailable, new Vector2I(x, upY), out result)
            )
                return true;
            int downY = anchorY + offset;
            if (
                downY <= clampedMaxY
                && TryCandidate(gridSystem, isAvailable, new Vector2I(x, downY), out result)
            )
                return true;
        }
        return false;
    }

    private static bool TryCandidateOutsideBounds(
        WorldMapGridSystem gridSystem,
        Rect2I excludedBounds,
        Func<Vector2I, bool> isAvailable,
        Vector2I candidate,
        out Vector2I result
    )
    {
        if (excludedBounds.HasPoint(candidate))
        {
            result = new Vector2I(-1, -1);
            return false;
        }
        return TryCandidate(gridSystem, isAvailable, candidate, out result);
    }

    private static bool TryCandidate(
        WorldMapGridSystem gridSystem,
        Func<Vector2I, bool> isAvailable,
        Vector2I candidate,
        out Vector2I result
    )
    {
        if (
            gridSystem.IsCellInsideWorld(candidate)
            && gridSystem.IsCellWalkable(candidate)
            && isAvailable(candidate)
        )
        {
            result = candidate;
            return true;
        }
        result = new Vector2I(-1, -1);
        return false;
    }
}
