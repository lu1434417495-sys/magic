using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_shadow_stitch_facing_regression : LifecycleTestSceneTree
{
    private static readonly StringName StitchId = "warrior_shadow_stitch";
    private static readonly StringName LockId = "facing_locked";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            SkillDefinition stitch = TestSkillDefinitionProjection.LoadSkillDefinition(StitchId);
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
            {
                TestStitchFromEverySide(stitch, facing);
                TestLockedMovement(facing);
            }
            TestLockedAttackAndCounterattack();
            TestLockedCharge();
            TestNormalCompletion(BattleUnitControlMode.Manual);
            TestNormalCompletion(BattleUnitControlMode.Ai);
            TestExpiryAndCleanse();
            TestHardControlAndStasis();
            TestLockAcquiredDuringActiveTurn();
            TestLockAcquiredDuringFacingSelection();
            TestInactiveLockDoesNotBlockFacing();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Shadow stitch facing regression"));
    }

    private void TestStitchFromEverySide(SkillDefinition skill, BattleFacing facing)
    {
        Vector2I forward = BattleFacingRules.Direction(facing);
        foreach (Vector2I offset in new[] { forward, new Vector2I(-forward.Y, forward.X), -forward })
        {
            BattleUnitState actor = Unit("actor", "player", new Vector2I(3, 3) + offset);
            BattleUnitState target = Unit("target", "enemy", new(3, 3));
            using var fixture = Fixture(new[] { skill }, actor, target);
            target.SetFacing(facing);
            var command = Attack(actor, target, StitchId);
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            _test.True(preview.allowed, $"{facing}/{offset} 前侧背均可施放影缝: {string.Join(" | ", preview.log_lines)}");
            _test.False(BattleFacingRules.IsFacingLocked(target), "预览不提前施加锁向");
            using var batch = fixture.Runtime.IssueCommand(command);
            _test.True(BattleFacingRules.IsFacingLocked(target), $"{facing}/{offset} 命中后实际锁向");
            _test.Eq(target.Facing, facing, "影缝不强制把目标转向攻击者");
            _test.Eq(target.GetStatusEffect(LockId)?.duration ?? -1, 80, "锁向从80TU开始");
            using var hit = new BattleHitResolver();
            foreach (Vector2I attackOffset in new[] { forward, new Vector2I(-forward.Y, forward.X), -forward })
            {
                actor.SetAnchorCoord(target.GetAnchorCoord() + attackOffset);
                AttackCheckInput check = hit.BuildSkillAttackCheck(actor, target, skill);
                BattleAttackSide side = BattleFacingRules.GetAttackSide(attackOffset, facing);
                _test.Eq(check.AttackSide, side, "锁向后仍按真实相对位置区分前侧背");
                _test.Eq(check.TargetArmorClass, 15 - BattleFacingRules.ArmorClassPenalty(side),
                    "锁向不重复增加方向减防");
            }
        }
    }

    private void TestLockedMovement(BattleFacing facing)
    {
        BattleUnitState actor = Unit("mover", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 6));
        using var fixture = Fixture(Array.Empty<SkillDefinition>(), actor, enemy);
        actor.SetFacing(facing);
        Lock(actor);
        var path = new[] { new Vector2I(2, 2), new(3, 2), new(3, 3), new(2, 3) };
        using var batch = new BattleEventBatch();
        BattleValidatedMoveExecutionResult result = fixture.Runtime._movement_service
            .MoveUnitAlongValidatedPathTyped(actor, path, path[^1], batch);
        _test.True(result.ReachedTarget, "锁向不阻止普通移动");
        _test.Eq(actor.Facing, facing, "多次折返也保留锁定防御方向");
        _test.Eq(result.ExecutedFacings.Count, result.ExecutedPath.Count, "每个实际路径点都有真实方向事实");
        _test.True(result.ExecutedFacings.All(value => value == facing), "路径事实不会从位移方向假造转身");
        _test.True(result.ExecutedFacingLocks.All(value => value), "路径记录实际锁向标记");
        _test.Eq(actor.GetStatusEffect(LockId).duration, 80, "移动不推进状态TU或消费正常行动结束状态");
        actor.EraseStatusEffect(LockId);
        var unlockedPath = new[] { path[^1], new Vector2I(1, 3) };
        BattleValidatedMoveExecutionResult unlocked = fixture.Runtime._movement_service
            .MoveUnitAlongValidatedPathTyped(actor, unlockedPath, unlockedPath[^1], batch);
        _test.True(unlocked.ReachedTarget, "解除后仍可移动");
        _test.Eq(actor.Facing, BattleFacing.West, "解除后恢复按真实路径转身");
        _test.False(unlocked.ExecutedFacingLocks[^1], "解除后的事实不携带旧锁向标记");
    }

    private void TestLockedAttackAndCounterattack()
    {
        SkillDefinition strike = BuildWeaponAttack();
        BattleUnitState actor = Unit("locked_attacker", "player", new(3, 3));
        BattleUnitState defender = Unit("counterattacker", "enemy", new(2, 3));
        using var fixture = Fixture(new[] { strike }, actor, defender);
        actor.SetFacing(BattleFacing.East);
        Lock(actor);
        defender.ReplaceCounterattackCapabilitiesTyped(new[]
        {
            new BattleCounterattackCapability("test_counter", BattleCounterattackTriggerKind.MeleeHitReceived,
                SelectionPriority: 1, ChancePercent: 100, AttackRollBonus: 0,
                WeaponActionDefinitionId: strike.SkillId),
        });
        defender.SetKnownSkillLevelTyped(strike.SkillId, 1);
        var recorder = new RecordingHitResolver();
        BattleTestFixture.ConfigureHitResolverForTests(fixture.Runtime, recorder);
        BattleCommand command = Attack(actor, defender, strike.SkillId);
        _test.True(fixture.Runtime.PreviewCommand(command).allowed, "锁向者仍可攻击自身背后的合法目标");
        using var batch = fixture.Runtime.IssueCommand(command);
        _test.True(defender.GetCurrentHp() < 100, "背后目标受到实际攻击");
        _test.True(actor.GetCurrentHp() < 100, "同一正式命令内实际执行反击");
        _test.Eq(actor.Facing, BattleFacing.East, "主动出手不会覆盖被锁定防御方向");
        _test.True(recorder.Checks.Any(value => value.TargetId == actor.unit_id
            && value.Side == BattleAttackSide.Rear && value.ArmorClass == 13),
            "反击在出手过程中仍按锁定方向计算背击AC-2");
        _test.True(BattleFacingRules.IsFacingLocked(actor), "尚有AP时一次攻击不会消费锁向");
        _test.Eq(actor.GetCurrentAp(), 1, "反击不额外扣除攻击者AP");
    }

    private void TestLockedCharge()
    {
        SkillDefinition charge = TestSkillDefinitionProjection.LoadSkillDefinition("charge");
        BattleUnitState actor = Unit("charger", "player", new(1, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 6));
        using var fixture = Fixture(new[] { charge }, actor, enemy);
        actor.SetFacing(BattleFacing.North);
        Lock(actor);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id,
            skill_id = charge.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(charge.SkillId),
            skill_variant_id = "charge_line", target_coord = new(4, 2),
        };
        command.AddTargetCoord(command.target_coord);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "锁向不阻止选择其他方向冲锋: " + string.Join(" | ", preview.log_lines));
        using var batch = fixture.Runtime.IssueCommand(command);
        _test.True(actor.GetAnchorCoord() != new Vector2I(1, 2), "冲锋发生实际位移");
        _test.Eq(actor.Facing, BattleFacing.North, "冲锋每一步都保留锁定防御方向");
    }

    private void TestNormalCompletion(BattleUnitControlMode control)
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 2));
        using var fixture = Fixture(Array.Empty<SkillDefinition>(), actor, enemy);
        actor.ControlModeKind = control;
        actor.SetFacing(BattleFacing.West);
        Lock(actor);
        using var batch = fixture.Runtime.IssueCommand(Wait(actor));
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, control + " 锁向时直接完成正常行动");
        _test.Eq(actor.Facing, BattleFacing.West, control + " 结束时不能选向或自动面向敌人");
        _test.False(BattleFacingRules.IsFacingLocked(actor), control + " 选向判定之后消费状态");
        _test.False(actor.HasStatusEffect(LockId), "正常结束移除状态，不补发自由选向阶段");
    }

    private void TestExpiryAndCleanse()
    {
        foreach (bool cleanse in new[] { false, true })
        {
            BattleUnitState actor = Unit("actor", "player", new(2, 2));
            BattleUnitState enemy = Unit("enemy", "enemy", new(6, 2));
            using var fixture = Fixture(Array.Empty<SkillDefinition>(), actor, enemy);
            actor.SetFacing(BattleFacing.West);
            Lock(actor);
            using var timerBatch = new BattleEventBatch();
            if (cleanse) actor.EraseStatusEffect(LockId);
            else
            {
                fixture.Runtime._skill_turn_resolver.AdvanceUnitStatusDurations(actor, 60, timerBatch);
                _test.True(BattleFacingRules.IsFacingLocked(actor), "80TU以前仍锁向");
                fixture.Runtime._skill_turn_resolver.AdvanceUnitStatusDurations(actor, 20, timerBatch);
            }
            _test.False(BattleFacingRules.IsFacingLocked(actor), cleanse ? "净化立即解除" : "80TU边界解除");
            using var wait = fixture.Runtime.IssueCommand(Wait(actor));
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "状态先解除则本次结束正常开放选向");
            using var confirmed = fixture.Runtime.IssueCommand(new BattleCommand
            {
                CommandKind = BattleCommandKind.ConfirmFacing, unit_id = actor.unit_id, Facing = BattleFacing.South,
            });
            _test.Eq(actor.Facing, BattleFacing.South, "正常确认方向生效");
        }
    }

    private void TestHardControlAndStasis()
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 2));
        using var fixture = Fixture(Array.Empty<SkillDefinition>(), actor, enemy);
        actor.SetFacing(BattleFacing.North);
        Lock(actor);
        actor.SetStatusEffect(new BattleStatusEffectState { status_id = "test_skip", stacks = 1, duration = 40, skip_turn = true });
        fixture.State.PhaseKind = BattlePhaseKind.TimelineRunning;
        fixture.State.active_unit_id = "";
        fixture.State.timeline.ready_unit_ids.Add(actor.unit_id);
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, batch,
            BattleEffectOrigin.Timeline("ready_unit_activation"),
            () => fixture.Runtime._timeline_driver.ActivateNextReadyUnit(batch));
        _test.True(BattleFacingRules.IsFacingLocked(actor), "硬控跳过的激活不消费正常行动结束状态");
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, "硬控单位不滞留在选向阶段");
        actor.EraseStatusEffect("test_skip");
        actor.SetStatusEffect(new BattleStatusEffectState { status_id = "time_stasis", stacks = 1, duration = 20 });
        fixture.Runtime._skill_turn_resolver.AdvanceTimeStasisFrozenTimers(actor, 20, batch);
        _test.Eq(actor.GetStatusEffect(LockId).duration, 80, "静滞到期步内锁向时钟仍冻结");
        _test.False(actor.HasStatusEffect("time_stasis"), "时间静滞自身正常到期");
        fixture.Runtime._skill_turn_resolver.AdvanceUnitStatusDurations(actor, 20, batch);
        _test.Eq(actor.GetStatusEffect(LockId).duration, 60, "静滞结束后的状态时钟恢复推进");
    }

    private void TestLockAcquiredDuringActiveTurn()
    {
        SkillDefinition strike = BuildWeaponAttack();
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(3, 2));
        using var fixture = Fixture(new[] { strike }, actor, enemy);
        using var action = fixture.Runtime.IssueCommand(Attack(actor, enemy, strike.SkillId));
        _test.Eq(actor.GetCurrentAp(), 1, "当前激活已经完成一次行动且仍有AP");
        BattleFacing current = actor.Facing;
        Lock(actor);
        using var ended = fixture.Runtime.IssueCommand(Wait(actor));
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, "行动中获得锁向在当前正常结束消费");
        _test.False(BattleFacingRules.IsFacingLocked(actor), "不额外保证一个完整后续激活");
        _test.Eq(actor.Facing, current, "当前结束保留施加时方向");
    }

    private void TestLockAcquiredDuringFacingSelection()
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 2));
        using var fixture = Fixture(Array.Empty<SkillDefinition>(), actor, enemy);
        actor.SetFacing(BattleFacing.North);
        using var wait = fixture.Runtime.IssueCommand(Wait(actor));
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "先进入正常选向阶段");
        Lock(actor);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing, unit_id = actor.unit_id, Facing = BattleFacing.South,
        };
        _test.False(fixture.Runtime.PreviewCommand(command).allowed, "锁向后不能再预览为可转身");
        using var advanced = fixture.Runtime.advance(0);
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, "选向期间出现锁向仍能结束，不会卡住");
        _test.Eq(actor.Facing, BattleFacing.North, "自动结束不接受之前的转向请求");
        _test.False(BattleFacingRules.IsFacingLocked(actor), "已进入的正常结束仍只消费一次状态");
    }

    private void TestInactiveLockDoesNotBlockFacing()
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 2));
        using var fixture = Fixture(Array.Empty<SkillDefinition>(), actor, enemy);
        actor.SetStatusEffect(new BattleStatusEffectState { status_id = LockId, stacks = 1, duration = 0, lock_facing = true });
        _test.False(BattleFacingRules.IsFacingLocked(actor), "已到期状态不参与锁向许可");
        actor.EraseStatusEffect(LockId);
        Lock(actor);
        actor.SetFacing(BattleFacing.South);
        _test.Eq(actor.Facing, BattleFacing.South, "raw setter保留初始化和精确快照还原能力");
        BattleUnitState duplicate = actor.DuplicateForPreview();
        try
        {
            _test.Eq(duplicate.Facing, BattleFacing.South, "预览复制保留真实防御方向");
            _test.True(BattleFacingRules.IsFacingLocked(duplicate), "预览复制保留锁向状态");
        }
        finally { BattleTestFixture.DisposeBattleUnit(duplicate); }
    }

    private static BattleTestFixture Fixture(IReadOnlyList<SkillDefinition> skills, BattleUnitState actor, BattleUnitState target)
    {
        var fixture = BattleTestFixture.CreateFlatBattle("shadow_stitch_facing", new(8, 8), new[] { actor }, new[] { target });
        fixture.Runtime.setup(skill_definitions: skills.ToDictionary(value => value.SkillId));
        fixture.Runtime.SetupStateForTests(fixture.State);
        foreach (SkillDefinition skill in skills)
        {
            actor.AddKnownActiveSkill(skill.SkillId);
            actor.SetKnownSkillLevelTyped(skill.SkillId, 0, preserveZero: true);
        }
        BattleTestFixture.ConfigureDamageResolverForTests(fixture.Runtime, new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(fixture.Runtime, new FixedHitResolver());
        return fixture;
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
        unit.ControlModeKind = BattleUnitControlMode.Manual;
        unit.SetCurrentStamina(100);
        unit.SetCurrentMovePoints(12);
        unit.attribute_snapshot.SetValue("stamina_max", 100);
        unit.attribute_snapshot.SetValue("armor_class", 15);
        unit.attribute_snapshot.SetValue("base_attack_bonus", 5);
        unit.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "test_dagger", weapon_profile_type_id = "dagger",
            weapon_range_type = "melee", weapon_family = "sword", weapon_current_grip = "one_handed", weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_pierce",
        });
        return unit;
    }

    private static void Lock(BattleUnitState unit) => unit.SetStatusEffect(new BattleStatusEffectState
    {
        status_id = LockId, stacks = 1, duration = 80, lock_facing = true, consume_after_normal_turn = true,
    });

    private static BattleCommand Wait(BattleUnitState unit) => new()
    {
        CommandKind = BattleCommandKind.Wait, unit_id = unit.unit_id,
    };

    private static BattleCommand Attack(BattleUnitState source, BattleUnitState target, StringName skillId) => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = source.unit_id, skill_id = skillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId), target_unit_id = target.unit_id,
        target_coord = target.GetAnchorCoord(),
    };

    private static SkillDefinition BuildWeaponAttack() => TestSkillDefinitionProjection.BuildSkill("test_locked_attack",
        combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("test_locked_attack",
            new[] { TestSkillDefinitionProjection.BuildEffect("damage", addWeaponDice: true,
                useWeaponPhysicalDamageTag: true, resolveAsWeaponAttack: true,
                diceCount: 1, diceSides: 1, damageTag: "physical_pierce") },
            targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 1, apCost: 1));

    private sealed class RecordingHitResolver : FixedHitResolver
    {
        internal List<(StringName TargetId, BattleAttackSide Side, int ArmorClass)> Checks { get; } = new();
        public override AttackResolutionMetadata ResolveAttackMetadata(BattleUnitState source, BattleUnitState target,
            AttackCheckInput check, AttackContext context)
        {
            Checks.Add((target.unit_id, check.AttackSide, check.TargetArmorClass));
            return base.ResolveAttackMetadata(source, target, check, context);
        }
    }
}
