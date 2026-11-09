using System;
using System.Numerics;

public partial class run_practice_growth_rules_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestThresholdAndAttributeInputs();
            TestCurveAndBoundaryPrices();
            TestFixedPrecisionAndStepPartitions();
            TestRepricing();
            TestContinuousReference();
            TestLargeCapacityAndOverflow();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Practice growth rules regression")); }
    }

    private void TestThresholdAndAttributeInputs()
    {
        _test.Eq(PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp, 0, 0, 1, 100, 100, 100),
            100, "MP basic threshold matches its new seed-scale baseline.");
        _test.Eq(PracticeGrowthRules.Threshold(PracticeGrowthResource.Aura, 0, 0, 1, 100, 100, 100),
            80, "Aura basic threshold uses its independent baseline.");
        _test.Eq(PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp, 3, 5, 20, 100, 125, 130),
            95891, "Adult human ultimate5 sample matches v16.");
        _test.Eq(PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp, 3, 5, 20, 100, 160, 160),
            151066, "Middle-age human vault sample matches v16.");
        _test.Eq(PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp, 0, 0, 1, 1, 100, 100, 2.5m),
            3, "S rounds positive half points upward, separately from work rounding.");
        _test.Eq(PracticeGrowthRules.AttributeEfficiency(16, 14, false), 1.10m,
            "Distinct main attribute and willpower both contribute once.");
        _test.Eq(PracticeGrowthRules.AttributeEfficiency(16, 16, true), 1.06m,
            "Willpower as main attribute is deduplicated.");
        _test.Eq(PracticeGrowthRules.AttributeEfficiency(9, 10, false), 0.98m,
            "Negative odd score modifiers use floor, not truncation.");
        _test.Eq(PracticeGrowthRules.QuantizeDailyWork(PracticeGrowthResource.Mp, 0, 0, 1, 100, 100, 100),
            PracticeGrowthRules.QuantizeWork(0.25m), "Daily rate does not apply the old slowdown twice.");
        Throws<OverflowException>(() => PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp,
            3, 5, 20, int.MaxValue, int.MaxValue, int.MaxValue), "Oversized S fails explicitly.");
    }

    private void TestCurveAndBoundaryPrices()
    {
        Near(PracticeGrowthRules.Efficiency(80, 100), 1, 1e-14, "Full rate includes .8S.");
        Near(PracticeGrowthRules.Efficiency(90, 100), 0.65, 1e-14, "Pre-cliff slowdown is linear.");
        Near(PracticeGrowthRules.Efficiency(99.999999, 100), 0.300000035, 1e-12,
            "Cliff's left limit remains thirty percent.");
        Near(PracticeGrowthRules.Efficiency(100, 100), 0.01, 1e-14, "Exactly S uses the one-percent branch.");
        Near(PracticeGrowthRules.Efficiency(200, 100), 0.0025, 1e-14, "Twice S grows at quarter percent.");
        _test.Eq(PracticeGrowthRules.Price(79, 100), PracticeGrowthRules.FineUnitsPerWork,
            "A point ending at .8S still has unit price.");
        _test.True(PracticeGrowthRules.Price(99, 100) < PracticeGrowthRules.QuantizeWork(4m),
            "Reaching S is priced along the pre-cliff integral.");
        _test.True(PracticeGrowthRules.Price(100, 100) > PracticeGrowthRules.QuantizeWork(100m),
            "The first point after S pays the full cliff price.");
        var below = PracticeGrowthRules.AddWork(80, 0, 100,
            PracticeGrowthRules.WorkBetween(80, 101, 100) - 1);
        _test.Eq(below.Capacity, 100, "One fine unit below a boundary never grants a free point.");
        var exact = PracticeGrowthRules.AddWork(80, 0, 100,
            PracticeGrowthRules.WorkBetween(80, 101, 100));
        _test.Eq(exact.Capacity, 101, "A bulk input crosses slowdown and cliff exactly.");
        _test.Eq(exact.InvestedWork, BigInteger.Zero, "Exact boundary consumes its entire work.");
    }

    private void TestFixedPrecisionAndStepPartitions()
    {
        _test.Eq(PracticeGrowthRules.QuantizeWork(0.0000000000000005m), BigInteger.Zero,
            "Half a fine unit rounds to even zero.");
        _test.Eq(PracticeGrowthRules.QuantizeWork(0.0000000000000015m), new BigInteger(2),
            "One-and-a-half fine units round to even two.");
        BigInteger daily = PracticeGrowthRules.QuantizeDailyWork(PracticeGrowthResource.Mp,
            2, 3, 14, 137, 163, 107, 1.10m) + 7;
        foreach (int days in new[] { 30, 365, 3600 })
        {
            var once = PracticeGrowthRules.AddWork(97, 0, 100, daily * days);
            var steps = new PracticeGrowthAdvanceResult(97, 0);
            BigInteger carry = 0;
            for (int i = 0; i < days * 15; i++)
            {
                BigInteger work = BigInteger.DivRem(daily + carry, 15, out carry);
                steps = PracticeGrowthRules.AddWork(steps.Capacity, steps.InvestedWork, 100, work);
                // Persisting these plain integer fields at any iteration cannot change the result.
                if (i == 17) steps = new(steps.Capacity, BigInteger.Parse(steps.InvestedWork.ToString()));
            }
            _test.Eq(steps, once, $"{days} days and fifteen-step partitions are bit-exact.");
            _test.Eq(carry, BigInteger.Zero, "Complete days retain no unallocated fifteenth.");
        }
        var standard = PracticeGrowthRules.AddWork(99, 0, 100, daily * 2);
        var first = PracticeGrowthRules.AddWork(99, 0, 100, daily);
        var focus = PracticeGrowthRules.AddWork(first.Capacity, first.InvestedWork, 100, daily);
        _test.Eq(focus, standard, "Focus's extra frozen day uses the same work currency.");
    }

    private void TestRepricing()
    {
        foreach (var pair in new[] { (100, 200), (200, 70), (70, 100) })
        {
            const int capacity = 120;
            BigInteger oldPrice = PracticeGrowthRules.Price(capacity, pair.Item1);
            BigInteger invested = oldPrice / 3;
            BigInteger repriced = PracticeGrowthRules.Reprice(invested, pair.Item1, pair.Item2, capacity);
            BigInteger newPrice = PracticeGrowthRules.Price(capacity, pair.Item2);
            double oldFraction = (double)invested / (double)oldPrice;
            double newFraction = (double)repriced / (double)newPrice;
            Near(newFraction, oldFraction, 2e-15, "S changes preserve next-point completion fraction.");
            var unchanged = PracticeGrowthRules.AddWork(capacity, repriced, pair.Item2, 0);
            _test.Eq(unchanged.Capacity, capacity, "Repricing never grants capacity or clears progress.");
        }
        BigInteger veryLargePrice = PracticeGrowthRules.Price(int.MaxValue, 1);
        BigInteger nearOne = PracticeGrowthRules.Reprice(veryLargePrice - 1, 1, int.MaxValue, int.MaxValue);
        _test.True(nearOne < PracticeGrowthRules.Price(int.MaxValue, int.MaxValue),
            "Nearest representable incomplete fraction remains incomplete at extreme price ratios.");
    }

    private void TestContinuousReference()
    {
        foreach (var sample in new[] { (B: 0, S: 100, Rate: 0.25m), (B: 79, S: 100, Rate: 2.275m),
            (B: 99, S: 100, Rate: 3.14m), (B: 100, S: 100, Rate: 0.001m),
            (B: 2000, S: 100, Rate: 0.0000001m), (B: 1_000_000_000, S: 1, Rate: 0.0000001m) })
        foreach (int days in new[] { 30, 365, 3600 })
        {
            var result = PracticeGrowthRules.AddWork(sample.B, 0, sample.S,
                PracticeGrowthRules.QuantizeWork(sample.Rate) * days);
            double reference = ReferenceGrow(sample.B, sample.S, (double)sample.Rate * days);
            double actual = PracticeGrowthRules.ContinuousCapacity(result.Capacity, result.InvestedWork, sample.S);
            Near(actual, reference, Math.Max(1e-8, Math.Abs(reference) * 1e-12),
                $"{days}-day result agrees with an independent continuous reference.");
        }
    }

    private void TestLargeCapacityAndOverflow()
    {
        var tiny = PracticeGrowthRules.AddWork(1_000_000_000, 0, 1, 1);
        _test.Eq(tiny.InvestedWork, BigInteger.One,
            "One fine unit survives even when total historical W is enormous.");
        _test.Eq(PracticeGrowthRules.WorkBetween(int.MaxValue - 1, int.MaxValue, 1),
            PracticeGrowthRules.Price(int.MaxValue - 1, 1), "Large prices remain exact factored differences.");
        var max = PracticeGrowthRules.AddWork(int.MaxValue, 0, 1, 1);
        _test.Eq(max.Capacity, int.MaxValue, "An incomplete point at Int32 maximum can still accumulate.");
        Throws<OverflowException>(() => PracticeGrowthRules.AddWork(int.MaxValue, 0, 1,
            PracticeGrowthRules.Price(int.MaxValue, 1)), "Actually earning beyond Int32 fails instead of clamping.");
        Throws<ArgumentOutOfRangeException>(() => PracticeGrowthRules.AddWork(1, 0, 0, 1),
            "Non-positive thresholds are rejected.");
    }

    private static double ReferenceGrow(double b, double s, double work)
    {
        double x = b / s, cliff = 0.8 - Math.Log(0.3) / 3.5;
        double start = x <= 0.8 ? b : x < 1 ? s * (0.8 - Math.Log(1 - 3.5 * (x - 0.8)) / 3.5)
            : s * cliff + (b - s) * (b * b + b * s + s * s) / (0.03 * s * s);
        double target = (start + work) / s;
        return target <= 0.8 ? target * s : target < cliff
            ? s * (0.8 + (1 - Math.Exp(-3.5 * (target - 0.8))) / 3.5)
            : s * Math.Cbrt(1 + 0.03 * (target - cliff));
    }

    private void Near(double actual, double expected, double tolerance, string message) =>
        _test.True(double.IsFinite(actual) && Math.Abs(actual - expected) <= tolerance,
            $"{message} actual={actual:R} expected={expected:R} tolerance={tolerance:R}");

    private void Throws<T>(Action action, string message) where T : Exception
    {
        try { action(); _test.Fail(message); }
        catch (T) { }
    }
}
