using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_skill_meteor_edge_persistence_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_meteor_swarm";
    private static readonly Vector2I Anchor = new(0, 4);
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RunEdgeSelectionDamageAndPersistenceScenario();
        }
        catch (Exception exception)
        {
            _test.Fail($"Meteor edge persistence scenario threw unexpectedly: {exception}");
        }

        RequestTestExit(_test.Finish("Meteor edge persistence scenario regression"));
    }

    private void RunEdgeSelectionDamageAndPersistenceScenario()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(
            SkillId.ToString(),
            "meteor_edge_persistence_scenario"
        );
        BattleUnitState caster = BuildCaster();
        BattleUnitState protectedAlly = BuildUnit(
            "meteor_edge_ally",
            "player",
            Anchor,
            250
        );
        protectedAlly.ReplaceShieldStateTyped(
            30,
            30,
            100,
            "scenario_shield",
            protectedAlly.unit_id,
            "scenario_shield"
        );
        BattleUnitState largeEnemy = BuildUnit(
            "meteor_edge_large_enemy",
            "enemy",
            new Vector2I(2, 2),
            500
        );
        largeEnemy.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
        BattleUnitState outerEnemy = BuildUnit(
            "meteor_edge_outer_enemy",
            "enemy",
            new Vector2I(3, 7),
            500
        );

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "meteor_edge_persistence_scenario",
            new Vector2I(9, 9),
            new[] { caster, protectedAlly },
            new[] { largeEnemy, outerEnemy }
        );
        fixture.Runtime.setup(
            skill_definitions: new Dictionary<StringName, SkillDefinition>
            {
                [SkillId] = skill,
            },
            enemy_templates: new Dictionary<StringName, EnemyTemplateDefinition>(),
            enemy_ai_brains: new Dictionary<StringName, EnemyAiBrainDefinition>(),
            item_defs: new Dictionary<StringName, ItemDefinition>(),
            battle_special_profile_view: snapshot.BattleSpecialProfiles
        );
        fixture.Runtime.SetupStateForTests(fixture.State);
        BattleTestFixture.ConfigureDamageResolverForTests(
            fixture.Runtime,
            new FixedHitMaxDamageResolver()
        );
        BattleTestFixture.ConfigureHitResolverForTests(
            fixture.Runtime,
            new FixedHitResolver(10)
        );
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.active_unit_id = caster.unit_id;

        AssertMalformedSelectionIsAtomic(fixture, caster, protectedAlly, largeEnemy, outerEnemy);
        CommitEdgeMeteor(
            fixture,
            caster,
            protectedAlly,
            largeEnemy,
            outerEnemy
        );
        EndTurnAndAssertTerrainLifetimes(
            fixture,
            caster,
            protectedAlly
        );
        AssertResourceGateAfterCooldown(fixture, caster);
    }

    private void AssertMalformedSelectionIsAtomic(
        BattleTestFixture fixture,
        BattleUnitState caster,
        params BattleUnitState[] targets
    )
    {
        BattleCommand malformed = BuildCommand(caster, Anchor);
        malformed.AddTargetCoord(Anchor + Vector2I.Right);
        BattlePreview preview = fixture.Runtime.PreviewCommand(malformed);
        _test.False(preview.allowed, "single_coord 陨星雨必须拒绝两个已选落点。");

        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();
        int auraBefore = caster.GetCurrentAura();
        int[] hpBefore = targets.Select(target => target.GetCurrentHp()).ToArray();
        using BattleEventBatch rejected = fixture.Runtime.IssueCommand(malformed);
        _test.Eq(caster.GetCurrentAp(), apBefore, "畸形落点不得消耗 AP。");
        _test.Eq(caster.GetCurrentMp(), mpBefore, "畸形落点不得消耗 MP。");
        _test.Eq(caster.GetCurrentAura(), auraBefore, "畸形落点不得消耗斗气。");
        for (int index = 0; index < targets.Length; index++)
            _test.Eq(targets[index].GetCurrentHp(), hpBefore[index], "畸形落点不得伤害任何候选单位。");
        _test.Eq(rejected.ActionPresentations.Count, 0, "畸形落点不得发布动作表现。");
        Dispose(malformed, preview);
    }

    private void CommitEdgeMeteor(
        BattleTestFixture fixture,
        BattleUnitState caster,
        BattleUnitState protectedAlly,
        BattleUnitState largeEnemy,
        BattleUnitState outerEnemy
    )
    {
        BattleCommand command = BuildCommand(caster, Anchor);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(
            preview.allowed,
            $"边缘陨星雨必须通过 canonical preview：{string.Join(" | ", preview.LogLinesTyped)}"
        );
        _test.Eq(preview.TargetCoordsTyped.Count, 28, "贴左边缘的 7x7 灾害区裁剪为 4x7 共 28 格。");
        _test.Eq(preview.TargetUnitIdsTyped.Count, 3, "预览选中友军、外圈敌人与大体型敌人各一次。");
        _test.Eq(
            preview.TargetUnitIdsTyped.Distinct().Count(),
            preview.TargetUnitIdsTyped.Count,
            "大体型敌人覆盖四格也只能进入一次目标集合。"
        );
        _test.True(preview.ContainsTargetUnitId(protectedAlly.unit_id), "中心友军进入全量友伤计划。");
        _test.True(preview.ContainsTargetUnitId(largeEnemy.unit_id), "大体型敌人进入边缘计划。");
        _test.True(preview.ContainsTargetUnitId(outerEnemy.unit_id), "最外圈敌人进入边缘计划。");

        var facts = preview.special_profile_preview_facts as MeteorSwarmPreviewFacts;
        _test.True(facts != null, "canonical preview 发布 typed meteor facts。");
        if (facts != null)
        {
            IReadOnlyList<MeteorSwarmNumericSummary> summaries =
                facts.GetTargetNumericSummariesTyped();
            _test.Eq(summaries.Count, 3, "typed 数值摘要与去重后的三个目标一致。");
            MeteorSwarmNumericSummary allySummary = summaries.Single(
                summary => summary.TargetUnitId == protectedAlly.unit_id
            );
            MeteorSwarmNumericSummary outerSummary = summaries.Single(
                summary => summary.TargetUnitId == outerEnemy.unit_id
            );
            _test.True(allySummary.IsAlly && allySummary.HardReject, "中心友伤达到正式 hard-reject 风险阈值。");
            _test.Eq(allySummary.ShieldHp, 30, "友伤摘要读取 live 护盾容量。");
            _test.True(
                allySummary.ComponentBreakdown.Any(component => component.ShieldAbsorbedEstimate > 0),
                "逐组件预览按同一 detached working set 计入护盾吸收。"
            );
            _test.True(allySummary.HasCenterDirect, "覆盖锚点的友军包含 center_direct 组件。");
            _test.True(allySummary.StatusEffectIds.Contains("meteor_concussed"), "中心友军预览震眩。");
            _test.False(outerSummary.HasCenterDirect, "最外圈目标不得领取 center_direct 组件。");
            _test.False(outerSummary.StatusEffectIds.Contains("meteor_concussed"), "最外圈目标不得预览内环震眩。");
            _test.Eq(facts.GetFriendlyFireNumericSummariesTyped().Count, 1, "只发布一份友军风险摘要。");
        }

        int allyHpBefore = protectedAlly.GetCurrentHp();
        int allyShieldBefore = protectedAlly.GetShieldStateTyped().CurrentHp;
        int largeHpBefore = largeEnemy.GetCurrentHp();
        int outerHpBefore = outerEnemy.GetCurrentHp();
        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();
        int auraBefore = caster.GetCurrentAura();
        using BattleEventBatch committed = fixture.Runtime.IssueCommand(command);

        _test.True(protectedAlly.GetCurrentHp() < allyHpBefore, "正式灾害结算对中心友军造成穿盾 HP 伤害。");
        _test.True(protectedAlly.GetShieldStateTyped().CurrentHp < allyShieldBefore, "正式灾害结算先消耗友军护盾。");
        _test.True(largeEnemy.GetCurrentHp() < largeHpBefore, "大体型敌人只结算一次但实际受伤。");
        _test.True(outerEnemy.GetCurrentHp() < outerHpBefore, "最外圈敌人按衰减组件实际受伤。");
        _test.True(protectedAlly.HasStatusEffect("meteor_concussed"), "中心友军正式获得震眩。");
        _test.False(outerEnemy.HasStatusEffect("meteor_concussed"), "最外圈敌人不获得内环震眩。");
        _test.Eq(caster.GetCurrentAp(), apBefore - 3, "正式施放提交 3 AP。");
        _test.Eq(caster.GetCurrentMp(), mpBefore - 120, "正式施放提交 120 MP。");
        _test.Eq(caster.GetCurrentAura(), auraBefore - 2, "正式施放提交 2 斗气。");
        _test.Eq(caster.GetCooldownTyped(SkillId), 15, "L7 正式施放启动 15 TU 冷却。");
        _test.True(committed.ReportEntriesTyped.Count >= 1, "正式提交发布聚合 meteor report。");
        _test.True(committed.ChangedCoordsTyped.Count >= 28, "正式提交公开完整裁剪灾害区的变化坐标。");

        BattleCellState center = fixture.State.GetCell(Anchor);
        _test.True(CountTerrain(center, "timed") >= 1, "锚点生成 50 TU 尘土地形。");
        _test.True(CountTerrain(center, "battle") >= 1, "锚点生成 battle-lifetime 陨坑/碎石。");
        Dispose(command, preview);
    }

    private void EndTurnAndAssertTerrainLifetimes(
        BattleTestFixture fixture,
        BattleUnitState caster,
        BattleUnitState protectedAlly
    )
    {
        IssueAndDispose(
            fixture.Runtime,
            new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = caster.unit_id }
        );
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "等待进入正式朝向阶段。");
        IssueAndDispose(
            fixture.Runtime,
            new BattleCommand
            {
                CommandKind = BattleCommandKind.ConfirmFacing,
                unit_id = caster.unit_id,
                Facing = BattleFacing.South,
            }
        );
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, "确认朝向结束 activation。");

        using (BattleEventBatch fiftyTu = fixture.Runtime.advance(10))
        {
            _test.Eq(fixture.State.timeline.current_tu, 50, "十个正式 tick 推进至 50 TU。");
            _test.True(fiftyTu.ChangedCoordsTyped.Contains(Anchor), "尘土到期批次公开锚点变化。");
        }
        BattleCellState centerAtFifty = fixture.State.GetCell(Anchor);
        _test.Eq(CountTerrain(centerAtFifty, "timed"), 0, "50 TU 边界清除尘土。");
        _test.True(CountTerrain(centerAtFifty, "battle") >= 1, "50 TU 后永久陨坑/碎石仍在。");
        _test.True(protectedAlly.HasStatusEffect("meteor_concussed"), "60 TU 震眩在 50 TU 仍存在。");

        using BattleEventBatch sixtyTu = fixture.Runtime.advance(2);
        _test.Eq(fixture.State.timeline.current_tu, 60, "再推进两个 tick 到 60 TU。");
        _test.False(protectedAlly.HasStatusEffect("meteor_concussed"), "震眩在 60 TU 边界到期。");
        _test.True(CountTerrain(fixture.State.GetCell(Anchor), "battle") >= 1, "新 activation 后永久地形仍在。");
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.UnitActing, "60 TU 阈值使施术者再激活。");
        _test.Eq(fixture.State.active_unit_id, caster.unit_id, "只有施术者在 60 TU 达到 ready。");
        _test.Eq(caster.GetCooldownTyped(SkillId), 0, "绝对 TU 冷却在再激活时已归零。");
        _test.Eq(caster.GetCurrentAp(), 4, "再激活恢复正式行动点容量。");
    }

    private void AssertResourceGateAfterCooldown(
        BattleTestFixture fixture,
        BattleUnitState caster
    )
    {
        BattleCommand command = BuildCommand(caster, Anchor);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.False(preview.allowed, "冷却结束后仍因仅余 1 斗气而拒绝第二次陨星雨。");
        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();
        int auraBefore = caster.GetCurrentAura();
        using BattleEventBatch rejected = fixture.Runtime.IssueCommand(command);
        _test.Eq(caster.GetCurrentAp(), apBefore, "资源拒绝不得消耗新 activation 的 AP。");
        _test.Eq(caster.GetCurrentMp(), mpBefore, "资源拒绝不得继续消耗 MP。");
        _test.Eq(caster.GetCurrentAura(), auraBefore, "资源拒绝不得继续消耗斗气。");
        _test.Eq(rejected.ActionPresentations.Count, 0, "资源拒绝不发布第二次灾害动作。");
        Dispose(command, preview);
    }

    private static int CountTerrain(BattleCellState cell, StringName lifetimePolicy) =>
        cell?.timed_terrain_effects.Count(
            effect => effect != null && effect.lifetime_policy == lifetimePolicy
        ) ?? 0;

    private static BattleCommand BuildCommand(BattleUnitState caster, Vector2I anchor)
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
            skill_id = SkillId,
            target_coord = anchor,
        };
        command.AddTargetCoord(anchor);
        return command;
    }

    private static void IssueAndDispose(BattleRuntimeModule runtime, BattleCommand command)
    {
        using BattleEventBatch batch = runtime.IssueCommand(command);
        BattleTestFixture.DisposeBattleCommand(command);
    }

    private static void Dispose(BattleCommand command, BattlePreview preview)
    {
        BattleTestFixture.DisposeBattlePreview(preview);
        BattleTestFixture.DisposeBattleCommand(command);
    }

    private static BattleUnitState BuildCaster()
    {
        BattleUnitState caster = BuildUnit(
            "meteor_edge_caster",
            "player",
            new Vector2I(0, 0),
            500
        );
        caster.AddKnownActiveSkill(SkillId);
        caster.SetKnownSkillLevelTyped(SkillId, 7);
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        caster.SetCurrentAp(4);
        caster.SetCurrentMp(200);
        caster.SetCurrentAura(3);
        caster.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 4);
        caster.attribute_snapshot.SetValue("intelligence", 18);
        caster.SetActionThresholdTyped(60);
        return caster;
    }

    private static BattleUnitState BuildUnit(
        StringName id,
        StringName faction,
        Vector2I coord,
        int hp
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 4, hp);
        unit.control_mode = "manual";
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.attribute_snapshot.SetValue(AttributeService.MP_MAX, 200);
        unit.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 4);
        foreach (StringName attributeId in new StringName[]
        {
            "strength",
            "agility",
            "constitution",
            "perception",
            "intelligence",
            "willpower",
        })
        {
            if (!unit.attribute_snapshot.HasValue(attributeId))
                unit.attribute_snapshot.SetValue(attributeId, 10);
        }
        unit.SetActionThresholdTyped(1000);
        return unit;
    }
}
