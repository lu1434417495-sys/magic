using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Godot;

internal enum QuestAcceptRequirementKind
{
    Unknown = 0,
    QuestCompleted,
    QuestActive,
    QuestNotCompleted,
    ActivePartyMembersMin,
}
public sealed class QuestAcceptRequirementDefinition
{
    public QuestAcceptRequirementDefinition(
        StringName requirementType,
        StringName questId,
        int count = 0
    )
    {
        RequirementType = requirementType;
        QuestId = questId;
        Count = count;
        RequirementKind = QuestDefinition.ToAcceptRequirementKind(requirementType);
    }

    public StringName RequirementType { get; }
    public StringName QuestId { get; }
    public int Count { get; }
    internal QuestAcceptRequirementKind RequirementKind { get; }
}

public sealed class QuestObjectiveDefinition
{
    public QuestObjectiveDefinition(
        StringName objectiveId,
        StringName objectiveType,
        StringName targetId,
        int targetValue,
        StringName encounterProfileId = default,
        string encounterDisplayName = "",
        int encounterGrowthStage = 0
    )
    {
        ObjectiveId = objectiveId;
        ObjectiveType = objectiveType;
        TargetId = targetId;
        TargetValue = targetValue;
        EncounterProfileId = encounterProfileId ?? new StringName("");
        EncounterDisplayName = IdentityDefinitionProjection.CopyString(
            encounterDisplayName,
            "QuestObjectiveDefinition.EncounterDisplayName"
        );
        EncounterGrowthStage = encounterGrowthStage;
        ObjectiveKind = QuestObjectiveContentRules.FromToken(objectiveType?.ToString());
    }

    public StringName ObjectiveId { get; }
    public StringName ObjectiveType { get; }
    public StringName TargetId { get; }
    public int TargetValue { get; }
    public StringName EncounterProfileId { get; }
    public string EncounterDisplayName { get; }
    public int EncounterGrowthStage { get; }
    internal QuestObjectiveKind ObjectiveKind { get; }
}

public sealed class QuestPendingRewardEntryDefinition
{
    public QuestPendingRewardEntryDefinition(
        StringName entryType,
        StringName targetId,
        int amount
    )
    {
        EntryType = entryType;
        TargetId = targetId;
        Amount = amount;
        EntryKind = PendingCharacterRewardContentRules.ToEntryKind(entryType);
    }

    public StringName EntryType { get; }
    public StringName TargetId { get; }
    public int Amount { get; }
    internal PendingCharacterRewardEntryKind EntryKind { get; }
}

public sealed class QuestRewardDefinition
{
    public QuestRewardDefinition(
        StringName rewardType,
        int goldAmount,
        StringName itemId,
        int itemQuantity,
        StringName pendingRewardMemberId,
        IReadOnlyList<QuestPendingRewardEntryDefinition> pendingRewardEntries
    )
    {
        RewardType = rewardType;
        GoldAmount = goldAmount;
        ItemId = itemId;
        ItemQuantity = itemQuantity;
        PendingRewardMemberId = pendingRewardMemberId;
        PendingRewardEntries = IdentityDefinitionProjection.FreezeList(
            pendingRewardEntries,
            "QuestRewardDefinition.PendingRewardEntries"
        );
        RewardKind = QuestContentKinds.ToRewardKind(rewardType);
    }

    public StringName RewardType { get; }
    public int GoldAmount { get; }
    public StringName ItemId { get; }
    public int ItemQuantity { get; }
    public StringName PendingRewardMemberId { get; }
    public IReadOnlyList<QuestPendingRewardEntryDefinition> PendingRewardEntries { get; }
    internal QuestRewardKind RewardKind { get; }
}

public sealed class QuestDefinition
{
    private static readonly StringName TagTutorial = "tutorial";
    private static readonly StringName TagMainStory = "main_story";
    private static readonly StringName AcceptRequirementQuestCompleted = "quest_completed";
    private static readonly StringName AcceptRequirementQuestActive = "quest_active";
    private static readonly StringName AcceptRequirementQuestNotCompleted = "quest_not_completed";
    private static readonly StringName AcceptRequirementActivePartyMembersMin =
        "active_party_members_min";
    public QuestDefinition(
        StringName questId,
        string displayName,
        string description,
        StringName providerInteractionId,
        IReadOnlyList<StringName> tags,
        IReadOnlyList<QuestAcceptRequirementDefinition> acceptRequirements,
        IReadOnlyList<QuestObjectiveDefinition> objectives,
        IReadOnlyList<QuestRewardDefinition> rewards,
        bool isRepeatable,
        StringName providerKind,
        IReadOnlyList<StringName> listingChannels,
        string acceptDialogueText,
        string acceptFeedbackSuccess,
        string acceptFeedbackFailure,
        string acceptConfirmationText,
        int dangerTierOverride = 0,
        IReadOnlyList<StringName> listingSettlementIds = null,
        bool canRestartAfterFailure = false,
        IReadOnlyList<StringName> listingWorldIds = null
    )
    {
        QuestId = questId;
        DisplayName = IdentityDefinitionProjection.CopyString(
            displayName,
            "QuestDefinition.DisplayName"
        );
        Description = IdentityDefinitionProjection.CopyString(
            description,
            "QuestDefinition.Description"
        );
        ProviderInteractionId = providerInteractionId;
        Tags = IdentityDefinitionProjection.FreezeList(tags, "QuestDefinition.Tags");
        bool canAbandon = true;
        for (int index = 0; index < Tags.Count; index++)
        {
            StringName tag = Tags[index];
            if (tag == TagTutorial || tag == TagMainStory)
            {
                canAbandon = false;
                break;
            }
        }
        CanAbandon = canAbandon;
        AcceptRequirements = IdentityDefinitionProjection.FreezeList(
            acceptRequirements,
            "QuestDefinition.AcceptRequirements"
        );
        Objectives = IdentityDefinitionProjection.FreezeList(
            objectives,
            "QuestDefinition.Objectives"
        );
        Rewards = IdentityDefinitionProjection.FreezeList(rewards, "QuestDefinition.Rewards");
        IsRepeatable = isRepeatable;
        ProviderKind = providerKind;
        ListingChannels = IdentityDefinitionProjection.FreezeList(
            listingChannels,
            "QuestDefinition.ListingChannels"
        );
        AcceptDialogueText = IdentityDefinitionProjection.CopyString(
            acceptDialogueText,
            "QuestDefinition.AcceptDialogueText"
        );
        AcceptFeedbackSuccess = IdentityDefinitionProjection.CopyString(
            acceptFeedbackSuccess,
            "QuestDefinition.AcceptFeedbackSuccess"
        );
        AcceptFeedbackFailure = IdentityDefinitionProjection.CopyString(
            acceptFeedbackFailure,
            "QuestDefinition.AcceptFeedbackFailure"
        );
        AcceptConfirmationText = IdentityDefinitionProjection.CopyString(
            acceptConfirmationText,
            "QuestDefinition.AcceptConfirmationText"
        );
        if (dangerTierOverride < 0 || dangerTierOverride > 5)
        {
            throw new InvalidDataException(
                $"QuestDefinition {questId} danger_tier_override must be within 0..5."
            );
        }
        DangerTierOverride = dangerTierOverride;
        ListingWorldIds = IdentityDefinitionProjection.FreezeList(
            listingWorldIds ?? System.Array.Empty<StringName>(),
            "QuestDefinition.ListingWorldIds"
        );
        ListingSettlementIds = IdentityDefinitionProjection.FreezeList(
            listingSettlementIds ?? System.Array.Empty<StringName>(),
            "QuestDefinition.ListingSettlementIds"
        );
        CanRestartAfterFailure = canRestartAfterFailure;
    }

    public StringName QuestId { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public StringName ProviderInteractionId { get; }
    public IReadOnlyList<StringName> Tags { get; }
    public IReadOnlyList<QuestAcceptRequirementDefinition> AcceptRequirements { get; }
    public IReadOnlyList<QuestObjectiveDefinition> Objectives { get; }
    public IReadOnlyList<QuestRewardDefinition> Rewards { get; }
    public bool IsRepeatable { get; }
    public StringName ProviderKind { get; }
    public IReadOnlyList<StringName> ListingChannels { get; }
    public string AcceptDialogueText { get; }
    public string AcceptFeedbackSuccess { get; }
    public string AcceptFeedbackFailure { get; }
    public string AcceptConfirmationText { get; }
    public int DangerTierOverride { get; }
    public IReadOnlyList<StringName> ListingWorldIds { get; }
    public IReadOnlyList<StringName> ListingSettlementIds { get; }
    public bool CanRestartAfterFailure { get; }
    public bool CanAbandon { get; }

    internal static QuestDefinition FromImport(QuestImportModel source, string path)
    {
        string rootPath = NormalizePath(path);
        if (source == null)
            throw new InvalidDataException($"Content value at '{rootPath}' must not be null.");
        StringName questId = new(source.QuestId);
        StringName providerInteractionId = new(source.ProviderInteractionId);
        StringName providerKind = new(source.ProviderKind);
        RequireNonEmpty(questId, $"{rootPath}.quest_id");
        RequireNonBlankString(source.DisplayName, $"{rootPath}.display_name");
        RequireString(source.Description, $"{rootPath}.description");
        RequireNonEmpty(
            providerInteractionId,
            $"{rootPath}.provider_interaction_id"
        );
        RequireNonEmpty(providerKind, $"{rootPath}.provider_kind");
        QuestFailurePolicyKind failurePolicy = QuestFailurePolicyRules.ToKind(
            new StringName(source.FailurePolicy)
        );
        if (failurePolicy == QuestFailurePolicyKind.Unknown)
        {
            throw new InvalidDataException(
                $"Content value at '{rootPath}.failure_policy' must be terminal or restartable."
            );
        }
        RequireString(source.AcceptDialogueText, $"{rootPath}.accept_dialogue_text");
        RequireString(
            source.AcceptFeedbackSuccess,
            $"{rootPath}.accept_feedback_success"
        );
        RequireString(
            source.AcceptFeedbackFailure,
            $"{rootPath}.accept_feedback_failure"
        );
        RequireString(
            source.AcceptConfirmationText,
            $"{rootPath}.accept_confirmation_text"
        );

        IReadOnlyList<StringName> tags = CopyImportNames(source.Tags, $"{rootPath}.tags");
        IReadOnlyList<StringName> listingChannels =
            CopyImportNames(source.ListingChannels, $"{rootPath}.listing_channels");
        if (listingChannels.Count == 0)
        {
            throw new InvalidDataException(
                $"Content collection at '{rootPath}.listing_channels' must not be empty."
            );
        }
        for (int index = 0; index < listingChannels.Count; index++)
            RequireNonEmpty(listingChannels[index], $"{rootPath}.listing_channels[{index}]");

        IReadOnlyList<StringName> listingSettlementIds =
            CopyImportNames(
                source.ListingSettlementIds,
                $"{rootPath}.listing_settlement_ids"
            );
        for (int index = 0; index < listingSettlementIds.Count; index++)
            RequireNonEmpty(
                listingSettlementIds[index],
                $"{rootPath}.listing_settlement_ids[{index}]"
            );

        IReadOnlyList<StringName> listingWorldIds =
            CopyImportNames(source.ListingWorldIds, $"{rootPath}.listing_world_ids");
        for (int index = 0; index < listingWorldIds.Count; index++)
            RequireNonEmpty(
                listingWorldIds[index],
                $"{rootPath}.listing_world_ids[{index}]"
            );

        EnsureCollection(source.AcceptRequirements, $"{rootPath}.accept_requirements");
        EnsureCollection(source.Objectives, $"{rootPath}.objective_defs");
        EnsureCollection(source.Rewards, $"{rootPath}.reward_entries");

        IReadOnlyList<QuestAcceptRequirementDefinition> acceptRequirements =
            ProjectAcceptRequirements(
                source.AcceptRequirements,
                $"{rootPath}.accept_requirements"
            );
        IReadOnlyList<QuestObjectiveDefinition> objectives = ProjectObjectives(
            source.Objectives,
            $"{rootPath}.objective_defs"
        );
        if (objectives.Count == 0)
        {
            throw new InvalidDataException(
                $"Content collection at '{rootPath}.objective_defs' must not be empty."
            );
        }
        IReadOnlyList<QuestRewardDefinition> rewards = ProjectRewards(
            source.Rewards,
            $"{rootPath}.reward_entries"
        );

        return new QuestDefinition(
            questId,
            source.DisplayName,
            source.Description,
            providerInteractionId,
            tags,
            acceptRequirements,
            objectives,
            rewards,
            source.IsRepeatable,
            providerKind,
            listingChannels,
            source.AcceptDialogueText,
            source.AcceptFeedbackSuccess,
            source.AcceptFeedbackFailure,
            source.AcceptConfirmationText,
            source.DangerTierOverride,
            listingSettlementIds,
            failurePolicy == QuestFailurePolicyKind.Restartable,
            listingWorldIds
        );
    }

    internal static QuestAcceptRequirementKind ToAcceptRequirementKind(StringName value)
    {
        if (value == AcceptRequirementQuestCompleted)
            return QuestAcceptRequirementKind.QuestCompleted;
        if (value == AcceptRequirementQuestActive)
            return QuestAcceptRequirementKind.QuestActive;
        if (value == AcceptRequirementQuestNotCompleted)
            return QuestAcceptRequirementKind.QuestNotCompleted;
        if (value == AcceptRequirementActivePartyMembersMin)
            return QuestAcceptRequirementKind.ActivePartyMembersMin;
        return QuestAcceptRequirementKind.Unknown;
    }

    private static IReadOnlyList<QuestAcceptRequirementDefinition> ProjectAcceptRequirements(
        IReadOnlyList<QuestAcceptRequirementImportModel> source,
        string path
    )
    {
        EnsureCollection(source, path);
        if (source.Count == 0)
            return System.Array.Empty<QuestAcceptRequirementDefinition>();
        var result = new List<QuestAcceptRequirementDefinition>(source.Count);
        for (int index = 0; index < source.Count; index++)
        {
            QuestAcceptRequirementImportModel entry = source[index];
            if (entry == null)
                throw MissingNested(path, index, nameof(QuestAcceptRequirementImportModel));
            string entryPath = $"{path}[{index}]";
            StringName requirementType = new(entry.RequirementType);
            StringName requiredQuestId = new(entry.QuestId);
            RequireNonEmpty(requirementType, $"{entryPath}.requirement_type");
            QuestAcceptRequirementKind requirementKind = ToAcceptRequirementKind(requirementType);
            if (requirementKind == QuestAcceptRequirementKind.Unknown)
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.requirement_type' has unsupported quest requirement type '{entry.RequirementType}'."
                );
            }
            if (requirementKind == QuestAcceptRequirementKind.ActivePartyMembersMin)
            {
                if (!entry.HasStrictCount || entry.Count.GetValueOrDefault() <= 0)
                {
                    throw new InvalidDataException(
                        $"Content value at '{entryPath}.count' must be a positive Int."
                    );
                }
            }
            else
            {
                RequireNonEmpty(requiredQuestId, $"{entryPath}.quest_id");
            }
            result.Add(
                new QuestAcceptRequirementDefinition(
                    requirementType,
                    requiredQuestId,
                    entry.Count.GetValueOrDefault()
                )
            );
        }
        return new ReadOnlyCollection<QuestAcceptRequirementDefinition>(result);
    }

    private static IReadOnlyList<QuestObjectiveDefinition> ProjectObjectives(
        IReadOnlyList<QuestObjectiveImportModel> source,
        string path
    )
    {
        EnsureCollection(source, path);
        if (source.Count == 0)
            return System.Array.Empty<QuestObjectiveDefinition>();
        var result = new List<QuestObjectiveDefinition>(source.Count);
        var seenObjectiveIds = new HashSet<StringName>();
        bool hasEncounterBinding = false;
        for (int index = 0; index < source.Count; index++)
        {
            QuestObjectiveImportModel entry = source[index];
            if (entry == null)
                throw MissingNested(path, index, nameof(QuestObjectiveImportModel));
            string entryPath = $"{path}[{index}]";
            StringName objectiveId = new(entry.ObjectiveId);
            StringName objectiveType = new(entry.ObjectiveType);
            StringName targetId = new(entry.TargetId);
            StringName encounterProfileId = new(entry.EncounterProfileId);
            RequireNonEmpty(objectiveId, $"{entryPath}.objective_id");
            if (!seenObjectiveIds.Add(objectiveId))
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.objective_id' duplicates objective_id '{entry.ObjectiveId}'."
                );
            }
            RequireNonEmpty(objectiveType, $"{entryPath}.objective_type");
            QuestObjectiveKind objectiveKind = QuestObjectiveContentRules.FromToken(
                entry.ObjectiveType
            );
            if (objectiveKind == QuestObjectiveKind.Unknown)
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.objective_type' has unsupported quest objective type '{entry.ObjectiveType}'."
                );
            }
            if (!entry.HasStrictTargetValue)
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.target_value' must be Int."
                );
            }
            if (entry.TargetValue.GetValueOrDefault() <= 0)
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.target_value' must be positive."
                );
            }
            if (QuestObjectiveContentRules.RequiresTargetId(objectiveKind))
                RequireNonEmpty(targetId, $"{entryPath}.target_id");
            bool hasEncounterProfile = encounterProfileId != "";
            bool hasEncounterDisplayName = !string.IsNullOrWhiteSpace(
                entry.EncounterDisplayName
            );
            if (
                entry.HasEncounterGrowthStage
                && !entry.HasStrictEncounterGrowthStage
            )
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.encounter_growth_stage' must be Int."
                );
            }
            if (
                entry.HasStrictEncounterGrowthStage
                && entry.EncounterGrowthStage.GetValueOrDefault() < 0
            )
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.encounter_growth_stage' must be non-negative."
                );
            }
            if (hasEncounterProfile != hasEncounterDisplayName)
            {
                throw new InvalidDataException(
                    $"Content values at '{entryPath}.encounter_profile_id' and '{entryPath}.encounter_display_name' must be configured together."
                );
            }
            if (entry.HasEncounterGrowthStage && !hasEncounterProfile)
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.encounter_growth_stage' requires an encounter binding."
                );
            }
            if (
                hasEncounterProfile
                && !QuestObjectiveContentRules.SupportsEncounterBinding(objectiveKind)
            )
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.encounter_profile_id' is only supported for encounter-bound combat objectives."
                );
            }
            if (hasEncounterProfile && hasEncounterBinding)
            {
                throw new InvalidDataException(
                    $"Content collection at '{path}' may contain at most one encounter binding."
                );
            }
            if (QuestObjectiveContentRules.RequiresEncounterAnchor(objectiveKind))
            {
                if (!hasEncounterProfile)
                {
                    throw new InvalidDataException(
                        $"Content value at '{entryPath}.encounter_profile_id' is required for {entry.ObjectiveType}."
                    );
                }
                if (targetId != encounterProfileId)
                {
                    throw new InvalidDataException(
                        $"Content value at '{entryPath}.target_id' must match encounter_profile_id for {entry.ObjectiveType}."
                    );
                }
                if (
                    entry.TargetValue.GetValueOrDefault()
                    != QuestObjectiveContentRules.EncounterAnchorTargetValue
                )
                {
                    throw new InvalidDataException(
                        $"Content value at '{entryPath}.target_value' must be {QuestObjectiveContentRules.EncounterAnchorTargetValue} for {entry.ObjectiveType}."
                    );
                }
            }
            hasEncounterBinding |= hasEncounterProfile;
            result.Add(
                new QuestObjectiveDefinition(
                    objectiveId,
                    objectiveType,
                    targetId,
                    entry.TargetValue.GetValueOrDefault(),
                    encounterProfileId,
                    entry.EncounterDisplayName,
                    entry.EncounterGrowthStage.GetValueOrDefault()
                )
            );
        }
        return new ReadOnlyCollection<QuestObjectiveDefinition>(result);
    }

    private static IReadOnlyList<QuestRewardDefinition> ProjectRewards(
        IReadOnlyList<QuestRewardImportModel> source,
        string path
    )
    {
        EnsureCollection(source, path);
        if (source.Count == 0)
            return System.Array.Empty<QuestRewardDefinition>();
        var result = new List<QuestRewardDefinition>(source.Count);
        for (int index = 0; index < source.Count; index++)
        {
            QuestRewardImportModel entry = source[index];
            if (entry == null)
                throw MissingNested(path, index, nameof(QuestRewardImportModel));
            string entryPath = $"{path}[{index}]";
            StringName rewardType = new(entry.RewardType);
            RequireNonEmpty(rewardType, $"{entryPath}.reward_type");
            QuestRewardKind rewardKind = QuestContentKinds.ToRewardKind(rewardType);
            if (rewardKind == QuestRewardKind.Unknown)
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.reward_type' has unsupported quest reward type '{entry.RewardType}'."
                );
            }

            int goldAmount = 0;
            StringName itemId = "";
            int itemQuantity = 0;
            StringName pendingMemberId = "";
            IReadOnlyList<QuestPendingRewardEntryDefinition> pendingEntries =
                System.Array.Empty<QuestPendingRewardEntryDefinition>();
            if (rewardKind == QuestRewardKind.Gold)
            {
                if (!entry.HasStrictGoldAmount)
                    throw new InvalidDataException($"Content value at '{entryPath}.amount' must be Int.");
                if (entry.GoldAmount.GetValueOrDefault() <= 0)
                    throw new InvalidDataException($"Content value at '{entryPath}.amount' must be positive.");
                goldAmount = entry.GoldAmount.GetValueOrDefault();
            }
            else if (rewardKind == QuestRewardKind.Item)
            {
                StringName importItemId = new(entry.ItemId);
                RequireNonEmpty(importItemId, $"{entryPath}.item_id");
                if (!entry.HasStrictItemQuantity)
                    throw new InvalidDataException($"Content value at '{entryPath}.quantity' must be Int.");
                if (entry.ItemQuantity.GetValueOrDefault() <= 0)
                    throw new InvalidDataException($"Content value at '{entryPath}.quantity' must be positive.");
                itemId = importItemId;
                itemQuantity = entry.ItemQuantity.GetValueOrDefault();
            }
            else
            {
                pendingMemberId = new StringName(entry.PendingRewardMemberId);
                RequireNonEmpty(pendingMemberId, $"{entryPath}.member_id");
                pendingEntries = ProjectPendingRewardEntries(
                    entry.PendingRewardEntries,
                    $"{entryPath}.entries"
                );
                if (pendingEntries.Count == 0)
                {
                    throw new InvalidDataException(
                        $"Content collection at '{entryPath}.entries' must not be empty."
                    );
                }
            }

            result.Add(
                new QuestRewardDefinition(
                    rewardType,
                    goldAmount,
                    itemId,
                    itemQuantity,
                    pendingMemberId,
                    pendingEntries
                )
            );
        }
        return new ReadOnlyCollection<QuestRewardDefinition>(result);
    }

    private static IReadOnlyList<QuestPendingRewardEntryDefinition> ProjectPendingRewardEntries(
        IReadOnlyList<QuestPendingRewardImportModel> source,
        string path
    )
    {
        EnsureCollection(source, path);
        if (source.Count == 0)
            return System.Array.Empty<QuestPendingRewardEntryDefinition>();
        var result = new List<QuestPendingRewardEntryDefinition>(source.Count);
        for (int index = 0; index < source.Count; index++)
        {
            QuestPendingRewardImportModel entry = source[index];
            string entryPath = $"{path}[{index}]";
            if (entry == null || !entry.IsDictionaryEntry)
                throw MissingNested(path, index, "Dictionary");
            StringName entryType = new(entry.EntryType);
            StringName targetId = new(entry.TargetId);
            RequireNonEmpty(entryType, $"{entryPath}.entry_type");
            if (!PendingCharacterRewardContentRules.IsSupportedEntryType(entryType))
            {
                throw new InvalidDataException(
                    $"Content value at '{entryPath}.entry_type' has unsupported pending reward type '{entry.EntryType}'."
                );
            }
            RequireNonEmpty(targetId, $"{entryPath}.target_id");
            if (!entry.HasStrictAmount)
                throw new InvalidDataException($"Content value at '{entryPath}.amount' must be Int.");
            int amount = entry.Amount.GetValueOrDefault();
            PendingCharacterRewardEntryKind entryKind =
                PendingCharacterRewardContentRules.ToEntryKind(entryType);
            if (entryKind == PendingCharacterRewardEntryKind.AttributeDelta)
            {
                if (amount == 0)
                    throw new InvalidDataException($"Content value at '{entryPath}.amount' must not be zero.");
            }
            else if (amount <= 0)
            {
                throw new InvalidDataException($"Content value at '{entryPath}.amount' must be positive.");
            }
            result.Add(
                new QuestPendingRewardEntryDefinition(
                    entryType,
                    targetId,
                    amount
                )
            );
        }
        return new ReadOnlyCollection<QuestPendingRewardEntryDefinition>(result);
    }

    private static IReadOnlyList<StringName> CopyImportNames(
        IReadOnlyList<string> source,
        string path
    )
    {
        EnsureCollection(source, path);
        if (source.Count == 0)
            return System.Array.Empty<StringName>();
        var result = new List<StringName>(source.Count);
        for (int index = 0; index < source.Count; index++)
        {
            string value = source[index];
            if (value == null)
                throw new InvalidDataException($"Content string at '{path}[{index}]' must not be null.");
            result.Add(new StringName(value));
        }
        return new ReadOnlyCollection<StringName>(result);
    }

    private static void EnsureCollection(object source, string path)
    {
        if (source == null)
            throw new InvalidDataException($"Content collection at '{path}' must not be null.");
    }

    private static void RequireNonEmpty(StringName value, string path)
    {
        if (value == "")
            throw new InvalidDataException($"Content StringName at '{path}' must not be empty.");
    }

    private static string RequireNonBlankString(string value, string path)
    {
        RequireString(value, path);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException($"Content string at '{path}' must not be blank.");
        return value;
    }

    private static string RequireString(string value, string path) =>
        value
        ?? throw new InvalidDataException($"Content string at '{path}' must not be null.");

    private static InvalidDataException MissingNested(
        string path,
        int index,
        string expectedType
    ) =>
        new(
            $"Content value at '{path}[{index}]' must be a non-null {expectedType}."
        );

    private static string NormalizePath(string path) =>
        string.IsNullOrWhiteSpace(path) ? "$" : path;
}
