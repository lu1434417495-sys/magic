using System;
using System.Collections.Generic;
using System.Numerics;
using Godot;

public partial class run_practice_growth_rules_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestSixDimensionThresholdsAndRates();
            TestCurveFlagsAndBoundaries();
            TestFixedPrecisionAndRepricing();
            TestLargeCapacityAndInvalidInputs();
            TestProductionSlotRules();
            TestProductionHarmonyRules();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Practice growth rules regression")); }
    }

    private void TestSixDimensionThresholdsAndRates()
    {
        var baseAttrs = new PermanentSixDimensions(10, 10, 10, 10, 10, 10);
        int mp = PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp, baseAttrs, 100, 100);
        int aura = PracticeGrowthRules.Threshold(PracticeGrowthResource.Aura, baseAttrs, 100, 100);
        _test.True(mp > 0 && aura > 0 && mp != aura, "Each track has a positive independent six-dimension threshold.");
        _test.True(PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp, baseAttrs with { Intelligence = 12 }, 100, 100) > mp,
            "MP threshold responds cubically to intelligence.");
        _test.True(PracticeGrowthRules.Threshold(PracticeGrowthResource.Aura, baseAttrs with { Strength = 12 }, 100, 100) > aura,
            "Aura threshold responds cubically to strength.");
        _test.Eq(PracticeGrowthRules.BindAttribute(10, null), 10m, "An unpaired binding uses its primary attribute.");
        _test.Eq(PracticeGrowthRules.BindAttribute(10, 20), 13m, "A paired binding uses the documented 70/30 split.");
        _test.True(PracticeGrowthRules.QuantizeDailyWork(PracticeGrowthResource.Mp, 2, 3, 130, 140, 110, 14m) > BigInteger.Zero,
            "Daily work quantizes a positive v18.7 rate.");
        _test.True(PracticeGrowthRules.DailyRecovery(PracticeGrowthResource.Aura, 100, 2, 3, 12, 120) > 0m,
            "Daily recovery includes its track-specific baseline and willpower floor bonus.");
        _test.Eq(PracticeGrowthRules.ComputeStepMasteryCentipoints(4, 10, 20, 2, 3), 1560,
            "Step mastery preserves integer centipoints and same-track tier delta.");
    }

    private void TestCurveFlagsAndBoundaries()
    {
        const int threshold = 100;
        _test.True(PracticeGrowthRules.IsValidCurveFlags((int)(PracticeCurveFlags.GentleSlope | PracticeCurveFlags.HorizonBreach)), "Known curve bits are accepted.");
        _test.True(!PracticeGrowthRules.IsValidCurveFlags(4), "Unknown curve bits are rejected.");
        Near(PracticeGrowthRules.Efficiency(80, threshold), 1d, 1e-14, "Standard full rate includes .8S.");
        Near(PracticeGrowthRules.Efficiency(88, threshold, PracticeCurveFlags.GentleSlope), 1d, 1e-14, "Gentle slope moves the full-rate knee to .88S.");
        Near(PracticeGrowthRules.Efficiency(100, threshold), .01d, 1e-14, "Standard tail begins at one percent.");
        Near(PracticeGrowthRules.Efficiency(100, threshold, PracticeCurveFlags.HorizonBreach), .04d, 1e-14, "Horizon breach uses its four-percent tail.");
        _test.Eq(PracticeGrowthRules.Price(79, threshold), PracticeGrowthRules.FineUnitsPerWork, "The standard knee retains unit price.");
        _test.Eq(PracticeGrowthRules.Price(87, threshold, PracticeCurveFlags.GentleSlope), PracticeGrowthRules.FineUnitsPerWork, "The gentle knee retains unit price.");
        BigInteger boundary = PracticeGrowthRules.WorkBetween(80, 101, threshold, PracticeCurveFlags.HorizonBreach);
        var result = PracticeGrowthRules.AddWork(80, BigInteger.Zero, threshold, boundary, PracticeCurveFlags.HorizonBreach);
        _test.Eq(result.Capacity, 101, "Flagged curve potential remains exactly telescoping.");
        _test.Eq(result.InvestedWork, BigInteger.Zero, "Exact flagged boundary consumes all work.");
    }

    private void TestFixedPrecisionAndRepricing()
    {
        _test.Eq(PracticeGrowthRules.QuantizeWork(.0000000000000005m), BigInteger.Zero, "Half a fine unit rounds to even zero.");
        _test.Eq(PracticeGrowthRules.QuantizeWork(.0000000000000015m), new BigInteger(2), "One-and-a-half fine units round to even two.");
        const int capacity = 120;
        BigInteger oldPrice = PracticeGrowthRules.Price(capacity, 100, PracticeCurveFlags.GentleSlope);
        BigInteger invested = oldPrice / 3;
        BigInteger repriced = PracticeGrowthRules.Reprice(invested, 100, PracticeCurveFlags.GentleSlope, 200, PracticeCurveFlags.HorizonBreach, capacity);
        BigInteger newPrice = PracticeGrowthRules.Price(capacity, 200, PracticeCurveFlags.HorizonBreach);
        _test.True(repriced >= 0 && repriced < newPrice, "Repricing never completes an incomplete point.");
        var once = PracticeGrowthRules.AddWork(90, BigInteger.Zero, 100, PracticeGrowthRules.WorkBetween(90, 105, 100));
        _test.Eq(once.Capacity, 105, "Bulk work remains exact across the cliff.");
        _test.Eq(once.InvestedWork, BigInteger.Zero, "Bulk work leaves no phantom fraction at a point boundary.");
    }

    private void TestLargeCapacityAndInvalidInputs()
    {
        var tiny = PracticeGrowthRules.AddWork(1_000_000_000, BigInteger.Zero, 1, BigInteger.One);
        _test.Eq(tiny.InvestedWork, BigInteger.One, "A fine unit survives at enormous historical work totals.");
        Throws<OverflowException>(() => PracticeGrowthRules.AddWork(int.MaxValue, BigInteger.Zero, 1, PracticeGrowthRules.Price(int.MaxValue, 1)), "Crossing Int32 capacity fails explicitly.");
        Throws<ArgumentOutOfRangeException>(() => PracticeGrowthRules.Threshold(PracticeGrowthResource.Mp, new PermanentSixDimensions(0, 1, 1, 1, 1, 1), 100, 100), "Zero permanent dimensions are invalid.");
        Throws<ArgumentOutOfRangeException>(() => PracticeGrowthRules.Price(1, 1, (PracticeCurveFlags)4), "Unknown curve flags are rejected by arithmetic entry points.");
    }

    private void TestProductionSlotRules()
    {
        PracticeCatalogDefinition catalog = GameSessionTestFactory.GetProcessSnapshot().Practice;
        PracticeMethodDefinition method = catalog.Methods[new StringName("meditation_deep_reservoir")];
        var state = new PracticeMethodState { MethodId = method.SkillId };
        var comprehended = new HashSet<StringName>();

        bool accepted = PracticeSlotRules.ValidateSlotOverride(method, 1, 5, state, comprehended,
            catalog.Affixes, PracticeGrowthResource.Mp, 0, "af_abyss_poise", out string error);
        _test.False(accepted, "The signature B1 slot cannot be overridden.");
        _test.Eq(error, "practice_slot_zero_locked", "Signature lock reports its stable error code.");
        accepted = PracticeSlotRules.ValidateSlotOverride(method, 1, 2, state, comprehended,
            catalog.Affixes, PracticeGrowthResource.Mp, 1, "", out error);
        _test.False(accepted, "A locked B1 slot rejects changes before its method level.");
        _test.Eq(error, "practice_slot_level_locked", "Level lock reports its stable error code.");
        accepted = PracticeSlotRules.ValidateSlotOverride(method, 1, 3, state, comprehended,
            catalog.Affixes, PracticeGrowthResource.Mp, 1, "af_abyss_poise", out error);
        _test.False(accepted, "Uncomprehended affixes cannot be slotted.");
        _test.Eq(error, "practice_affix_not_comprehended", "Comprehension gate reports its stable error code.");
        comprehended.Add("af_root_stance");
        accepted = PracticeSlotRules.ValidateSlotOverride(method, 1, 3, state, comprehended,
            catalog.Affixes, PracticeGrowthResource.Mp, 1, "af_root_stance", out error);
        _test.False(accepted, "B1 track boundary rejects opposite-track affixes.");
        _test.Eq(error, "practice_affix_track_mismatch", "Track mismatch reports its stable error code.");
        comprehended.Add("af_layered_aegis");
        accepted = PracticeSlotRules.ValidateSlotOverride(method, 1, 3, state, comprehended,
            catalog.Affixes, PracticeGrowthResource.Mp, 1, "af_layered_aegis", out error);
        _test.False(accepted, "B1 rejects a duplicate of the signature affix.");
        _test.Eq(error, "practice_duplicate_affix_in_method", "Duplicate rejection reports its stable error code.");
        comprehended.Add("af_dying_spark");
        _test.True(PracticeSlotRules.ValidateSlotOverride(method, 1, 3, state, comprehended,
            catalog.Affixes, PracticeGrowthResource.Mp, 1, "af_dying_spark", out error),
            "Dying Spark is the explicit B1 keystone exception.");

        ulong mask = 0;
        var ids = new List<StringName>();
        PracticeSlotRules.AppendActiveTrackAffixes(method, 5, true, state, catalog.Affixes, ref mask, ids);
        _test.Eq(ids.Count, 1, "Attunement only applies the signature slot.");
        mask = 0;
        ids.Clear();
        PracticeSlotRules.AppendActiveTrackAffixes(method, 5, false, state, catalog.Affixes, ref mask, ids);
        _test.Eq(ids.Count, 2, "Settled B1 applies each unlocked slot.");
    }

    private void TestProductionHarmonyRules()
    {
        PracticeCatalogDefinition catalog = GameSessionTestFactory.GetProcessSnapshot().Practice;
        HarmonyEvaluationResult skewed = PracticeSlotRules.EvaluateHarmonyResonance(catalog.Harmony,
            "meditation_boundless_vault", 3, 4, 750, 2_000, false,
            "cultivation_mountain_sea", 3, 4, 750, 750, false);
        _test.Eq(skewed.Tier, 1, "A severely skewed pair falls back to first harmony tier.");
        _test.True(skewed.IsSkewedFallback, "Skew fallback is observable to the caller.");

        HarmonyEvaluationResult tier4 = PracticeSlotRules.EvaluateHarmonyResonance(catalog.Harmony,
            "meditation_boundless_vault", 3, 4, 750, 750, false,
            "cultivation_mountain_sea", 3, 4, 750, 750, false);
        _test.Eq(tier4.Tier, 4, "Balanced qualified ultimate methods reach harmony tier four.");
        _test.Eq(tier4.PrimalAspect, PrimalAspectKind.AdamantBastion,
            "Tier four resolves the production primal-aspect matrix.");
    }

    private void Near(double actual, double expected, double tolerance, string message) =>
        _test.True(double.IsFinite(actual) && Math.Abs(actual - expected) <= tolerance, $"{message} actual={actual:R} expected={expected:R}");
    private void Throws<T>(Action action, string message) where T : Exception { try { action(); _test.Fail(message); } catch (T) { } }
}
