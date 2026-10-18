using System.Collections.Generic;
using Godot;

public partial class run_battle_on_kill_gain_resources_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_death_reap";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        TestDeathReapTypedDefinitionRestoresResourcesOnKill();
        TestDeathReapDoesNotRestoreResourcesWithoutKill();
        RequestTestExit(_test.Finish("Battle on-kill gain resources regression"));
    }

    private void TestDeathReapTypedDefinitionRestoresResourcesOnKill()
    {
        SkillDefinition skillDefinition = LoadDeathReapDefinition();
        BattleUnitState caster = BuildUnit(
            "death_reap_caster",
            "player",
            new Vector2I(0, 0),
            currentHp: 80,
            currentAp: 2,
            currentMovePoints: 1,
            currentMp: 150
        );
        caster.AddKnownActiveSkill(SkillId);
        caster.SetKnownSkillLevelTyped(SkillId, 1);
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));

        BattleUnitState target = BuildUnit(
            "death_reap_target",
            "enemy",
            new Vector2I(0, 1),
            currentHp: 5,
            currentAp: 1,
            currentMovePoints: 1,
            currentMp: 0
        );
        // Keep the battle active after the kill so the awarded movement can be
        // consumed by a subsequent real command rather than a finished battle.
        BattleUnitState remainingEnemy = BuildUnit(
            "death_reap_remaining_enemy", "enemy", new Vector2I(3, 3),
            currentHp: 100, currentAp: 1, currentMovePoints: 1, currentMp: 0
        );

        BattleCommand command = null;
        BattleCommand moveCommand = null;
        BattleEventBatch batch = null;
        BattleEventBatch moveBatch = null;
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "death_reap_typed_definition",
            new Vector2I(4, 4),
            new[] { caster },
            new[] { target, remainingEnemy }
        );

        try
        {
            fixture.Runtime.setup(
                skill_definitions: new Dictionary<StringName, SkillDefinition>
                {
                    [SkillId] = skillDefinition,
                }
            );
            fixture.Runtime.SetupStateForTests(fixture.State);
            BattleTestFixture.ConfigureDamageResolverForTests(
                fixture.Runtime,
                new FixedHitMaxDamageResolver()
            );
            BattleTestFixture.ConfigureHitResolverForTests(fixture.Runtime, new FixedHitResolver(10));

            command = new BattleCommand
            {
                command_type = "skill",
                unit_id = caster.unit_id,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
                skill_id = SkillId,
                target_unit_id = target.unit_id,
                target_coord = target.GetAnchorCoord(),
            };
            command.AddTargetUnitId(target.unit_id);

            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            _test.True(
                preview?.allowed == true,
                $"死亡收割 preview 应允许执行。logs={JoinLogs(preview?.LogLinesTyped)}"
            );
            batch = fixture.Runtime.IssueCommand(command);
            string issueLogs = JoinLogs(batch?.LogLinesTyped);

            _test.False(
                target.IsAlive(),
                $"死亡收割应击杀低生命目标。target_hp={target.GetCurrentHp()} logs={issueLogs}"
            );
            _test.Eq(
                caster.GetCurrentAp(),
                1,
                $"死亡收割击杀后应在 2 AP 成本后返还 1 AP。ap={caster.GetCurrentAp()} logs={issueLogs}"
            );
            _test.Eq(
                caster.GetCurrentMovePoints(),
                3,
                $"死亡收割击杀后应返还 2 点免费移动力。move={caster.GetCurrentMovePoints()} logs={issueLogs}"
            );
            _test.True(
                caster.CanUseLockedMovePointsThisTurnTyped(),
                $"死亡收割击杀后应允许本回合行动后移动。logs={issueLogs}"
            );
            _test.True(
                batch != null && batch.ContainsChangedUnitId(caster.unit_id),
                $"死亡收割返还资源应标记施法者为 changed unit。logs={issueLogs}"
            );

            moveCommand = new BattleCommand
            {
                command_type = BattleTypedNames.ToStringName(BattleCommandKind.Move),
                unit_id = caster.unit_id,
                target_coord = new Vector2I(3, 0),
            };
            BattlePreview movePreview = fixture.Runtime.PreviewCommand(moveCommand);
            _test.True(
                movePreview?.allowed == true,
                $"死亡收割奖励后的3格正式移动 preview 应允许。logs={JoinLogs(movePreview?.LogLinesTyped)}"
            );
            moveBatch = fixture.Runtime.IssueCommand(moveCommand);
            string moveLogs = JoinLogs(moveBatch?.LogLinesTyped);
            _test.Eq(
                caster.GetAnchorCoord(),
                new Vector2I(3, 0),
                $"死亡收割奖励的超基础容量移动力应支持下一条正式 Move 走满3格。logs={moveLogs}"
            );
            _test.Eq(
                caster.GetCurrentMovePoints(),
                0,
                $"3格正式 Move 应完整消费1点原有移动力与2点奖励移动力。logs={moveLogs}"
            );
        }
        finally
        {
            moveBatch?.Dispose();
            batch?.Dispose();
            BattleTestFixture.DisposeBattleCommand(moveCommand);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void TestDeathReapDoesNotRestoreResourcesWithoutKill()
    {
        SkillDefinition skillDefinition = LoadDeathReapDefinition();
        BattleUnitState caster = BuildUnit(
            "death_reap_nonlethal_caster",
            "player",
            new Vector2I(0, 0),
            currentHp: 80,
            currentAp: 2,
            currentMovePoints: 1,
            currentMp: 150
        );
        caster.AddKnownActiveSkill(SkillId);
        caster.SetKnownSkillLevelTyped(SkillId, 1);
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));

        const int initialTargetHp = 100;
        BattleUnitState target = BuildUnit(
            "death_reap_nonlethal_target",
            "enemy",
            new Vector2I(1, 0),
            currentHp: initialTargetHp,
            currentAp: 1,
            currentMovePoints: 1,
            currentMp: 0
        );

        BattleCommand command = null;
        BattleEventBatch batch = null;
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "death_reap_nonlethal_definition",
            new Vector2I(4, 2),
            new[] { caster },
            new[] { target }
        );

        try
        {
            fixture.Runtime.setup(
                skill_definitions: new Dictionary<StringName, SkillDefinition>
                {
                    [SkillId] = skillDefinition,
                }
            );
            fixture.Runtime.SetupStateForTests(fixture.State);
            BattleTestFixture.ConfigureDamageResolverForTests(
                fixture.Runtime,
                new FixedHitMaxDamageResolver()
            );
            BattleTestFixture.ConfigureHitResolverForTests(fixture.Runtime, new FixedHitResolver(10));

            command = new BattleCommand
            {
                command_type = "skill",
                unit_id = caster.unit_id,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
                skill_id = SkillId,
                target_unit_id = target.unit_id,
                target_coord = target.GetAnchorCoord(),
            };
            command.AddTargetUnitId(target.unit_id);

            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            _test.True(
                preview?.allowed == true,
                $"非致死死亡收割 preview 应允许执行。logs={JoinLogs(preview?.LogLinesTyped)}"
            );
            batch = fixture.Runtime.IssueCommand(command);
            string issueLogs = JoinLogs(batch?.LogLinesTyped);

            _test.True(
                target.IsAlive(),
                $"高生命目标在固定最大伤害后仍应存活。target_hp={target.GetCurrentHp()} logs={issueLogs}"
            );
            _test.True(
                target.GetCurrentHp() < initialTargetHp,
                $"该反例必须实际造成伤害，而不是因命令未执行而保持资源不变。logs={issueLogs}"
            );
            _test.Eq(
                caster.GetCurrentAp(),
                0,
                $"未击杀时只能扣除 2 AP 成本，不得返还 1 AP。ap={caster.GetCurrentAp()} logs={issueLogs}"
            );
            _test.Eq(
                caster.GetCurrentMovePoints(),
                1,
                $"未击杀时不得返还免费移动力。move={caster.GetCurrentMovePoints()} logs={issueLogs}"
            );
            _test.False(
                caster.CanUseLockedMovePointsThisTurnTyped(),
                $"未击杀时不得解锁行动后移动。logs={issueLogs}"
            );
        }
        finally
        {
            batch?.Dispose();
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private static SkillDefinition LoadDeathReapDefinition()
    {
        const string resourcePath = "mage_death_reap";
        return TestSkillDefinitionProjection.LoadSkillDefinition(resourcePath, resourcePath);
    }

    private static string JoinLogs(IEnumerable<string> values) =>
        values == null ? "" : string.Join(" | ", values);

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        int currentHp,
        int currentAp,
        int currentMovePoints,
        int currentMp
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(
            unitId,
            factionId,
            coord,
            currentAp: currentAp,
            currentHp: currentHp
        );
        unit.SetCurrentMovePoints(currentMovePoints);
        unit.SetCurrentMp(currentMp);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), currentHp);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 200);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), 12);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 10);
        unit.attribute_snapshot.SetValue("willpower", 10);
        return unit;
    }
}
