using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_profession_gate_reachability_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly IReadOnlyDictionary<StringName, SkillDefinition> NoSkills =
        new Dictionary<StringName, SkillDefinition>();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestReachableRankChain();
            TestCrossRankCycle();
            TestInvalidGateDiagnostics();
            TestPromotionRuntimePrerequisites();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected profession gate exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Profession gate reachability regression"));
        }
    }

    private void TestReachableRankChain()
    {
        var foundation = Profession("z_foundation", ranks: new[] { Rank(2, Gate("z_foundation", 1)) });
        var intermediate = Profession("m_intermediate", unlock: Unlock(Gate("z_foundation", 2)));
        var advanced = Profession("a_advanced", unlock: Unlock(Gate("m_intermediate", 1, "active_only")));

        var errors = Validate(advanced, intermediate, foundation);
        _test.Eq(errors.Count, 0, $"Multi-step rank chain remains reachable: {string.Join(" | ", errors)}");
    }

    private void TestCrossRankCycle()
    {
        var recruit = Profession("recruit", unlock: Unlock(Gate("mentor", 2)));
        var mentor = Profession(
            "mentor",
            ranks: new[] { Rank(2, Gate("recruit", 1, "historical")) },
            visibility: "ignore_when_hidden"
        );

        var errors = Validate(recruit, mentor);
        _test.Eq(errors.Count, 2, "A cycle between an unlock and a later promotion identifies both blocked gates");
        AssertDiagnostic(errors, "mentor@2 in unlock.required_profession_ranks (check_mode=active_only)");
        AssertDiagnostic(errors, "recruit@1 in rank_2.required_profession_ranks (check_mode=historical)");
    }

    private void TestInvalidGateDiagnostics()
    {
        var foundation = Profession("foundation");
        var blocked = Profession(
            "blocked",
            unlock: Unlock(
                new("", 1, ""),
                new("missing", 1, ""),
                new("foundation", 0, ""),
                new("foundation", 2, ""),
                new("blocked", 1, ""),
                new("foundation", 1, "unsupported")
            ),
            ranks: new[] { Rank(2, Gate("blocked", 2)) }
        );

        var errors = Validate(blocked, foundation);
        _test.Eq(errors.Count, 7, "Malformed gates each report a field-level error");
        AssertDiagnostic(errors, "empty profession gate");
        AssertDiagnostic(errors, "missing profession missing");
        AssertDiagnostic(errors, "non-positive min_rank 0");
        AssertDiagnostic(errors, "foundation max_rank is 1");
        AssertDiagnostic(errors, "cannot require itself in unlock");
        AssertDiagnostic(errors, "unsupported gate check_mode unsupported");
        AssertDiagnostic(errors, "rank_2.required_profession_ranks cannot require self rank 2");
    }

    private void TestPromotionRuntimePrerequisites()
    {
        StringName strength = UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength);
        var history = new ProfessionRankGateDefinition("mentor", 2, "historical");
        var unlock = new ProfessionPromotionRequirementDefinition(
            Array.Empty<StringName>(),
            Array.Empty<TagRequirementDefinition>(),
            new[] { history },
            new[] { new AttributeRequirementDefinition(strength, 12, 20) },
            new[] { new ReputationRequirementDefinition("guild_standing", 2, 5) },
            false
        );
        var pupil = Profession("pupil", unlock, new[] { Rank(2, Gate("mentor", 2, "active_only")) }, knowledge: "guild_training");
        var mentor = Profession("mentor", ranks: new[] { Rank(2) });
        var progress = new UnitProgress();
        var service = new ProfessionRuleService();
        service.Setup(progress, NoSkills, Index(pupil, mentor));

        _test.False(service.EvaluatePromotionPrerequisites("pupil", 1), "An advanced profession requires knowledge");
        progress.LearnKnowledge("guild_training");
        _test.False(service.EvaluatePromotionPrerequisites("pupil", 1), "Knowledge alone does not satisfy the dependency rank");
        progress.SetProfessionProgress(new UnitProfessionProgress { profession_id = "mentor", rank = 2, is_hidden = true });
        progress.reputation_state.SetReputationValue("guild_standing", 2);
        progress.unit_base_attributes.SetAttributeValue(strength, 11);
        _test.False(service.EvaluatePromotionPrerequisites("pupil", 1), "Historical rank still requires the attribute bound");
        progress.unit_base_attributes.SetAttributeValue(strength, 12);
        progress.reputation_state.SetReputationValue("guild_standing", 1);
        _test.False(service.EvaluatePromotionPrerequisites("pupil", 1), "Attribute and historical rank still require reputation");
        progress.reputation_state.SetReputationValue("guild_standing", 2);
        _test.True(service.EvaluatePromotionPrerequisites("pupil", 1), "Historical dependency accepts hidden attained rank");
        _test.False(service.EvaluatePromotionPrerequisites("pupil", 2), "Rank two cannot skip the unlock transition");
        progress.SetProfessionProgress(new UnitProfessionProgress { profession_id = "pupil", rank = 1, is_active = true });
        _test.False(service.EvaluatePromotionPrerequisites("pupil", 2), "Active dependency rejects a hidden mentor");
        progress.SetProfessionProgress(new UnitProfessionProgress { profession_id = "mentor", rank = 2, is_active = true });
        _test.True(service.EvaluatePromotionPrerequisites("pupil", 2), "Active mentor permits the next rank");
        _test.False(service.EvaluatePromotionPrerequisites("pupil", 1), "An attained rank cannot be promoted to again");
    }

    private void AssertDiagnostic(IReadOnlyList<string> errors, string fragment) =>
        _test.True(errors.Any(error => error.Contains(fragment, StringComparison.Ordinal)),
            $"Expected profession diagnostic containing '{fragment}': {string.Join(" | ", errors)}");

    private static IReadOnlyList<string> Validate(params ProfessionDefinition[] definitions) =>
        ProfessionContentRegistry.ValidateDefinitions(Index(definitions), NoSkills);

    private static IReadOnlyDictionary<StringName, ProfessionDefinition> Index(params ProfessionDefinition[] definitions) =>
        definitions.ToDictionary(definition => definition.ProfessionId);

    private static ProfessionDefinition Profession(
        string id,
        ProfessionPromotionRequirementDefinition unlock = null,
        ProfessionRankRequirementDefinition[] ranks = null,
        string visibility = "count_when_hidden",
        ProfessionActiveConditionDefinition[] conditions = null,
        ProfessionGrantedSkillDefinition[] grantedSkills = null,
        int? maxRank = null,
        string knowledge = ""
    ) => new(
        id, id, "", maxRank ?? (ranks == null ? 1 : 2), 6, "full", knowledge.Length == 0, knowledge,
        unlock, ranks ?? Array.Empty<ProfessionRankRequirementDefinition>(),
        grantedSkills ?? Array.Empty<ProfessionGrantedSkillDefinition>(), Array.Empty<AttributeModifierDefinition>(),
        conditions ?? Array.Empty<ProfessionActiveConditionDefinition>(), "auto", visibility
    );

    private static ProfessionPromotionRequirementDefinition Unlock(params ProfessionRankGateDefinition[] gates) =>
        new(Array.Empty<StringName>(), Array.Empty<TagRequirementDefinition>(), gates,
            Array.Empty<AttributeRequirementDefinition>(), Array.Empty<ReputationRequirementDefinition>(), false);

    private static ProfessionRankRequirementDefinition Rank(int target, params ProfessionRankGateDefinition[] gates) =>
        new(target, Array.Empty<TagRequirementDefinition>(), gates,
            Array.Empty<AttributeRequirementDefinition>(), Array.Empty<ReputationRequirementDefinition>());

    private static ProfessionRankGateDefinition Gate(string profession, int rank, string mode = "") =>
        new(profession, rank, mode);
}
