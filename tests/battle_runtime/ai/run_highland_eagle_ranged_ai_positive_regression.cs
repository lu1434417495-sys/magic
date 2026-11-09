using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_highland_eagle_ranged_ai_positive_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using var fixture = new HighlandEagleAiTestFixture();
            var target = HighlandEagleAiTestFixture.Enemy("eagle_ai_target", hp: 2000, coord: new Vector2I(4, 3));
            fixture.Setup(false, target);
            fixture.Runtime.GetGridService().SetHeightOffset(fixture.State, new Vector2I(1, 3), 2);
            fixture.Runtime.GetGridService().SetHeightOffset(fixture.State, new Vector2I(2, 3), 1);
            var skill = fixture.Skills["basic_attack"];
            var effects = skill.CombatProfile.EffectDefinitions;
            var baselineCommand = fixture.Command("basic_attack", target);
            var baselinePreview = fixture.Runtime.PreviewCommand(baselineCommand);
            _test.True(baselinePreview?.allowed == true, "The normal attack must be legal before considering Burst.");
            var option = fixture.Runtime.CollectEquipmentRangedAugmentOptions(fixture.Source, skill, effects, target)
                .FirstOrDefault(value => value.IsBurst);
            _test.True(option?.Available == true && option.RemainingUses == 2, "Production eagle set should provide two available high-ground dives.");
            if (baselinePreview?.allowed != true || option?.Available != true) return;
            using var scoreService = new BattleAiScoreService();
            scoreService.Setup(fixture.Runtime.GetDamageResolver());
            var scoreContext = new BattleAiScoreContextAdapter();
            scoreContext.Setup(scoreService, fixture.State, fixture.Source, fixture.Runtime.GetGridService(),
                skillDefinitions: fixture.Skills, equipmentAbilityBindings: fixture.Bindings,
                itemDefinitions: fixture.Items, basicAttackSkillId: "basic_attack");
            BattleAiScoreInput Score(BattleCommand command, BattlePreview preview) => scoreService.BuildSkillScoreInput(
                scoreContext, skill, command, preview, effects,
                new Dictionary<string, object> { ["action_kind"] = new StringName("skill"),
                    ["action_label"] = "鹰王俯击AI回归", ["score_bucket_id"] = new StringName("attack") });
            var context = new BattleAiContext { state = fixture.State, unit_state = fixture.Source, grid_service = fixture.Runtime.GetGridService() };
            context.SetSkillDefinitions(fixture.Skills);
            context.preview_command_callback = fixture.Runtime.PreviewCommand;
            context.equipment_ranged_augment_options_callback = (source, selectedSkill, selectedEffects, anchor) =>
                fixture.Runtime.CollectEquipmentRangedAugmentOptions(source, selectedSkill, selectedEffects, anchor);
            var before = BattleAiMutationSnapshot.Capture(context);
            var choice = BattleAiEquipmentRangedAugmentPolicy.SelectBest(context, skill, effects,
                baselineCommand, baselinePreview, Score(baselineCommand, baselinePreview), Score);
            _test.True(choice?.Mode == BattleEquipmentRangedAugmentMode.Burst && choice.Preview?.allowed == true,
                "Real scorer should choose the legal, beneficial Burst through canonical preview.");
            _test.True(choice?.Command?.EquipmentRangedAugmentTargetUnitIdsTyped.Count == 0,
                "Burst should not add secondary targets.");
            _test.True(before.MatchesCurrentState(context),
                $"Candidate evaluation must be read-only: {string.Join(" | ", before.CompareCurrentState(context))}");
            _test.Eq(fixture.Runtime.CollectEquipmentRangedAugmentOptions(fixture.Source, skill, effects, target)
                .First(value => value.IsBurst).RemainingUses, 2, "Preview and selection must not spend a use.");
            context.ClearRuntimeBindings();
            scoreContext.ClearRuntimeBindings();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Highland Eagle ranged AI positive regression")); }
    }
}
