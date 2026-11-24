using Godot;

internal enum QuestRewardKind
{
    Unknown = 0,
    Gold,
    Item,
    PendingCharacterReward,
}

internal static class QuestContentKinds
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName RewardGold = "gold";
    private static readonly StringName RewardItem = "item";
    private static readonly StringName RewardPendingCharacterReward = "pending_character_reward";

    internal static StringName ToStringName(QuestObjectiveKind kind) =>
        QuestObjectiveContentRules.ToToken(kind);

    internal static QuestObjectiveKind ToObjectiveKind(StringName value) =>
        QuestObjectiveContentRules.FromToken(value?.ToString());

    internal static StringName ToStringName(QuestRewardKind kind) => kind switch
    {
        QuestRewardKind.Gold => RewardGold,
        QuestRewardKind.Item => RewardItem,
        QuestRewardKind.PendingCharacterReward => RewardPendingCharacterReward,
        _ => EmptyStringName,
    };

    internal static QuestRewardKind ToRewardKind(StringName value)
    {
        if (value == RewardGold)
            return QuestRewardKind.Gold;
        if (value == RewardItem)
            return QuestRewardKind.Item;
        if (value == RewardPendingCharacterReward)
            return QuestRewardKind.PendingCharacterReward;
        return QuestRewardKind.Unknown;
    }
}
