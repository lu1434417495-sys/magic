// scripts/systems/progression/PracticeGrowthRules.cs
#nullable enable
using System;
using System.Numerics;

public enum PracticeGrowthResource
{
    Mp,
    Aura,
}

public readonly record struct PermanentSixDimensions(
    int Strength,
    int Agility,
    int Constitution,
    int Perception,
    int Intelligence,
    int Willpower
);
public readonly record struct PracticeGrowthAdvanceResult(int Capacity, BigInteger InvestedWork);

public static class PracticeGrowthRules
{
    public static readonly BigInteger FineUnitsPerWork = BigInteger.Pow(10, 15);
    private static readonly decimal StandardCliffWork = 0.8m - Log(0.3m) / 3.5m;
    private static readonly decimal GentleCliffWork = 0.88m - Log(0.73m) / 2.25m;
    public static bool IsValidCurveFlags(int rawFlags) => PracticeCurveFlagsRules.IsValid(rawFlags);

    public static int Threshold(PracticeGrowthResource resource, PermanentSixDimensions attrs, int raceOrSubracePercent, int stagePercent, decimal horizonMultiplier = 1m)
    {
        ValidateResource(resource);
        if (attrs.Strength < 1 || attrs.Agility < 1 || attrs.Constitution < 1 || attrs.Perception < 1 || attrs.Intelligence < 1 || attrs.Willpower < 1) throw new ArgumentOutOfRangeException(nameof(attrs));
        if (raceOrSubracePercent <= 0 || stagePercent <= 0) throw new ArgumentOutOfRangeException(nameof(raceOrSubracePercent));
        if (horizonMultiplier <= 0m) throw new ArgumentOutOfRangeException(nameof(horizonMultiplier));
        BigInteger cubicNumerator48, crossPercentNumerator;
        if (resource == PracticeGrowthResource.Mp)
        {
            BigInteger i = attrs.Intelligence, w = attrs.Willpower, p = attrs.Perception;
            cubicNumerator48 = 5280 + 25 * i * i * i + 25 * w * w * w + 10 * p * p * p;
            crossPercentNumerator = 80 + 3L * attrs.Constitution + attrs.Strength + attrs.Agility;
        }
        else
        {
            BigInteger s = attrs.Strength, c = attrs.Constitution, a = attrs.Agility;
            cubicNumerator48 = 4224 + 20 * s * s * s + 20 * c * c * c + 8 * a * a * a;
            crossPercentNumerator = 80 + 3L * attrs.Willpower + attrs.Perception + attrs.Intelligence;
        }
        var (hNum, hDen) = DecimalFraction(horizonMultiplier);
        BigInteger rounded = BigInteger.DivRem(cubicNumerator48 * crossPercentNumerator * raceOrSubracePercent * stagePercent * hNum, hDen * 48_000_000, out BigInteger remainder);
        if (remainder * 2 >= hDen * 48_000_000) rounded++;
        if (rounded < 1) rounded = 1;
        if (rounded > int.MaxValue) throw new OverflowException("Practice threshold exceeds Int32 capacity.");
        return (int)rounded;
    }
    public static decimal BindAttribute(int primaryAttribute, int? secondaryAttribute)
    {
        if (primaryAttribute < 1) throw new ArgumentOutOfRangeException(nameof(primaryAttribute));
        if (secondaryAttribute is not { } secondary) return primaryAttribute;
        if (secondary < 1) throw new ArgumentOutOfRangeException(nameof(secondaryAttribute));
        return 0.7m * primaryAttribute + 0.3m * secondary;
    }
    public static BigInteger QuantizeDailyWork(PracticeGrowthResource resource, int tier, int methodLevel, int raceOrSubracePercent, int stagePercent, int velocityPercent, decimal bindAttribute, decimal externalGrowthMultiplier = 1m)
    {
        ValidateResource(resource);
        if (tier is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(tier));
        if (methodLevel is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(methodLevel));
        if (raceOrSubracePercent <= 0 || stagePercent <= 0 || velocityPercent <= 0) throw new ArgumentOutOfRangeException(nameof(velocityPercent));
        if (bindAttribute <= 0m || externalGrowthMultiplier <= 0m) throw new ArgumentOutOfRangeException(nameof(bindAttribute));
        decimal seed = resource == PracticeGrowthResource.Mp ? 0.60m : 0.48m;
        decimal tierMult = tier switch { 0 => 1m, 1 => 1.35m, 2 => 1.80m, _ => 2.40m };
        decimal rmProduct = (decimal)raceOrSubracePercent * stagePercent / 10_000m;
        decimal daily = checked(seed * Sqrt(Sqrt(rmProduct * rmProduct * rmProduct)) * tierMult * (1m + .10m * methodLevel) * (velocityPercent / 100m) * (bindAttribute * bindAttribute / 25m) * externalGrowthMultiplier);
        return QuantizeWork(daily);
    }
    public static decimal DailyRecovery(PracticeGrowthResource resource, int baseCapacity, int tier, int methodLevel, int permanentWillpower, int methodRecoveryPercent, decimal marchMultiplier = 1m)
    {
        ValidateResource(resource);
        if (baseCapacity < 0) throw new ArgumentOutOfRangeException(nameof(baseCapacity));
        if (tier is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(tier));
        if (methodLevel is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(methodLevel));
        if (methodRecoveryPercent <= 0 || marchMultiplier <= 0m) throw new ArgumentOutOfRangeException(nameof(methodRecoveryPercent));
        int basePercent = resource == PracticeGrowthResource.Mp ? 12 + 2 * tier + methodLevel : 20 + 3 * tier + methodLevel;
        return checked(((decimal)baseCapacity * basePercent / 100m + 1 + Math.Max(permanentWillpower, 0) / 3) * methodRecoveryPercent / 100m * marchMultiplier);
    }
    public static int ComputeStepMasteryCentipoints(int baseRawPointsPerStep, int primaryAttribute, int? secondaryAttribute, int methodTier, int highestQualifiedSameTrackTier)
    {
        if (baseRawPointsPerStep <= 0) return 0;
        int bindTimes10 = secondaryAttribute is { } sec ? 7 * primaryAttribute + 3 * sec : 10 * primaryAttribute;
        return checked(baseRawPointsPerStep * bindTimes10 * (2 + Math.Max(0, highestQualifiedSameTrackTier - methodTier)));
    }
    public static BigInteger QuantizeWork(decimal work)
    {
        if (work < 0) throw new ArgumentOutOfRangeException(nameof(work));
        var (numerator, denominator) = DecimalFraction(work); return RoundEven(numerator * FineUnitsPerWork, denominator);
    }
    public static double Efficiency(double capacity, int threshold, PracticeCurveFlags curveFlags = PracticeCurveFlags.None)
    {
        if (!double.IsFinite(capacity) || capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        ValidateThreshold(threshold); ValidateCurveFlags(curveFlags);
        double x = capacity / threshold; bool gentle = (curveFlags & PracticeCurveFlags.GentleSlope) != 0;
        double knee = gentle ? .88 : .80, slope = gentle ? 2.25 : 3.5, tail = (curveFlags & PracticeCurveFlags.HorizonBreach) != 0 ? .04 : .01;
        return x <= knee ? 1d : x < 1d ? 1d - slope * (x - knee) : tail / (x * x);
    }
    public static BigInteger Price(int capacity, int threshold, PracticeCurveFlags curveFlags = PracticeCurveFlags.None)
    { ValidateCapacity(capacity, threshold); ValidateCurveFlags(curveFlags); return PotentialFine((long)capacity + 1, threshold, curveFlags) - PotentialFine(capacity, threshold, curveFlags); }
    public static BigInteger WorkBetween(int from, int to, int threshold, PracticeCurveFlags curveFlags = PracticeCurveFlags.None)
    { ValidateCapacity(from, threshold); ValidateCurveFlags(curveFlags); if (to < from) throw new ArgumentOutOfRangeException(nameof(to)); return PotentialFine(to, threshold, curveFlags) - PotentialFine(from, threshold, curveFlags); }
    public static BigInteger Reprice(BigInteger invested, int oldThreshold, int newThreshold, int capacity) => Reprice(invested, oldThreshold, PracticeCurveFlags.None, newThreshold, PracticeCurveFlags.None, capacity);
    public static BigInteger Reprice(BigInteger invested, int oldThreshold, PracticeCurveFlags oldFlags, int newThreshold, PracticeCurveFlags newFlags, int capacity)
    { BigInteger oldPrice = Price(capacity, oldThreshold, oldFlags); if (invested < 0 || invested >= oldPrice) throw new ArgumentOutOfRangeException(nameof(invested)); BigInteger newPrice = Price(capacity, newThreshold, newFlags); return BigInteger.Min(RoundEven(invested * newPrice, oldPrice), newPrice - 1); }
    public static PracticeGrowthAdvanceResult AddWork(
        int capacity,
        BigInteger invested,
        int threshold,
        BigInteger work,
        PracticeCurveFlags curveFlags = PracticeCurveFlags.None
    )
    {
        BigInteger price = Price(capacity, threshold, curveFlags);
        if (invested < 0 || invested >= price) throw new ArgumentOutOfRangeException(nameof(invested));
        if (work < 0) throw new ArgumentOutOfRangeException(nameof(work));
        BigInteger available = invested + work;
        if (available < price) return new(capacity, available);
        if (capacity == int.MaxValue) throw new OverflowException("Earned practice capacity exceeds Int32.");
        BigInteger start = PotentialFine(capacity, threshold, curveFlags);
        int low = capacity, high;
        long span = 1;
        while (true)
        {
            high = (int)Math.Min(int.MaxValue, (long)capacity + span);
            if (PotentialFine(high, threshold, curveFlags) - start > available) break;
            low = high;
            if (high == int.MaxValue) break;
            span *= 2;
        }
        while (low < high)
        {
            int middle = (int)((long)low + ((long)high - low + 1) / 2);
            if (PotentialFine(middle, threshold, curveFlags) - start <= available) low = middle;
            else high = middle - 1;
        }
        BigInteger remaining = available - (PotentialFine(low, threshold, curveFlags) - start);
        if (remaining >= Price(low, threshold, curveFlags))
            throw new OverflowException("Earned practice capacity exceeds Int32.");
        return new(low, remaining);
    }
    public static double ContinuousCapacity(int capacity, BigInteger invested, int threshold, PracticeCurveFlags curveFlags = PracticeCurveFlags.None)
    {
        BigInteger price = Price(capacity, threshold, curveFlags);
        if (invested < 0 || invested >= price) throw new ArgumentOutOfRangeException(nameof(invested));
        double w = (double)(PotentialFine(capacity, threshold, curveFlags) + invested)
            / (double)FineUnitsPerWork / threshold;
        bool gentle = (curveFlags & PracticeCurveFlags.GentleSlope) != 0;
        bool breach = (curveFlags & PracticeCurveFlags.HorizonBreach) != 0;
        double knee = gentle ? .88 : .80;
        double slope = gentle ? 2.25 : 3.5;
        double cliff = gentle ? (double)GentleCliffWork : (double)StandardCliffWork;
        double tailScale = breach ? .12 : .03;
        if (w <= knee) return w * threshold;
        if (w < cliff) return threshold * (knee + (1d - Math.Exp(-slope * (w - knee))) / slope);
        return threshold * Math.Cbrt(1d + tailScale * (w - cliff));
    }
    private static BigInteger PotentialFine(long capacity, int threshold, PracticeCurveFlags flags)
    {
        bool gentle = (flags & PracticeCurveFlags.GentleSlope) != 0;
        bool breach = (flags & PracticeCurveFlags.HorizonBreach) != 0;
        if (!gentle && capacity * 5 <= (long)threshold * 4)
            return (BigInteger)capacity * FineUnitsPerWork;
        if (gentle && capacity * 25 <= (long)threshold * 22)
            return (BigInteger)capacity * FineUnitsPerWork;
        if (capacity < threshold)
        {
            if (!gentle)
            {
                decimal efficiency = (38m * threshold - 35m * capacity) / (10m * threshold);
                return QuantizeWork(threshold * (.8m - Log(efficiency) / 3.5m));
            }
            decimal gentleEfficiency = (298m * threshold - 225m * capacity) / (100m * threshold);
            return QuantizeWork(threshold * (.88m - Log(gentleEfficiency) / 2.25m));
        }
        BigInteger b = capacity, s = threshold;
        BigInteger tail = (b - s) * (b * b + b * s + s * s) * (breach ? 25 : 100) * FineUnitsPerWork;
        return QuantizeWork(threshold * (gentle ? GentleCliffWork : StandardCliffWork)) + RoundEven(tail, 3 * s * s);
    }
    private static BigInteger RoundEven(BigInteger numerator, BigInteger denominator)
    {
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        int comparison = (remainder * 2).CompareTo(denominator);
        return comparison > 0 || comparison == 0 && !quotient.IsEven ? quotient + 1 : quotient;
    }
    private static (BigInteger Numerator, BigInteger Denominator) DecimalFraction(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        BigInteger numerator = (BigInteger)(uint)bits[0]
            + ((BigInteger)(uint)bits[1] << 32)
            + ((BigInteger)(uint)bits[2] << 64);
        if (value < 0) numerator = -numerator;
        return (numerator, BigInteger.Pow(10, (bits[3] >> 16) & 0xff));
    }

    private static decimal Log(decimal value)
    {
        decimal z = (value - 1m) / (value + 1m);
        decimal zSquared = z * z;
        decimal power = z;
        decimal sum = z;
        for (int denominator = 3; denominator < 1000; denominator += 2)
        {
            power *= zSquared;
            decimal next = sum + power / denominator;
            if (next == sum) return 2m * sum;
            sum = next;
        }
        throw new ArithmeticException("Practice logarithm failed to converge.");
    }

    private static decimal Sqrt(decimal value)
    {
        if (value == 0m) return 0m;
        decimal estimate = (decimal)Math.Sqrt((double)value);
        for (int i = 0; i < 32; i++)
        {
            decimal next = (estimate + value / estimate) / 2m;
            if (Math.Abs(next - estimate) <= .00000000000000000001m) return next;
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

    private static void ValidateResource(PracticeGrowthResource resource)
    {
        if (resource != PracticeGrowthResource.Mp && resource != PracticeGrowthResource.Aura)
            throw new ArgumentOutOfRangeException(nameof(resource));
    }

    private static void ValidateCurveFlags(PracticeCurveFlags flags)
    {
        if (!IsValidCurveFlags((int)flags)) throw new ArgumentOutOfRangeException(nameof(flags));
    }
}
