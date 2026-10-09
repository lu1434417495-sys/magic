using System.Collections.Generic;
using Godot;

// Registered appearances. Unregistered artwork is a single image with a facing marker.
internal static class BattleUnitFacingArt
{
    internal static IReadOnlyList<StringName> Appearances { get; } = System.Array.AsReadOnly(new StringName[]
    {
        "battle.unit.player.warrior", "battle.unit.player.mage", "battle.unit.player.archer",
        "battle.unit.player.spear_warrior", "battle.unit.player.shield_warrior", "battle.unit.player.warlock",
        "battle.unit.player.assassin", "battle.unit.player.berserker", "battle.unit.player.knight",
        "battle.unit.player.greatsword_warrior",
    });
    internal static IReadOnlyList<string> DirectionSuffixes { get; } = System.Array.AsReadOnly(new[]
        { "front_right", "front_left", "back_left", "back_right" });
    private static readonly IReadOnlyDictionary<StringName, StringName[]> Sets = BuildSets();

    internal static bool TryGetFrames(StringName appearance, out StringName[] frames) =>
        Sets.TryGetValue(appearance, out frames);

    private static IReadOnlyDictionary<StringName, StringName[]> BuildSets()
    {
        var result = new Dictionary<StringName, StringName[]>();
        foreach (StringName id in Appearances)
        {
            var frames = new StringName[DirectionSuffixes.Count];
            for (int direction = 0; direction < frames.Length; direction++)
                frames[direction] = $"{id}.{DirectionSuffixes[direction]}";
            result.Add(id, frames);
            foreach (StringName frame in frames) result.Add(frame, frames);
        }
        return result;
    }
}
