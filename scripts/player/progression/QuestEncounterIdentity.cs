using Godot;

internal static class QuestEncounterIdentity
{
    internal static StringName BuildStableAnchorId(StringName questId) =>
        questId == "" ? new StringName("") : new StringName($"quest_{questId}_encounter");
}
