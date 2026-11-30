using System;
using System.Numerics;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_practice_state_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestDeepCopyAndBigIntegerCanonicalRoundTrip();
            TestFocusLifecycleStateRoundTrip();
            TestRejectsMalformedTrackAndFocusPayloads();
            TestUnitProgressAndPartyPlainSaveRoundTrips();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Character practice state regression"));
        }
    }

    private void TestDeepCopyAndBigIntegerCanonicalRoundTrip()
    {
        BigInteger largeWork = BigInteger.Parse(
            "9999999999999999999999999999999999999999999999999999999999999999"
        );
        CharacterPracticeState source = BuildState();
        source.Mp.InvestedWork = largeWork;
        source.Mp.RecoveryWork = BigInteger.Parse("999999999999999");
        source.Focus!.DailyWork = largeWork;
        source.Focus.DailyRecovery = largeWork - BigInteger.One;

        CharacterPracticeState copy = source.DuplicateState();
        _test.True(!ReferenceEquals(source, copy), "Duplicate should create a new character state.");
        _test.True(!ReferenceEquals(source.Mp, copy.Mp), "Duplicate should copy the MP track.");
        _test.True(!ReferenceEquals(source.Aura, copy.Aura), "Duplicate should copy the aura track.");
        _test.True(!ReferenceEquals(source.Focus, copy.Focus), "Duplicate should copy focus.");
        copy.Mp.InvestedWork = BigInteger.Zero;
        copy.Focus!.FocusId = "changed_copy";
        copy.MethodStates["meditation_deep_reservoir"].SetCustomSlotAffix(1, "");
        copy.ComprehendedAffixIds.Clear();
        _test.Eq(source.Mp.InvestedWork, largeWork, "Changing the copied work must not affect source.");
        _test.Eq(source.Focus!.FocusId, "focus-001", "Changing copied focus must not affect source.");
        _test.Eq(source.MethodStates["meditation_deep_reservoir"].GetCustomSlotAffix(1),
            (StringName)"af_gentle_slope", "Changing a copied slot must not affect the source.");
        _test.True(source.ComprehendedAffixIds.Contains("af_gentle_slope"), "Copy owns its comprehension set.");

        CharacterPracticeState restored = CharacterPracticeState.FromDictionary(
            source.ToDictionary(),
            out string reason
        );
        _test.True(restored != null, $"Canonical state should parse: {reason}");
        if (restored != null)
        {
            _test.Eq(restored.Mp.InvestedWork, largeWork, "Large invested work should round-trip exactly.");
            _test.Eq(restored.Mp.RecoveryWork, source.Mp.RecoveryWork, "Recovery work should round-trip exactly.");
            _test.Eq(restored.Focus!.DailyWork, largeWork, "Focus work should round-trip exactly.");
            _test.Eq(restored.Focus.DailyRecovery, largeWork - BigInteger.One, "Focus recovery should round-trip exactly.");
            _test.Eq(restored.Mp.ActiveMethodId, (StringName)"basic_meditation", "The explicit active pointer round-trips.");
            _test.Eq(restored.MethodStates["meditation_deep_reservoir"].MasteryCentipointRemainder,
                37, "Inactive methods retain fractional mastery.");
        }

        var plain = source.BuildPlainSnapshot();
        var plainMp = (System.Collections.Generic.Dictionary<string, object>)plain["mp"];
        _test.Eq(plainMp["invested_work"], largeWork.ToString(), "Plain snapshots should encode BigInteger as a decimal string.");
    }

    private void TestFocusLifecycleStateRoundTrip()
    {
        CharacterPracticeState state = BuildState();
        state.Focus!.Status = PracticeFocusStatus.Completed;
        state.Focus.PayoutApplied = true;

        CharacterPracticeState restored = CharacterPracticeState.FromDictionary(
            state.ToDictionary(),
            out string reason
        );
        _test.True(restored != null, $"Completed focus should parse: {reason}");
        _test.Eq(restored?.Focus?.Status, PracticeFocusStatus.Completed, "Completed focus status should persist.");
        _test.True(restored?.Focus?.PayoutApplied == true, "Completed focus records its payout as applied for idempotent recovery.");

        GDictionary invalidCompleted = state.ToDictionary();
        GDictionary invalidFocus = invalidCompleted["focus"].AsGodotDictionary();
        invalidFocus["payout_applied"] = false;
        invalidCompleted["focus"] = invalidFocus;
        AssertRejects(invalidCompleted, "Completed focus without payout applied must reject.");

        state.Focus = null;
        CharacterPracticeState noFocus = CharacterPracticeState.FromDictionary(
            state.ToDictionary(),
            out reason
        );
        _test.True(noFocus?.Focus == null, $"Nil focus should round-trip: {reason}");
    }

    private void TestRejectsMalformedTrackAndFocusPayloads()
    {
        GDictionary canonical = BuildState().ToDictionary();

        GDictionary missingTopField = Duplicate(canonical);
        missingTopField.Remove("focus");
        AssertRejects(missingTopField, "Missing required top-level field should reject.");

        GDictionary extraTopField = Duplicate(canonical);
        extraTopField["extra"] = true;
        AssertRejects(extraTopField, "Unknown top-level field should reject.");

        GDictionary wrongNextFocusType = Duplicate(canonical);
        wrongNextFocusType["next_focus_step"] = "15";
        AssertRejects(wrongNextFocusType, "Integer fields must not coerce strings.");

        GDictionary badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack.Remove("invested_work");
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Missing required track field should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["future_field"] = 1;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Unknown track field should reject.");

        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["seed_granted"] = 1;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Boolean fields must not coerce integers.");

        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["invested_work"] = 42;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "BigInteger fields must be strings.");
        AssertBadBigInteger(canonical, "01", "Leading zero should reject.");
        AssertBadBigInteger(canonical, "-1", "Negative BigInteger string should reject.");
        AssertBadBigInteger(canonical, "+1", "Signed BigInteger string should reject.");
        AssertBadBigInteger(canonical, new string('9', 65), "BigInteger strings over 64 digits should reject.");

        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["last_settled_world_step"] = -1;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Negative world step should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["pricing_threshold"] = -1;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Negative pricing threshold should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["active_method_id"] = "unknown_method";
        AssertRejects(WithTrack(canonical, "mp", badTrack), "An active pointer without a method state should reject.");
        badTrack["active_method_id"] = "basic_meditation";
        badTrack["pricing_curve_flags"] = 4;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Unknown pricing curve bits should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["work_step_remainder"] = 15;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Work remainder above 14 should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["work_step_remainder"] = -1;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Negative work remainder should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["recovery_step_remainder"] = 15;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Recovery remainder above 14 should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["recovery_step_remainder"] = -1;
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Negative recovery remainder should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["recovery_work"] = "1000000000000000";
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Recovery work at its exclusive upper bound should reject.");
        badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["pricing_threshold"] = 0;
        badTrack["invested_work"] = "1";
        AssertRejects(WithTrack(canonical, "mp", badTrack), "Zero threshold with invested work should reject.");

        GDictionary focus = (GDictionary)canonical["focus"].AsGodotDictionary().Duplicate(true);
        focus.Remove("daily_work");
        AssertRejects(WithFocus(canonical, focus), "Missing required focus field should reject.");
        focus = (GDictionary)canonical["focus"].AsGodotDictionary().Duplicate(true);
        focus["resource"] = "stamina";
        AssertRejects(WithFocus(canonical, focus), "Unknown focus resource should reject.");
        focus = (GDictionary)canonical["focus"].AsGodotDictionary().Duplicate(true);
        focus["status"] = "paused";
        AssertRejects(WithFocus(canonical, focus), "Unknown focus status should reject.");
        focus = (GDictionary)canonical["focus"].AsGodotDictionary().Duplicate(true);
        focus["focus_id"] = 123;
        AssertRejects(WithFocus(canonical, focus), "String fields must not coerce integers.");
        focus = (GDictionary)canonical["focus"].AsGodotDictionary().Duplicate(true);
        focus["completes_step"] = 4;
        AssertRejects(WithFocus(canonical, focus), "Focus completion must be exactly start plus three.");
        focus = (GDictionary)canonical["focus"].AsGodotDictionary().Duplicate(true);
        focus["threshold"] = 0;
        AssertRejects(WithFocus(canonical, focus), "Focus threshold must be positive.");
        focus = (GDictionary)canonical["focus"].AsGodotDictionary().Duplicate(true);
        focus["payout_applied"] = true;
        AssertRejects(WithFocus(canonical, focus), "Running focus cannot have applied payout.");
    }

    private void TestUnitProgressAndPartyPlainSaveRoundTrips()
    {
        UnitProgress sourceProgress = new()
        {
            unit_id = "hero",
            display_name = "Hero",
            character_level = 0,
            PracticeState = BuildState(),
        };
        sourceProgress.SetSkillProgress(new UnitSkillProgress { skill_id = "basic_meditation", is_learned = true });
        sourceProgress.SetSkillProgress(new UnitSkillProgress { skill_id = "meditation_deep_reservoir", is_learned = true, skill_level = 3 });
        using var oldVersion = sourceProgress.ToDictionary();
        oldVersion["version"] = 3;
        _test.True(UnitProgress.FromDictionary(oldVersion) == null, "The old UnitProgress schema is rejected.");
        using var missingMethod = sourceProgress.ToDictionary();
        missingMethod["skills"].AsGodotDictionary().Remove("basic_meditation");
        _test.True(UnitProgress.FromDictionary(missingMethod) == null, "An active pointer cannot name an unlearned skill.");
        var capped = sourceProgress.DuplicateState();
        capped.unit_base_attributes.SetAttributeValue("mp_max", 150);
        capped.PracticeState.Mp.PricingCurveFlags = (int)PracticeCurveFlags.HorizonBreach;
        capped.PracticeState.Mp.InvestedWork = PracticeGrowthRules.Price(150, 150, PracticeCurveFlags.HorizonBreach);
        using var badWork = capped.ToDictionary();
        _test.True(UnitProgress.FromDictionary(badWork) == null, "The saved curve's next point price bounds unfinished work.");
        UnitProgress restoredProgress = UnitProgress.FromDictionary(
            sourceProgress.ToDictionary(),
            out string unitReason
        );
        _test.True(restoredProgress != null, $"Nested UnitProgress state should parse: {unitReason}");
        _test.Eq(
            restoredProgress?.PracticeState.Mp.InvestedWork,
            sourceProgress.PracticeState.Mp.InvestedWork,
            "UnitProgress dictionary should retain practice work."
        );

        PartyState party = new()
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
        };
        party.SetMemberState(new PartyMemberState
        {
            member_id = "hero",
            display_name = "Hero",
            progression = sourceProgress,
        });

        using var plainLease = RuntimePlainPayload.ProjectDictionaryLease(
            party.BuildSaveSnapshotPlain(),
            "practice_state_save",
            LifetimeDomain.Request,
            "practice_state_save"
        );
        PartyState restoredParty = PartyState.FromDictionary(plainLease.Value, out string partyReason);
        _test.True(restoredParty != null, $"Party plain snapshot should restore: {partyReason}");
        CharacterPracticeState restoredPractice = restoredParty?.GetMemberState("hero")?.progression?.PracticeState;
        _test.Eq(
            restoredPractice?.Aura.InvestedWork,
            sourceProgress.PracticeState.Aura.InvestedWork,
            "Party plain save snapshot should retain nested aura work."
        );
        _test.Eq(
            restoredPractice?.Focus?.FocusId,
            sourceProgress.PracticeState.Focus?.FocusId,
            "Party plain save snapshot should retain nested focus."
        );
    }

    private static CharacterPracticeState BuildState()
    {
        var state = new CharacterPracticeState
        {
            Mp = new PracticeTrackState
            {
                ActiveMethodId = "basic_meditation",
                LastSettledWorldStep = 20,
                SeedGranted = true,
                PricingThreshold = 150,
                InvestedWork = new BigInteger(31),
                WorkStepRemainder = 7,
                RecoveryWork = new BigInteger(12),
                RecoveryStepRemainder = 4,
            },
            Aura = new PracticeTrackState
            {
                LastSettledWorldStep = 18,
                PricingThreshold = 120,
                InvestedWork = new BigInteger(22),
                WorkStepRemainder = 2,
                RecoveryWork = new BigInteger(8),
                RecoveryStepRemainder = 9,
            },
            NextFocusStep = 21,
            Focus = new PracticeFocusState
            {
                FocusId = "focus-001",
                SkillId = "basic_meditation",
                Resource = PracticeGrowthResource.Mp,
                StartStep = 20,
                CompletesStep = 23,
                Status = PracticeFocusStatus.Running,
                PayoutApplied = false,
                Threshold = 150,
                DailyWork = new BigInteger(17),
                DailyRecovery = new BigInteger(3),
            },
        };
        state.GetOrCreateMethodState("basic_meditation");
        var inactive = state.GetOrCreateMethodState("meditation_deep_reservoir");
        inactive.MasteryCentipointRemainder = 37;
        inactive.SetCustomSlotAffix(1, "af_gentle_slope");
        state.ComprehendedAffixIds.Add("af_gentle_slope");
        return state;
    }

    private void AssertBadBigInteger(GDictionary canonical, string value, string message)
    {
        GDictionary badTrack = (GDictionary)canonical["mp"].AsGodotDictionary().Duplicate(true);
        badTrack["invested_work"] = value;
        AssertRejects(WithTrack(canonical, "mp", badTrack), message);
    }

    private void AssertRejects(GDictionary payload, string message)
    {
        CharacterPracticeState rejected = CharacterPracticeState.FromDictionary(payload, out _);
        _test.True(rejected == null, message);
    }

    private static GDictionary WithTrack(GDictionary source, string track, GDictionary trackValue)
    {
        GDictionary copy = Duplicate(source);
        copy[track] = trackValue;
        return copy;
    }

    private static GDictionary WithFocus(GDictionary source, GDictionary focusValue)
    {
        GDictionary copy = Duplicate(source);
        copy["focus"] = focusValue;
        return copy;
    }

    private static GDictionary Duplicate(GDictionary source) => (GDictionary)source.Duplicate(true);
}
