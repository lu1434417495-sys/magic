using System;
using System.Linq;
using Godot;

public partial class run_frost_warden_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            // Report the producing registry's diagnostics before downstream enemy references
            // obscure a rejected skill directory during process snapshot construction.
            using var skills = new SkillContentRegistry(loadDefaultContent: false);
            skills.Rebuild();
            var errors = skills.Validate();
            _test.Eq(errors.Count, 0, "Skill production registry: " + string.Join(" | ", errors));
            var definitions = skills.GetSkillDefinitionsTyped();
            foreach (string id in new[] { "gear_set_frost_warden_dragon_form", "gear_set_frost_warden_dragon_breath", "equipment_frost_warden_shelter" })
                _test.True(definitions.ContainsKey(id), "Production skill exists: " + id);
            using var items = new ItemContentRegistry();
            items.Rebuild();
            var members = items.GetItemDefsTyped().Values.Where(item => item.Tags.Contains(new StringName("frost_warden_set"))).ToArray();
            _test.Eq(members.Length, 10, "Ten explicit Frost Warden members");
            _test.Eq(members.Sum(item => item.BasePrice), 121000, "Preserve total base price");
            _test.Eq(members.Sum(item => item.SellPrice), 60500, "Preserve total sell price");
            _test.True(members.All(item => item.TraitRollGroups.Count == 0 && item.MaxStack == 1), "Fixed unique equipment has no random traits or stacking");
            ItemDefinition body = members.Single(item => item.ItemId == "armor_frost_warden_body");
            _test.True(
                body.Description.Contains("寒冷伤害减半", StringComparison.Ordinal),
                "Frost Warden mail item text states its fixed cold resistance"
            );
            using var traits = new TraitContentRegistry();
            var traitErrors = traits.Validate();
            _test.Eq(traitErrors.Count, 0, "Trait production registry: " + string.Join(" | ", traitErrors));
            TraitDefinition bodyTrait = traits.GetTraitDefsTyped()["equipment.frost_warden.body"];
            _test.True(
                bodyTrait.Description.Contains("寒冷伤害减半", StringComparison.Ordinal),
                "Frost Warden mail trait text states its fixed cold resistance"
            );
            _test.True(
                bodyTrait.DamageResistanceEntries.Any(entry =>
                    entry.DamageTag == "freeze" && entry.MitigationTier == "half"),
                "Frost Warden mail retains the accepted freeze half trait"
            );
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Frost Warden production content regression"));
    }
}
