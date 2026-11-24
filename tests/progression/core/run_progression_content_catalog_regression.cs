using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_progression_content_catalog_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { TestCatalogIsolationAndAttributeBinding(); TestAttributeValuesAndModuleLifetime(); }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally { RequestTestExit(_test.Finish("Progression content catalog regression")); }
    }

    private void TestCatalogIsolationAndAttributeBinding()
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        var skill = content.Skills.First();
        var profession = content.Professions.First();
        var skills = new Dictionary<StringName, SkillDefinition> { [skill.Key] = skill.Value, [""] = skill.Value, ["missing"] = null };
        var professions = new Dictionary<StringName, ProfessionDefinition> { [profession.Key] = profession.Value };
        var catalog = ProgressionContentCatalog.Create(skills, professions);
        skills.Clear(); professions.Clear();
        _test.True(catalog.Skills.ContainsKey(skill.Key), "Frozen catalog isolates source mutation.");
        _test.False(catalog.Skills.ContainsKey(""), "Empty keys are filtered.");
        _test.False(catalog.Skills.ContainsKey("missing"), "Null values are filtered.");
        _test.True(catalog.Professions.ContainsKey(profession.Key), "Profession snapshot survives source mutation.");
        bool rejected = false;
        try { ((IDictionary<StringName, SkillDefinition>)catalog.Skills).Clear(); }
        catch (NotSupportedException) { rejected = true; }
        _test.True(rejected, "Shared index is not writable through dictionary interface.");

        var trusted = new AttributeSourceContext { skill_definitions = catalog.Skills,
            profession_defs = catalog.Professions, TrustedProgressionCatalog = catalog };
        var attributes = new AttributeService();
        attributes.SetupContext(trusted);
        _test.True(ReferenceEquals(trusted.skill_definitions, catalog.Skills), "Trusted skill index remains shared.");
        _test.True(ReferenceEquals(trusted.profession_defs, catalog.Professions), "Trusted profession index remains shared.");
        var mutable = new Dictionary<StringName, SkillDefinition> { [skill.Key] = skill.Value };
        trusted.skill_definitions = mutable;
        attributes.SetupContext(trusted);
        _test.False(ReferenceEquals(trusted.skill_definitions, mutable), "Replacing one trusted field falls back to defensive copying.");
        mutable.Clear();
        _test.True(trusted.skill_definitions.ContainsKey(skill.Key), "Attribute setup isolates mutable inputs.");

        StringName learnId = "catalog_fixture_skill";
        SkillDefinition learnable = TestSkillDefinitionProjection.BuildSkill(learnId, learnSource: "book");
        var mutableSkills = new Dictionary<StringName, SkillDefinition> { [learnId] = learnable };
        var shared = ProgressionContentCatalog.Create(mutableSkills, null);
        var factory = new ProgressionServiceFactory();
        var firstProgress = new UnitProgress();
        var secondProgress = new UnitProgress();
        ProgressionService first = factory.Build(firstProgress, shared);
        ProgressionService second = factory.Build(secondProgress, shared);
        first.SetupDefinitions(firstProgress, new Dictionary<StringName, SkillDefinition>(),
            new Dictionary<StringName, ProfessionDefinition>());
        _test.True(second.CanLearnSkill(learnId), "Another borrower retains the learnable skill after first rebind.");
        _test.True(second.LearnSkill(learnId), "Another borrower can learn after first rebind.");
        _test.True(secondProgress.GetSkillProgress(learnId)?.is_learned ?? false, "Learning updates its own unit.");
        _test.False(firstProgress.GetSkillProgress(learnId)?.is_learned ?? false, "Learning does not mutate the other unit.");
        var ordinaryProgress = new UnitProgress();
        var ordinary = new ProgressionService();
        ordinary.SetupDefinitions(ordinaryProgress, mutableSkills, null);
        mutableSkills.Clear();
        _test.True(ordinary.CanLearnSkill(learnId), "Public setup isolates the caller's mutable dictionary.");
        _test.True(ordinary.LearnSkill(learnId), "Public setup can learn after source mutation.");
        _test.False(firstProgress.GetSkillProgress(learnId)?.is_learned ?? false, "Ordinary setup preserves unit isolation.");
    }
    private void TestAttributeValuesAndModuleLifetime()
    {
        StringName id = "catalog_attribute_fixture";
        SkillDefinition plusTwo = AttributeSkill(id, 2);
        SkillDefinition plusFive = AttributeSkill(id, 5);
        var input = new Dictionary<StringName, SkillDefinition> { [id] = plusTwo };
        var progress = new UnitProgress { unit_id = "catalog_hero", display_name = "Hero" };
        progress.unit_base_attributes.SetAttributeValue("strength", 10);
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = id, is_learned = true });
        var catalog = ProgressionContentCatalog.Create(input, null);
        var trusted = new AttributeSourceContext { unit_progress = progress, skill_definitions = catalog.Skills,
            profession_defs = catalog.Professions, TrustedProgressionCatalog = catalog };
        var ordinary = new AttributeSourceContext { unit_progress = progress, skill_definitions = input };
        var trustedService = new AttributeService(); trustedService.SetupContext(trusted);
        var ordinaryService = new AttributeService(); ordinaryService.SetupContext(ordinary);
        _test.Eq(trustedService.GetTotalValue("strength"), 12, "Trusted catalog contributes the authored modifier.");
        _test.Eq(ordinaryService.GetTotalValue("strength"), 12, "Ordinary context gives the same attribute value.");
        var replacement = new Dictionary<StringName, SkillDefinition> { [id] = plusFive };
        trusted.skill_definitions = replacement;
        trustedService.SetupContext(trusted);
        _test.Eq(trustedService.GetTotalValue("strength"), 15, "Replaced map changes the computed attribute after setup.");
        replacement.Clear();
        trustedService.InvalidateSnapshot();
        _test.Eq(trustedService.GetTotalValue("strength"), 15, "Ordinary input is isolated from later mutation.");
        ordinaryService.InvalidateSnapshot();
        _test.Eq(ordinaryService.GetTotalValue("strength"), 12, "The other service keeps its own content binding.");

        var party = new PartyState();
        party.SetMemberState(new PartyMemberState { member_id = "catalog_hero", display_name = "Hero", progression = progress });
        var manager = new CharacterManagementModule();
        manager.setup(party, skill_definitions: input);
        AttributeSourceContext borrowedContext = manager.build_attribute_source_context("catalog_hero");
        var borrower = new AttributeService(); borrower.SetupContext(borrowedContext);
        _test.Eq(borrower.GetTotalValue("strength"), 12, "Module-provided catalog supplies the attribute modifier.");
        manager.setup(new PartyState());
        manager.Dispose();
        borrower.InvalidateSnapshot();
        _test.Eq(borrower.GetTotalValue("strength"), 12, "Module rebind and disposal leave an existing borrower usable.");
        var otherProgress = new UnitProgress { unit_id = "other", display_name = "Other" };
        otherProgress.unit_base_attributes.SetAttributeValue("strength", 10);
        var other = new AttributeService();
        other.SetupContext(new AttributeSourceContext { unit_progress = otherProgress, skill_definitions = catalog.Skills,
            profession_defs = catalog.Professions, TrustedProgressionCatalog = catalog });
        _test.Eq(other.GetTotalValue("strength"), 10, "Another unit does not inherit the first unit's learned skill.");
    }

    private static SkillDefinition AttributeSkill(StringName id, int amount) =>
        TestSkillDefinitionProjection.BuildSkill(id, skillType: "passive", attributeModifiers: new[]
        {
            new AttributeModifierDefinition("strength", "flat", amount, 0, "", "")
        });

}
