using System;
using Godot;

public partial class run_highland_eagle_ranged_ai_policy_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using var fixture = new SilvermoonSetTestFixture();
            var target = SilvermoonSetTestFixture.Enemy("eagle_policy_target", coord: new Vector2I(4, 3));
            fixture.Setup(false, target);
            var skill = fixture.Skills["basic_attack"];
            var command = fixture.Command("basic_attack", target);
            var baseline = fixture.Runtime.PreviewCommand(command);
            var context = new BattleAiContext { state = fixture.State, unit_state = fixture.Source, grid_service = fixture.Runtime.GetGridService() };
            context.SetSkillDefinitions(fixture.Skills);
            int previews = 0, scatterQueries = 0;
            context.equipment_ranged_augment_options_callback = (source, selectedSkill, effects, anchor) =>
                new[] { new BattleEquipmentRangedAugmentOptionSnapshot { ModifierId = "unowned_eagle_dive", IsBurst = true, Available = true } };
            context.equipment_ranged_scatter_target_allowed_callback = (source, anchor, candidate, selected, radius) => { scatterQueries++; return true; };
            context.preview_command_callback = candidate =>
            {
                previews++;
                _test.Eq(candidate.GetEquipmentRangedAugmentMode(), BattleEquipmentRangedAugmentMode.Burst, "Burst option must evaluate only Burst.");
                _test.Eq(candidate.GetEquipmentRangedAugmentTargetUnitIds().Count, 0, "Burst has no secondary targets.");
                return fixture.Runtime.PreviewCommand(candidate);
            };
            var choice = BattleAiEquipmentRangedAugmentPolicy.SelectBest(context, skill,
                skill.CombatProfile.EffectDefinitions, command, baseline, new BattleAiScoreInput(),
                (candidate, preview) => new BattleAiScoreInput());
            _test.Eq(previews, 1, "One candidate is sent through canonical preview.");
            _test.Eq(scatterQueries, 0, "Burst must not inspect scatter targets.");
            _test.True(choice == null, "Canonical preview rejects an unowned modifier.");
            context.ClearRuntimeBindings();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Highland Eagle ranged AI policy regression"));
    }
}
