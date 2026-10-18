using System;

public static class EquipmentHealingCapRules
{
    public static int ResolveCap(EquipmentHealingCapKind kind, int fixedAmount,
        int maxHpPercentBasisPoints, int minimumCap, int maximumHp)
    {
        if (kind == EquipmentHealingCapKind.FixedAmount)
            return fixedAmount > 0 ? fixedAmount : int.MaxValue;
        long scaled = ((long)Math.Max(maximumHp, 0) * Math.Max(maxHpPercentBasisPoints, 0) + 9999L) / 10000L;
        return (int)Math.Min(int.MaxValue, Math.Max(Math.Max(minimumCap, 0), scaled));
    }
}
