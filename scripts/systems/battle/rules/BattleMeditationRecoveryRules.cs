using System;

internal static class BattleMeditationRecoveryRules
{
    private const int IntervalTu = 100;
    private const int UnitsPerMp = 10_000;

    internal static void Initialize(BattleUnitState unit, int nowTu)
    {
        if (unit.PracticeState.Header.MeditationRecoveryPercent > 0)
            unit.PracticeState.Values.NextMeditationRecoveryAtTu = (long)nowTu + IntervalTu;
    }

    internal static bool HasMissingMp(BattleUnitState unit) =>
        unit.PracticeState.Header.MeditationRecoveryPercent > 0
        && unit.GetCurrentMp() < GetEffectiveMpMax(unit);

    internal static bool ApplyDueRecovery(BattleUnitState unit, int nowTu)
    {
        int recoveryPercent = unit.PracticeState.Header.MeditationRecoveryPercent;
        if (recoveryPercent <= 0)
            return false;

        ref BattlePracticeMutableValues values = ref unit.PracticeState.Values;
        long due = values.NextMeditationRecoveryAtTu;
        if (due == 0)
        {
            Initialize(unit, nowTu);
            return false;
        }
        if (due > nowTu)
            return false;

        long pulses = (nowTu - due) / IntervalTu + 1;
        values.NextMeditationRecoveryAtTu = due + pulses * IntervalTu;
        int maximum = GetEffectiveMpMax(unit);
        int before = unit.GetCurrentMp();
        int mp = before;
        // 1% of max MP times the authored recovery percentage, before the waterline multiplier.
        long baseUnits = Math.Clamp(
            (long)maximum * recoveryPercent, UnitsPerMp, (long)int.MaxValue * UnitsPerMp);
        while (pulses-- > 0 && mp < maximum)
        {
            long waterline = (long)mp * 100;
            int multiplier = waterline > (long)maximum * 90 ? 3
                : waterline > (long)maximum * 50 ? 2
                : 1;
            long recovery = baseUnits * multiplier + values.MeditationRecoveryRemainder;
            mp += (int)Math.Min(maximum - (long)mp, recovery / UnitsPerMp);
            values.MeditationRecoveryRemainder = (int)(recovery % UnitsPerMp);
        }

        if (mp >= maximum)
            values.MeditationRecoveryRemainder = 0;
        if (mp == before)
            return false;
        unit.SetCurrentMp(mp);
        return true;
    }

    private static int GetEffectiveMpMax(BattleUnitState unit) =>
        unit.attribute_snapshot?.GetValue(AttributeService.MP_MAX) ?? 0;
}
