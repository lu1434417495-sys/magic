using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_hud_target_explanation_regression : LifecycleTestSceneTree
{
    private static readonly Vector2I CasterCoord = new(1, 1);
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var catalog = Root.GetNode<GameSession>("GameSession").GetContentCatalogTyped();
            var context = new SnapshotTestRuntime { SkillDefinitions = catalog.GetSkillDefinitionsTyped() };
            var caster = BattleTestFixture.BuildUnit("caster", "player", CasterCoord);
            var ally = BattleTestFixture.BuildUnit("ally", "player", new Vector2I(2, 1));
            var dead = BattleTestFixture.BuildUnit("defeated", "enemy", new Vector2I(2, 2));
            var enemy = BattleTestFixture.BuildUnit("distant_enemy", "enemy", new Vector2I(11, 1));
            dead.SetCombatResources(0, 0, 0, 0, 0, 0);
            BattleState state = BattleTestFixture.BuildFlatState("target_explanations", new Vector2I(13, 5));
            BattleTestFixture.InstallUnits(state, new[] { caster, ally }, new[] { dead, enemy });
            context.BattleState = state;

            TestUnitTarget(context, state, caster, ally, dead, enemy);
            TestSelfTarget(context, state, caster, ally);
            TestRelocationTarget(context, state, caster, ally);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected targeting explanation failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle HUD target explanation regression"));
        }
    }

    private void TestUnitTarget(
        SnapshotTestRuntime context,
        BattleState state,
        BattleUnitState caster,
        BattleUnitState ally,
        BattleUnitState dead,
        BattleUnitState enemy
    )
    {
        const string frostBolt = "mage_frost_bolt";
        AssertReason(context, state, caster, frostBolt, CasterCoord, caster, "不能以自身为目标");
        AssertReason(context, state, caster, frostBolt, ally.GetAnchorCoord(), ally, "需敌方目标");
        AssertReason(context, state, caster, frostBolt, dead.GetAnchorCoord(), dead, "目标已阵亡");
        AssertReason(context, state, caster, frostBolt, dead.GetAnchorCoord(), null, "目标已阵亡");
        AssertReason(context, state, caster, frostBolt, new Vector2I(3, 2), null, "需要选中单位");
        AssertReason(context, state, caster, frostBolt, enemy.GetAnchorCoord(), enemy, "超出射程");
        AssertReason(context, state, caster, "unavailable_skill", CasterCoord, caster, "目标不可选");

        SkillDefinition allySkill = context.SkillDefinitions.Values.First(skill =>
            skill.CombatProfile is { TargetModeKind: BattleTargetMode.Unit, TargetFilterKind: BattleTargetFilter.Ally }
            && skill.CombatProfile.TargetSelectionModeKind != BattleTargetSelectionMode.Self
        );
        AssertReason(context, state, caster, allySkill.SkillId, enemy.GetAnchorCoord(), enemy, "需友方目标");
    }

    private void TestSelfTarget(
        SnapshotTestRuntime context,
        BattleState state,
        BattleUnitState caster,
        BattleUnitState ally
    )
    {
        SkillDefinition selfSkill = context.SkillDefinitions.Values.First(skill =>
            skill.CombatProfile?.TargetSelectionModeKind == BattleTargetSelectionMode.Self);
        AssertReason(context, state, caster, selfSkill.SkillId, ally.GetAnchorCoord(), ally, "只能以自身为目标");
        AssertReason(context, state, caster, selfSkill.SkillId, CasterCoord, caster, "目标不可选");
    }

    private void TestRelocationTarget(
        SnapshotTestRuntime context,
        BattleState state,
        BattleUnitState caster,
        BattleUnitState ally
    )
    {
        SkillDefinition relocation = context.SkillDefinitions.Values.First(skill =>
            BattleRangeService.IsGroundRelocationSkill(skill)
            && skill.CombatProfile.TargetSelectionModeKind != BattleTargetSelectionMode.Self
            && skill.CombatProfile.TargetFilterKind != BattleTargetFilter.Self
            && BattleRangeService.GetEffectiveSkillRange(caster, skill, null) >= 1);
        AssertReason(context, state, caster, relocation.SkillId, new Vector2I(-1, 0), null, "无效地格");
        AssertReason(context, state, caster, relocation.SkillId, ally.GetAnchorCoord(), ally, "格位被占用");

        var landing = new Vector2I(1, 2);
        state.GetCell(landing).passable = false;
        AssertReason(context, state, caster, relocation.SkillId, landing, null, "目标格不可通行");
        state.GetCell(landing).passable = true;
        AssertReason(context, state, caster, relocation.SkillId, landing, null, "目标格不可选");
    }

    private void AssertReason(
        SnapshotTestRuntime context,
        BattleState state,
        BattleUnitState caster,
        StringName skillId,
        Vector2I hoverCoord,
        BattleUnitState hoveredUnit,
        string fragment
    )
    {
        string explanation = BattleHudSkillPreviewProjector.BuildInvalidTargetReason(
            context, state, caster, skillId, "", hoverCoord, state.GetCell(hoverCoord), hoveredUnit);
        _test.True(explanation.Contains(fragment, StringComparison.Ordinal),
            $"Skill '{skillId}' at {hoverCoord} should explain '{fragment}', got '{explanation}'.");
    }
}
