using System;

public enum SkillProgressionEligibility
{
    Eligible = 0,
    Ineligible = 1,
}

// A remaining TU budget uses the same clock as its owning status. -1 is indefinite;
// zero is expired. Temporary refreshes may extend the effect, never this budget.
internal static class SkillProgressionWindow
{
    internal static int Merge(int previous, int incomingDuration, int actualDuration,
        SkillProgressionEligibility eligibility)
    {
        int remaining = previous;
        if (eligibility == SkillProgressionEligibility.Eligible)
            remaining = previous < 0 || incomingDuration < 0
                ? -1 : Math.Max(previous, incomingDuration);
        return actualDuration < 0 ? remaining
            : remaining < 0 ? actualDuration : Math.Min(remaining, actualDuration);
    }

    internal static int Advance(int remaining, int elapsedTu) =>
        remaining < 0 ? -1 : Math.Max(remaining - Math.Max(elapsedTu, 0), 0);
}
