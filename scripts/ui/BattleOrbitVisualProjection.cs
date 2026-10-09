using System;
using System.Collections.Generic;

internal sealed record BattleOrbitVisualSnapshot(int Count, string ProfileId);

internal static class BattleOrbitVisualProjection
{
    internal static BattleOrbitVisualSnapshot Capture(IReadOnlyList<BattleStatusVisualSnapshot> statuses,
        BattleAnimationProfiles profiles)
    {
        foreach (var status in statuses ?? Array.Empty<BattleStatusVisualSnapshot>())
            if (status.Count > 0 && profiles.OrbitStatusProfiles.TryGetValue(status.StatusId.ToString(), out string profile))
                return new(status.Count, profile);
        return null;
    }
}
