using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_skill_attribute_modifiers_typed_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestOfficialSkillResourcesExposeTypedAttributeModifiers();
        TestAttributeServiceAppliesTypedSkillModifiers();

        RequestTestExit(_test.Finish("Skill attribute modifiers typed regression"));
    }

    private void TestOfficialSkillResourcesExposeTypedAttributeModifiers()
    {
        using var registry = new ProgressionContentRegistry();
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            registry.GetSkillDefinitionsTyped();

        _test.False(skillDefinitions.ContainsKey("warrior_toughness"),
            "Removed profession skill must not remain an attribute source in production content.");
        _test.True(skillDefinitions.TryGetValue("basic_attack", out SkillDefinition basicAttack),
            "Production basic attack exposes a typed definition.");
        if (basicAttack != null)
            _test.Eq(basicAttack.AttributeModifiers.Count, 0,
                "An authored skill without modifiers exposes an empty typed list.");
    }

    private void TestAttributeServiceAppliesTypedSkillModifiers()
    {
        UnitProgress progress = MakeProgress("typed_modifier_hero");
        SkillDef skill = new()
        {
            skill_id = "typed_modifier_skill",
            skill_type = "passive",
        };
        skill.SetAttributeModifiers(new[] { Modifier("strength", 2) });

        progress.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = skill.skill_id,
                is_learned = true,
                skill_level = 1,
            }
        );

        AttributeService service = new();
        service.SetupContext(
            new AttributeSourceContext
            {
                unit_progress = progress,
                skill_definitions = new Dictionary<StringName, SkillDefinition>
                {
                    [skill.skill_id] = SkillDefinition.FromDiagnosticFixture(skill),
                },
            }
        );

        _test.Eq(
            service.GetTotalValue("strength"),
            12,
            "AttributeService 应继续通过 typed skill modifier list 叠加技能属性修正。"
        );
    }

    private static UnitProgress MakeProgress(StringName unitId)
    {
        UnitProgress progress = new()
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
        };
        foreach (
            StringName attributeId in new[]
            {
                new StringName("strength"),
                new StringName("agility"),
                new StringName("constitution"),
                new StringName("perception"),
                new StringName("intelligence"),
                new StringName("willpower"),
            }
        )
            progress.unit_base_attributes.SetAttributeValue(attributeId, 10);
        return progress;
    }

    private static AttributeModifier Modifier(
        StringName attributeId,
        int value,
        StringName mode = default,
        int valuePerRank = 0
    )
    {
        return new AttributeModifier
        {
            attribute_id = attributeId,
            mode = mode != null && mode != ""
                ? mode
                : AttributeModifier.ToStringName(AttributeModifierMode.Flat),
            value = value,
            value_per_rank = valuePerRank,
        };
    }
}
