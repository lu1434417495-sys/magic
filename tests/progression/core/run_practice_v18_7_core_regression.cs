#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_practice_v18_7_core_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            VerifyUnchangedThresholdReprice();
            VerifyCurveSwitchRepriceSafety();
            VerifyImprintAndSlotValidationRules();
            VerifyV34StrictSerializationRoundTrip();
            VerifyPostBattlePracticeWriteback();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Practice v18.7 core regression"));
        }
    }

    private void VerifyUnchangedThresholdReprice()
    {
        var human = new PermanentSixDimensions(10, 10, 10, 10, 16, 14);
        int mpThreshold = PracticeGrowthRules.Threshold(
            PracticeGrowthResource.Mp,
            human,
            100,
            100
        );
        const int capacity = 440;
        BigInteger invested = PracticeGrowthRules.Price(
            capacity,
            mpThreshold,
            PracticeCurveFlags.GentleSlope
        ) / 3;
        BigInteger unchanged = PracticeGrowthRules.Reprice(
            invested,
            mpThreshold,
            PracticeCurveFlags.GentleSlope,
            mpThreshold,
            PracticeCurveFlags.GentleSlope,
            capacity
        );
        _test.Eq(unchanged, invested, "Switching methods or slots without changing S or curve flags has zero repricing delta.");
    }

    private void VerifyCurveSwitchRepriceSafety()
    {
        const int threshold = 500;
        const int capacity = 440;
        BigInteger standardPrice = PracticeGrowthRules.Price(
            capacity,
            threshold,
            PracticeCurveFlags.None
        );
        BigInteger repriced = PracticeGrowthRules.Reprice(
            standardPrice - 1,
            threshold,
            PracticeCurveFlags.None,
            threshold,
            PracticeCurveFlags.GentleSlope,
            capacity
        );
        BigInteger gentlePrice = PracticeGrowthRules.Price(
            capacity,
            threshold,
            PracticeCurveFlags.GentleSlope
        );
        _test.True(
            repriced >= BigInteger.Zero && repriced < gentlePrice,
            "Curve repricing stays strictly below the next-point price."
        );

        BigInteger chunk = PracticeGrowthRules.FineUnitsPerWork * 12;
        PracticeGrowthAdvanceResult first = PracticeGrowthRules.AddWork(
            400,
            BigInteger.Zero,
            threshold,
            chunk,
            PracticeCurveFlags.HorizonBreach
        );
        PracticeGrowthAdvanceResult second = PracticeGrowthRules.AddWork(
            first.Capacity,
            first.InvestedWork,
            threshold,
            chunk,
            PracticeCurveFlags.HorizonBreach
        );
        PracticeGrowthAdvanceResult combined = PracticeGrowthRules.AddWork(
            400,
            BigInteger.Zero,
            threshold,
            chunk * 2,
            PracticeCurveFlags.HorizonBreach
        );
        _test.Eq(second.Capacity, combined.Capacity, "Telescoping capacity is batch invariant.");
        _test.Eq(second.InvestedWork, combined.InvestedWork, "Telescoping remainder is batch invariant.");
    }

    private void VerifyImprintAndSlotValidationRules()
    {
        PracticeCatalogDefinition catalog = GameSessionTestFactory.GetProcessSnapshot().Practice;
        PracticeMethodDefinition basic = catalog.Methods[new StringName("basic_meditation")];
        PracticeMethodDefinition advanced = catalog.Methods[new StringName("meditation_ordered_mind")];
        var comprehended = new HashSet<StringName>();

        PracticeSlotRules.ImprintMaxLevelAffixes(basic, 0, comprehended);
        _test.True(comprehended.Contains("af_spring_march"), "A max-level basic method imprints its signature slot.");

        PracticeSlotRules.ImprintMaxLevelAffixes(advanced, 2, comprehended);
        _test.False(comprehended.Contains("af_silent_chant"), "An advanced signature remains exclusive.");
        _test.True(
            comprehended.Contains("af_delusion_reflect")
                && comprehended.Contains("af_mirror_reroll"),
            "A max-level advanced method imprints its authored free slots."
        );

        comprehended.Add("af_void_cataclysm");
        comprehended.Add("af_dying_spark");
        var state = new PracticeMethodState { MethodId = advanced.SkillId };
        bool accepted = PracticeSlotRules.ValidateSlotOverride(
            advanced,
            2,
            5,
            state,
            comprehended,
            catalog.Affixes,
            PracticeGrowthResource.Mp,
            2,
            "af_void_cataclysm",
            out string errorCode
        );
        _test.False(accepted, "A regular keystone cannot use an advanced method's third slot.");
        _test.Eq(errorCode, "practice_keystone_requires_ultimate_slot4", "The keystone guard exposes its stable error code.");
        _test.True(
            PracticeSlotRules.ValidateSlotOverride(
                advanced,
                2,
                5,
                state,
                comprehended,
                catalog.Affixes,
                PracticeGrowthResource.Mp,
                1,
                "af_dying_spark",
                out _
            ),
            "Dying Spark retains its explicit advanced second-slot exception."
        );
    }

    private void VerifyV34StrictSerializationRoundTrip()
    {
        _test.Eq(SaveSchemaVersions.SaveVersion, 34, "The strict practice payload ships in save version 34.");
        var state = new CharacterPracticeState
        {
            NextFocusStep = 30,
            PostBattleWeaknessSteps = 6,
        };
        state.Mp.ActiveMethodId = "meditation_ordered_mind";
        state.Mp.AttunementRemainingSteps = 12;
        state.Mp.PricingThreshold = 320;
        state.Mp.PricingCurveFlags = (int)PracticeCurveFlags.GentleSlope;
        state.Mp.InvestedWork = BigInteger.Parse("123456789012345");
        state.ComprehendedAffixIds.Add("af_dying_spark");
        PracticeMethodState method = state.GetOrCreateMethodState("meditation_ordered_mind");
        method.MasteryCentipointRemainder = 75;
        method.SetCustomSlotAffix(1, "af_dying_spark");

        using GDictionary payload = state.ToDictionary();
        CharacterPracticeState? decoded = CharacterPracticeState.FromDictionary(
            payload,
            out string reason
        );
        _test.True(decoded != null, $"The canonical v34 practice payload round-trips: {reason}");
        _test.Eq(decoded?.Mp.ActiveMethodId, (StringName)"meditation_ordered_mind", "The active method round-trips.");
        _test.Eq(decoded?.Mp.AttunementRemainingSteps, 12, "Attunement round-trips.");
        _test.Eq(
            decoded?.MethodStates["meditation_ordered_mind"].GetCustomSlotAffix(1),
            (StringName)"af_dying_spark",
            "The free-slot override round-trips."
        );

        using GDictionary corrupted = state.ToDictionary();
        using GDictionary methods = corrupted["method_states"].AsGodotDictionary();
        using GDictionary methodPayload = methods["meditation_ordered_mind"].AsGodotDictionary();
        using GArray slots = methodPayload["custom_slot_affix_ids"].AsGodotArray();
        slots[0] = "af_spring_march";
        _test.True(
            CharacterPracticeState.FromDictionary(corrupted, out _) == null,
            "A non-empty locked signature override is strictly rejected."
        );
    }

    private void VerifyPostBattlePracticeWriteback()
    {
        var member = new PartyMemberState
        {
            member_id = "practice_writeback_hero",
            progression = new UnitProgress { unit_id = "practice_writeback_hero" },
        };
        member.progression.unit_base_attributes.SetAttributeValue(AttributeService.AURA_MAX, 100);
        member.SetVitals(100, 80, 100);
        var party = new PartyState();
        party.SetMemberState(member);
        var attributes = new AttributeSnapshot();
        attributes.SetValue(AttributeService.HP_MAX, 100);
        attributes.SetValue(AttributeService.MP_MAX, 80);
        attributes.SetValue(AttributeService.AURA_MAX, 100);
        var auraPractice = new PracticeTrackSnapshot
        {
            Resource = PracticeGrowthResource.Aura,
            Threshold = 500,
            CurveFlags = PracticeCurveFlags.None,
            WorkFine = PracticeGrowthRules.FineUnitsPerWork * 100,
        };
        var service = new CharacterBattleWritebackService();
        service.Setup(party, _ => attributes, (_, _) => auraPractice);

        BattleResourceCommitResult committed = service.CommitResources(
            member.member_id,
            75,
            50,
            60,
            new BattlePracticeWritebackSummary(
                true,
                WorldTimeSystem.StepsPerDay * 2,
                true,
                true,
                30,
                25
            )
        );
        _test.True(committed.Ok, "A surviving member accepts practice-aware resource writeback.");
        _test.Eq(member.progression.PracticeState.PostBattleWeaknessSteps, 15, "Dying Spark writes back fifteen weakness steps.");
        _test.Eq(member.progression.PracticeState.Aura.TemperCountToday, 1, "An arduous winning battle consumes one daily temper grant.");
        _test.True(
            member.progression.PracticeState.Aura.InvestedWork > BigInteger.Zero
                || member.progression.unit_base_attributes.GetAttributeValue(AttributeService.AURA_MAX) > 100,
            "Battle Temper applies thirty-five percent of one day's aura work."
        );

        for (int grant = 1; grant < 3; grant++)
        {
            service.CommitResources(
                member.member_id,
                75,
                50,
                60,
                new BattlePracticeWritebackSummary(
                    true,
                    WorldTimeSystem.StepsPerDay * 2,
                    false,
                    true,
                    30,
                    0
                )
            );
        }
        int capacityAtCap = member.progression.unit_base_attributes.GetAttributeValue(AttributeService.AURA_MAX);
        BigInteger workAtCap = member.progression.PracticeState.Aura.InvestedWork;
        service.CommitResources(
            member.member_id,
            75,
            50,
            60,
            new BattlePracticeWritebackSummary(
                true,
                WorldTimeSystem.StepsPerDay * 2,
                false,
                true,
                30,
                0
            )
        );
        _test.Eq(member.progression.PracticeState.Aura.TemperCountToday, 3, "Battle Temper is capped at three grants per day.");
        _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(AttributeService.AURA_MAX), capacityAtCap, "The fourth same-day battle adds no capacity.");
        _test.Eq(member.progression.PracticeState.Aura.InvestedWork, workAtCap, "The fourth same-day battle adds no pending work.");
        service.Clear();
    }
}
