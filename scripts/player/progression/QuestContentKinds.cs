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
    internal static StringName ToStringName(QuestObjectiveKind kind) =>
        QuestObjectiveContentRules.ToToken(kind);

    internal static QuestObjectiveKind ToObjectiveKind(StringName value) =>
        QuestObjectiveContentRules.FromToken(value?.ToString());

    internal static StringName ToStringName(QuestRewardKind kind) => kind switch
    {
        QuestRewardKind.Gold => "gold",
        QuestRewardKind.Item => "item",
        QuestRewardKind.PendingCharacterReward => "pending_character_reward",
        _ => "",
    };

    internal static QuestRewardKind ToRewardKind(StringName value)
    {
        if (value == new StringName("gold")) return QuestRewardKind.Gold;
        if (value == new StringName("item")) return QuestRewardKind.Item;
        if (value == new StringName("pending_character_reward")) return QuestRewardKind.PendingCharacterReward;
        return QuestRewardKind.Unknown;
    }
}
