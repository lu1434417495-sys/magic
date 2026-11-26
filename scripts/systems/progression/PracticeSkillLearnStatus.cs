using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed class PracticeSkillLearnStatus
{
    public readonly bool IsPracticeSkill;
    public readonly StringName TrackType;
    public readonly bool CanLearn;
    public bool NeedsReplacement => false;
    public readonly StringName ExistingSkillId;
    public int PredictedLevel => 0;
    public readonly string ErrorCode;

    private PracticeSkillLearnStatus(
        bool isPracticeSkill,
        StringName trackType,
        bool canLearn,
        StringName existingSkillId,
        string errorCode
    )
    {
        IsPracticeSkill = isPracticeSkill;
        TrackType = trackType;
        CanLearn = canLearn;
        ExistingSkillId = existingSkillId;
        ErrorCode = errorCode ?? "";
    }

    public static PracticeSkillLearnStatus NonPractice() =>
        new(false, "", false, "", "");

    public static PracticeSkillLearnStatus Practice(
        StringName trackType,
        bool canLearn,
        StringName existingSkillId,
        string errorCode = ""
    ) =>
        new(true, trackType, canLearn, existingSkillId, errorCode);

    public GDictionary ToCanLearnDictionary()
    {
        var result = new GDictionary
        {
            ["can_learn"] = CanLearn,
            ["needs_replacement"] = NeedsReplacement,
            ["existing_skill_id"] = ExistingSkillId,
        };
        if (!string.IsNullOrEmpty(ErrorCode))
            result["error_code"] = ErrorCode;
        return result;
    }

    public GDictionary ToLearnedStatusDictionary()
    {
        if (!IsPracticeSkill)
        {
            return new GDictionary
            {
                ["is_practice_skill"] = false,
                ["track_type"] = "",
                ["is_learned_direct"] = false,
                ["needs_replacement"] = false,
                ["existing_skill_id"] = "",
                ["predicted_level"] = 0,
            };
        }

        var result = ToCanLearnDictionary();
        result["is_practice_skill"] = true;
        result["track_type"] = TrackType;
        result["is_learned_direct"] = ErrorCode == "practice_already_learned";
        result["predicted_level"] = PredictedLevel;
        return result;
    }
}
