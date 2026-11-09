using System;
using System.Numerics;

public enum PracticeGrowthResource
{
    Mp,
    Aura,
}

public readonly record struct PracticeGrowthAdvanceResult(int Capacity, BigInteger InvestedWork);

/// <summary>
/// Pure v16 cultivation arithmetic. Every BigInteger work value is measured in 1e-15 units.
/// A canonical fixed-point potential makes point prices telescope exactly, independently of batching.
/// </summary>
public static class PracticeGrowthRules
{
    public static readonly BigInteger FineUnitsPerWork = BigInteger.Pow(10, 15);
    private static readonly decimal CliffWork = 0.8m - Log(0.3m) / 3.5m;

    public static int Threshold(PracticeGrowthResource resource, int tier, int skillLevel,
        int characterLevel, int racePercent, int stagePercent, int capPercent,
        decimal potentialMultiplier = 1m)
    {
        ValidateInputs(resource, tier, skillLevel, characterLevel, racePercent, stagePercent, capPercent);
        if (potentialMultiplier <= 0) throw new ArgumentOutOfRangeException(nameof(potentialMultiplier));
        int n = characterLevel - 1;
        int baseline = resource == PracticeGrowthResource.Mp
            ? 100 + 80 * n + 50 * n * n : 80 + 60 * n + 35 * n * n;
        var (multiplier, denominator) = DecimalFraction(potentialMultiplier);
        BigInteger numerator = (BigInteger)baseline * racePercent * stagePercent
            * (4 + tier + skillLevel) * capPercent * multiplier;
        denominator *= 4_000_000;
        // Positive midpoint rounding matches the authored S formula (unlike work's ties-to-even).
        BigInteger rounded = BigInteger.DivRem(numerator, denominator, out var remainder);
        if (remainder * 2 >= denominator) rounded++;
        if (rounded < 1) rounded = 1;
        if (rounded > int.MaxValue) throw new OverflowException("Practice threshold exceeds Int32 capacity.");
        return (int)rounded;
    }

    public static BigInteger QuantizeDailyWork(PracticeGrowthResource resource, int tier, int skillLevel,
        int characterLevel, int racePercent, int stagePercent, int speedPercent,
        decimal attributeEfficiency = 1m, decimal growthMultiplier = 1m)
    {
        ValidateInputs(resource, tier, skillLevel, characterLevel, racePercent, stagePercent, speedPercent);
        if (attributeEfficiency <= 0) throw new ArgumentOutOfRangeException(nameof(attributeEfficiency));
        if (growthMultiplier <= 0) throw new ArgumentOutOfRangeException(nameof(growthMultiplier));
        int q = tier + skillLevel;
        decimal baseline = resource == PracticeGrowthResource.Mp ? 0.25m + 0.15m * q : 0.20m + 0.12m * q;
        decimal tierEfficiency = tier switch { 0 => 1m, 1 => 1.1m, 2 => 1.25m, _ => 1.45m };
        decimal potential = Sqrt((decimal)racePercent * stagePercent / 10_000m);
        decimal daily = checked(baseline * tierEfficiency * (1m + 0.25m * (characterLevel - 1))
            * potential * (speedPercent / 100m) * attributeEfficiency * growthMultiplier);
        return QuantizeWork(daily);
    }

    public static BigInteger QuantizeWork(decimal work)
    {
        if (work < 0) throw new ArgumentOutOfRangeException(nameof(work));
        var (numerator, denominator) = DecimalFraction(work);
        return RoundEven(numerator * FineUnitsPerWork, denominator);
    }

    public static decimal AttributeEfficiency(int mainAttribute, int willpower, bool mainIsWillpower)
    {
        if (mainAttribute < 1 || willpower < 1) throw new ArgumentOutOfRangeException(nameof(mainAttribute));
        decimal modifier = decimal.Floor(((decimal)mainAttribute - 10) / 2);
        if (!mainIsWillpower) modifier += decimal.Floor(((decimal)willpower - 10) / 2);
        return Math.Clamp(100m + 2m * modifier, 80m, 140m) / 100m;
    }

    public static double Efficiency(double capacity, int threshold)
    {
        if (!double.IsFinite(capacity) || capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        ValidateThreshold(threshold);
        double x = capacity / threshold;
        return x <= 0.8 ? 1 : x < 1 ? 1 - 3.5 * (x - 0.8) : 0.01 / (x * x);
    }

    public static BigInteger Price(int capacity, int threshold)
    {
        ValidateCapacity(capacity, threshold);
        return PotentialFine((long)capacity + 1, threshold) - PotentialFine(capacity, threshold);
    }

    public static BigInteger WorkBetween(int from, int to, int threshold)
    {
        ValidateCapacity(from, threshold);
        if (to < from) throw new ArgumentOutOfRangeException(nameof(to));
        return PotentialFine(to, threshold) - PotentialFine(from, threshold);
    }

    public static BigInteger Reprice(BigInteger invested, int oldThreshold, int newThreshold, int capacity)
    {
        BigInteger oldPrice = Price(capacity, oldThreshold);
        if (invested < 0 || invested >= oldPrice) throw new ArgumentOutOfRangeException(nameof(invested));
        BigInteger newPrice = Price(capacity, newThreshold);
        BigInteger result = RoundEven(invested * newPrice, oldPrice);
        // At fixed precision the nearest proper fraction can be one fine unit below completion.
        // Repricing is never permitted to turn incomplete progress into a granted integer point.
        return BigInteger.Min(result, newPrice - 1);
    }

    public static PracticeGrowthAdvanceResult AddWork(int capacity, BigInteger invested,
        int threshold, BigInteger work)
    {
        BigInteger price = Price(capacity, threshold);
        if (invested < 0 || invested >= price) throw new ArgumentOutOfRangeException(nameof(invested));
        if (work < 0) throw new ArgumentOutOfRangeException(nameof(work));
        BigInteger available = invested + work;
        if (available < price) return new(capacity, available);
        if (capacity == int.MaxValue) throw new OverflowException("Earned practice capacity exceeds Int32.");

        BigInteger start = PotentialFine(capacity, threshold);
        int low = capacity, high;
        long span = 1;
        while (true)
        {
            high = (int)Math.Min(int.MaxValue, (long)capacity + span);
            if (PotentialFine(high, threshold) - start > available) break;
            low = high;
            if (high == int.MaxValue) break;
            span *= 2;
        }
        while (low < high)
        {
            int middle = (int)((long)low + ((long)high - low + 1) / 2);
            if (PotentialFine(middle, threshold) - start <= available) low = middle;
            else high = middle - 1;
        }
        BigInteger remaining = available - (PotentialFine(low, threshold) - start);
        if (remaining >= Price(low, threshold))
            throw new OverflowException("Earned practice capacity exceeds Int32.");
        return new(low, remaining);
    }

    /// <summary>Diagnostic continuous reference only; never used to accumulate production progress.</summary>
    public static double ContinuousCapacity(int capacity, BigInteger invested, int threshold)
    {
        BigInteger price = Price(capacity, threshold);
        if (invested < 0 || invested >= price) throw new ArgumentOutOfRangeException(nameof(invested));
        double w = (double)(PotentialFine(capacity, threshold) + invested)
            / (double)FineUnitsPerWork / threshold;
        double cliff = (double)CliffWork;
        if (w <= 0.8) return w * threshold;
        if (w < cliff) return threshold * (0.8 + (1 - Math.Exp(-3.5 * (w - 0.8))) / 3.5);
        return threshold * Math.Cbrt(1 + 0.03 * (w - cliff));
    }

    private static BigInteger PotentialFine(long capacity, int threshold)
    {
        if (capacity * 5 <= (long)threshold * 4) return (BigInteger)capacity * FineUnitsPerWork;
        if (capacity < threshold)
        {
            decimal efficiency = (38m * threshold - 35m * capacity) / (10m * threshold);
            return QuantizeWork(threshold * (0.8m - Log(efficiency) / 3.5m));
        }
        BigInteger b = capacity, s = threshold;
        // Factored difference of cubes, evaluated as an exact rational before quantization.
        BigInteger tailNumerator = (b - s) * (b * b + b * s + s * s) * 100 * FineUnitsPerWork;
        return QuantizeWork(threshold * CliffWork) + RoundEven(tailNumerator, 3 * s * s);
    }

    private static BigInteger RoundEven(BigInteger numerator, BigInteger denominator)
    {
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        int comparison = (remainder * 2).CompareTo(denominator);
        return comparison > 0 || (comparison == 0 && !quotient.IsEven) ? quotient + 1 : quotient;
    }

    private static (BigInteger Numerator, BigInteger Denominator) DecimalFraction(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        BigInteger numerator = (BigInteger)(uint)bits[0] + ((BigInteger)(uint)bits[1] << 32)
            + ((BigInteger)(uint)bits[2] << 64);
        if (value < 0) numerator = -numerator;
        return (numerator, BigInteger.Pow(10, (bits[3] >> 16) & 0xff));
    }

    private static decimal Log(decimal value)
    {
        // Our only logarithm inputs are in [.3,1]. The atanh series converges geometrically.
        decimal z = (value - 1) / (value + 1), zSquared = z * z;
        decimal power = z, sum = z;
        for (int denominator = 3; denominator < 1000; denominator += 2)
        {
            power *= zSquared;
            decimal next = sum + power / denominator;
            if (next == sum) return 2 * sum;
            sum = next;
        }
        throw new ArithmeticException("Practice logarithm failed to converge.");
    }

    private static decimal Sqrt(decimal value)
    {
        decimal estimate = (decimal)Math.Sqrt((double)value);
        for (int i = 0; i < 32; i++)
        {
            decimal next = (estimate + value / estimate) / 2;
            if (Math.Abs(next - estimate) <= 0.00000000000000000001m) return next;
            estimate = next;
        }
        throw new ArithmeticException("Practice square root failed to converge.");
    }

    private static void ValidateCapacity(int capacity, int threshold)
    {
        if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        ValidateThreshold(threshold);
    }

    private static void ValidateThreshold(int threshold)
    {
        if (threshold <= 0) throw new ArgumentOutOfRangeException(nameof(threshold));
    }

    private static void ValidateInputs(PracticeGrowthResource resource, int tier, int skillLevel,
        int characterLevel, int racePercent, int stagePercent, int methodPercent)
    {
        if (resource != PracticeGrowthResource.Mp && resource != PracticeGrowthResource.Aura)
            throw new ArgumentOutOfRangeException(nameof(resource));
        if (tier < 0 || tier > 3) throw new ArgumentOutOfRangeException(nameof(tier));
        if (skillLevel < 0 || skillLevel > 5) throw new ArgumentOutOfRangeException(nameof(skillLevel));
        if (characterLevel < 1 || characterLevel > 20) throw new ArgumentOutOfRangeException(nameof(characterLevel));
        if (racePercent <= 0 || stagePercent <= 0 || methodPercent <= 0)
            throw new ArgumentOutOfRangeException(nameof(racePercent));
    }
}
