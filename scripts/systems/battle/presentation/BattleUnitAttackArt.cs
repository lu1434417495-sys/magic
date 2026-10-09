using System.Collections.Generic;
using Godot;

internal enum BattleUnitAttackPose
{
    Guard,
    Raise,
    Backswing,
    Swing,
    Contact,
    FollowThrough,
    Retract,
    Recover,
    ReturnGuard,
}

// Authored appearance sets only. An unsupported appearance keeps its own standing artwork.
internal static class BattleUnitAttackArt
{
    private static readonly IReadOnlyDictionary<StringName, StringName[][]> Sets = BuildSets();

    internal static bool TryGetFrames(StringName appearance, BattleFacing facing, out StringName[] frames)
    {
        frames = null;
        if (!Sets.TryGetValue(appearance, out StringName[][] directions)) return false;
        frames = directions[(int)facing];
        return true;
    }

    private static IReadOnlyDictionary<StringName, StringName[][]> BuildSets()
    {
        var result = new Dictionary<StringName, StringName[][]>();
        foreach (StringName appearance in BattleUnitFacingArt.Appearances)
        {
            var poses = new StringName[BattleUnitFacingArt.DirectionSuffixes.Count][];
            for (int direction = 0; direction < poses.Length; direction++)
            {
                poses[direction] = new StringName[9];
                for (int pose = 0; pose < poses[direction].Length; pose++)
                    poses[direction][pose] = $"{appearance}.attack.{BattleUnitFacingArt.DirectionSuffixes[direction]}.{pose:00}";
            }
            result.Add(appearance, poses);
            foreach (string direction in BattleUnitFacingArt.DirectionSuffixes)
                result.Add($"{appearance}.{direction}", poses);
        }
        return result;
    }
}
