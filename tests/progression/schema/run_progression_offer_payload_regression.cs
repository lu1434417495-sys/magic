using System;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_progression_offer_payload_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProgressionDeltaOwnsPromotionOffer();
            TestPendingChoiceRejectsMalformedSelection();
            TestDeltaRejectsMalformedEnvelope();
            TestDeltaRejectsMalformedEntries();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected promotion-offer payload exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Progression offer payload regression"));
        }
    }

    private void TestProgressionDeltaOwnsPromotionOffer()
    {
        PendingProfessionChoice source = MakeChoice();
        var delta = new CharacterProgressionDelta { member_id = "hero", needs_promotion_modal = true };
        delta.AddPendingProfessionChoice(source);
        source.SetTargetRank("warden", 3);
        source.AddCandidateProfessionId("rogue");

        using GDictionary payload = delta.ToDictionary();
        var restored = CharacterProgressionDelta.FromDictionary(payload);
        _test.True(restored != null && restored.needs_promotion_modal, "Promotion modal requirement survives the wire boundary");
        var choice = restored?.PendingProfessionChoicesTyped.Single();
        _test.True(choice is not null && choice.TryGetTargetRank("warden", out int rank) && rank == 2,
            "The delta keeps the target rank at the time the offer was captured");
        _test.Eq(choice?.CandidateProfessionIdsTyped.Count, 1, "The captured offer keeps only its original candidate");
        _test.True(choice?.DefaultSelection.SelectionEquals(MakeChoice().DefaultSelection) == true,
            "The payload restores the prompt, growth trigger, target rank, and selected skills");
    }

    private void TestPendingChoiceRejectsMalformedSelection()
    {
        foreach ((string field, Variant value) in new (string, Variant)[]
        {
            ("trigger_skill_ids", "ward"),
            ("candidate_profession_ids", "warden"),
            ("target_rank_map", 2),
            ("qualifier_skill_pool_ids", "ward"),
            ("assignable_skill_candidate_ids", "guard"),
            ("required_qualifier_count", -1),
            ("required_assigned_core_count", "-1"),
            ("selection", false),
        })
        {
            using GDictionary payload = MakeChoice().ToDictionary();
            payload[field] = value;
            _test.True(PendingProfessionChoice.FromDictionary(payload) == null, $"Offer decoder rejects invalid {field}");
        }

        using GArray duplicateSkills = new() { "ward", "ward" };
        using GArray emptyId = new() { "" };
        using GArray nonId = new() { 2 };
        foreach ((string field, GArray values) in new[]
        {
            ("trigger_skill_ids", duplicateSkills),
            ("candidate_profession_ids", emptyId),
            ("qualifier_skill_pool_ids", nonId),
            ("assignable_skill_candidate_ids", emptyId),
        })
        {
            using GDictionary payload = MakeChoice().ToDictionary();
            payload[field] = values;
            _test.True(PendingProfessionChoice.FromDictionary(payload) == null, $"Offer rejects invalid member of {field}");
        }

        using GDictionary badRank = MakeChoice().ToDictionary();
        using GDictionary ranks = badRank["target_rank_map"].AsGodotDictionary();
        ranks["warden"] = -1;
        _test.True(PendingProfessionChoice.FromDictionary(badRank) == null, "Offer rejects a negative target rank");
        ranks["warden"] = 2;
        ranks[44] = 2;
        _test.True(PendingProfessionChoice.FromDictionary(badRank) == null, "Offer rejects a numeric profession ID");

        using GDictionary invalidPick = MakeChoice().ToDictionary();
        using GDictionary selection = invalidPick["selection"].AsGodotDictionary();
        selection["target_rank"] = 0;
        _test.True(PendingProfessionChoice.FromDictionary(invalidPick) == null, "Offer rejects an invalid embedded promotion request");
        invalidPick.Remove("required_assigned_core_count");
        invalidPick["unexpected"] = 0;
        _test.True(PendingProfessionChoice.FromDictionary(invalidPick) == null, "Unknown keys cannot substitute for required offer fields");
    }

    private void TestDeltaRejectsMalformedEnvelope()
    {
        var delta = new CharacterProgressionDelta { member_id = "hero", character_level_before = 4, character_level_after = 5 };
        foreach (string field in new[]
        {
            "member_id", "leveled_skill_ids", "granted_skill_ids", "changed_profession_ids",
            "character_level_before", "character_level_after", "pending_profession_choices",
            "needs_promotion_modal", "unlocked_achievement_ids", "mastery_changes",
            "knowledge_changes", "attribute_changes", "racial_growth_points_granted",
        })
        {
            using GDictionary payload = delta.ToDictionary();
            payload.Remove(field);
            _test.True(CharacterProgressionDelta.FromDictionary(payload) == null,
                $"A missing {field} invalidates the whole delta");
        }

        using GDictionary negativeGrant = delta.ToDictionary();
        negativeGrant["racial_growth_points_granted"] = -1;
        _test.True(CharacterProgressionDelta.FromDictionary(negativeGrant) == null, "Negative awarded growth is rejected");
        negativeGrant["racial_growth_points_granted"] = 0;
        negativeGrant["needs_promotion_modal"] = 1;
        _test.True(CharacterProgressionDelta.FromDictionary(negativeGrant) == null, "A numeric flag is rejected");
    }

    private void TestDeltaRejectsMalformedEntries()
    {
        var delta = new CharacterProgressionDelta
        {
            member_id = "hero",
            character_level_before = 4,
            character_level_after = 5,
        };
        delta.AddAttributeChange(new CharacterAttributeChangeFact("strength", "Strength", 1, "Training"));
        using GDictionary payload = delta.ToDictionary();
        var restored = CharacterProgressionDelta.FromDictionary(payload);
        _test.True(restored != null && restored.AttributeChangesTyped.Single().ProgressBefore == null,
            "An attribute award can omit practice progress");
        using GArray attributes = payload["attribute_changes"].AsGodotArray();
        using GDictionary attribute = attributes[0].AsGodotDictionary();
        foreach (string optionalCounter in new[] { "progress_delta", "progress_before", "progress_after", "attribute_before", "attribute_after" })
        {
            attribute[optionalCounter] = "1";
            _test.True(CharacterProgressionDelta.FromDictionary(payload) == null,
                $"The delta rejects a non-integer {optionalCounter}");
            attribute.Remove(optionalCounter);
        }

        using GArray malformedRows = new() { true };
        foreach (string field in new[] { "mastery_changes", "knowledge_changes", "attribute_changes" })
        {
            using GDictionary bad = delta.ToDictionary();
            bad[field] = malformedRows;
            _test.True(CharacterProgressionDelta.FromDictionary(bad) == null,
                $"The delta rejects a malformed row in {field}");
        }
    }

    private static PendingProfessionChoice MakeChoice()
    {
        var choice = new PendingProfessionChoice
        {
            required_qualifier_count = 1,
            required_assigned_core_count = 1,
            DefaultSelection = new PromotionCommitRequest("ward", 2,
                new StringName[] { "guard" }, new StringName[] { "ward" }, "hero-promotion"),
        };
        choice.AddTriggerSkillId("ward");
        choice.AddCandidateProfessionId("warden");
        choice.AddQualifierSkillPoolId("ward");
        choice.AddAssignableSkillCandidateId("guard");
        choice.SetTargetRank("warden", 2);
        return choice;
    }
}
