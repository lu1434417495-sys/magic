using System;
using Godot;

public partial class run_silvermoon_ranged_preview_fatal_branch_regression
    : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProbabilisticFatalBranchesContributeWeightedFinalHp();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        RequestTestExit(
            _test.Finish("Silvermoon ranged preview fatal branch regression")
        );
    }

    private void TestProbabilisticFatalBranchesContributeWeightedFinalHp()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy(
            "probabilistic_fatal_preview",
            hp: 60
        );
        fixture.Setup(false, target);
        fixture.Resolver.SetFatalInterceptArbiter(new HalfSurvivalArbiter());

        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        BattleCommand command = fixture.Command("basic_attack", target);
        command.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;

        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        BattleEquipmentRangedTargetDamagePreview damage =
            preview.EquipmentRangedDamagePreviewTyped?.Targets[0];
        _test.Eq(
            damage?.IncrementalMaximumHpDamage ?? -1,
            47,
            "最大值分支应以50%复苏至10HP、50%死亡的最终加权5HP计算：增强55减基线8等于47。"
        );
        _test.Eq(target.GetCurrentHp(), 60, "概率fatal预览不得修改live目标生命。 ");
    }

    private sealed class HalfSurvivalArbiter : IBattleFatalInterceptArbiter
    {
        public BattleFatalInterceptResult Resolve(BattleFatalInterceptContext context) =>
            BattleFatalInterceptResult.None;

        public BattleFatalInterceptPreviewResult Preview(BattleFatalInterceptContext context)
        {
            BattleDamagePreviewWorkingSet survived =
                BattleDamagePreviewWorkingSet.CreateDetached(
                    context.SourceUnit,
                    context.TargetUnit,
                    context.BattleState
                );
            survived.TargetPreview.SetCurrentHp(10);
            BattleDamagePreviewWorkingSet died =
                BattleDamagePreviewWorkingSet.CreateDetached(
                    context.SourceUnit,
                    context.TargetUnit,
                    context.BattleState
                );
            died.TargetPreview.MarkDead();
            return new BattleFatalInterceptPreviewResult
            {
                InterceptProbabilityBasisPoints = 5000,
                ExpectedRecoveryHp = 10,
                ExpectedSurvivalHp = 5,
                ContinuationBranches = new[]
                {
                    new BattleFatalInterceptPreviewBranch
                    {
                        ProbabilityBasisPoints = 5000,
                        BattleState = survived.BattleState,
                        SourceUnit = survived.SourcePreview,
                        TargetUnit = survived.TargetPreview,
                        Intercepted = true,
                    },
                    new BattleFatalInterceptPreviewBranch
                    {
                        ProbabilityBasisPoints = 5000,
                        BattleState = died.BattleState,
                        SourceUnit = died.SourcePreview,
                        TargetUnit = died.TargetPreview,
                        Intercepted = false,
                    },
                },
            };
        }
    }
}
