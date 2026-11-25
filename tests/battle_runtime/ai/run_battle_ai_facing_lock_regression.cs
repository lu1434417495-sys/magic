using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_ai_facing_lock_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            SkillDefinition stitch = TestSkillDefinitionProjection.LoadSkillDefinition("warrior_shadow_stitch");
            SkillDefinition followUp = BuildFollowUp();
            TestOpportunityAndReadonly(stitch, followUp);
            TestConcealedFacingThreatDoesNotCreateLockOpportunity(stitch, followUp);
            TestFollowUpWallParity(stitch, followUp);
            foreach (string condition in new[] { "no_ally", "out_of_range", "cooldown", "already_locked", "immune", "hard_control", "ally_too_early", "same_tu", "target_too_late" })
                TestNoOpportunity(stitch, followUp, condition);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Battle AI facing lock regression"));
    }

    private void TestOpportunityAndReadonly(SkillDefinition stitch, SkillDefinition followUp)
    {
        using var fixture = new ScoreFixture(stitch, followUp);
        var guard = new BattleAiMutationGuard();
        _test.True(guard.Capture(fixture.Context), "捕获正式战场只读基线");
        int nonce = fixture.Battle.State.attack_roll_nonce;
        BattleAiScoreInput score = fixture.Score();
        _test.True(score.preview.allowed, "生产影缝当前命令合法");
        _test.True(score.estimated_facing_lock_follow_up_damage_basis_points > 0,
            "队友在敌人下一次行动后能利用保留的背面，产生实际命中伤害边际");
        _test.Eq(score.estimated_control_count, 0, "锁向不领取禁行动控制数量收益");
        _test.Eq(score.estimated_status_count, 0, "锁向不再叠加固定状态数量收益");
        _test.Eq(fixture.Battle.State.attack_roll_nonce, nonce, "评分不推进攻击RNG序号");
        _test.Eq(fixture.Target.Facing, BattleFacing.East, "评分不替真实敌人选择防御朝向");
        _test.False(BattleFacingRules.IsFacingLocked(fixture.Target), "评分不向正式单位写入锁向");
        _test.Eq(guard.ValidateTyped(fixture.Context).Count, 0, "完整AI mutation守卫不发现正式状态写入");

        int expected = score.estimated_facing_lock_follow_up_damage_basis_points;
        _test.Eq(Convert.ToInt32(score.ToTraceDictionary()["estimated_facing_lock_follow_up_damage_basis_points"]),
            expected, "detached trace保留锁向机会事实");
        score.Seal();
        _test.True(score.MatchesSealedFingerprint(), "评分可正常封存");
        score.estimated_facing_lock_follow_up_damage_basis_points++;
        _test.False(score.MatchesSealedFingerprint(), "锁向事实参与score fingerprint");
        score.estimated_facing_lock_follow_up_damage_basis_points = expected;
        BattleAiDecisionResult detached = BattleAiDecisionResult.Capture(fixture.Context,
            new BattleAiDecision { command = fixture.Command, score_input = score, skill_score_input = score }, false);
        _test.Eq(detached.Decision.score_input.estimated_facing_lock_follow_up_damage_basis_points,
            expected, "decision clone保留锁向机会事实");
        _test.True(BattleAiPayloadGuard.ScoreInputHasNoLiveState(detached.Decision.score_input),
            "离开评分的决定不带live状态引用");
    }

    private void TestFollowUpWallParity(SkillDefinition stitch, SkillDefinition followUp)
    {
        using var fixture = new ScoreFixture(stitch, followUp);
        fixture.Battle.State.PutTemporaryEdgeFeature(new BattleTemporaryEdgeFeatureState
        {
            OriginCoord = fixture.Ally.GetAnchorCoord(), Direction = Vector2I.Right,
            BindingId = "followup_wall", ActionId = "followup_wall", CreatedAtTu = 0,
            ExpiresAtTu = 200, Feature = BattleEdgeFeatureState.MakeWall(),
        }, false, 0);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = fixture.Ally.unit_id,
            skill_id = followUp.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(followUp.SkillId),
            target_unit_id = fixture.Target.unit_id, target_coord = fixture.Target.GetAnchorCoord(),
        };
        fixture.Battle.State.active_unit_id = fixture.Ally.unit_id;
        BattlePreview preview = fixture.Battle.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview.allowed, "历史单体后续攻击的正式预览仍允许墙后目标");
            _test.Eq(fixture.Battle.Runtime.CanProjectedSkillAffectTarget(fixture.Ally, fixture.Target, followUp),
                preview.allowed, "后续攻击投影复用正式目标规则");
            fixture.Battle.State.active_unit_id = fixture.Actor.unit_id;
            _test.True(fixture.Score().estimated_facing_lock_follow_up_damage_basis_points > 0,
                "正式规则允许的墙后攻击保留锁向边际收益");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void TestConcealedFacingThreatDoesNotCreateLockOpportunity(SkillDefinition stitch, SkillDefinition followUp)
    {
        using (var hidden = new ScoreFixture(stitch, followUp, concealedFacingGeometry: true))
        {
            hidden.Target.SetFacing(BattleFacing.West);
            hidden.Target.ControlModeKind = BattleUnitControlMode.Ai;
            BattleGridService grid = hidden.Battle.Runtime.GetGridService();
            var concealment = new BattleConcealmentService(hidden.Battle.State, grid, () => 20);
            concealment.GrantInvisibility(hidden.Ally, "hidden_follow_up", 120);
            concealment.GrantInvisibility(hidden.DefensiveThreat, "hidden_defensive_threat", 120);

            _test.False(BattleObservationRules.CanTarget(hidden.Battle.State, grid, hidden.Target, hidden.Ally),
                "远处隐形后续攻击者对目标不可观测");
            _test.False(BattleObservationRules.CanTarget(hidden.Battle.State, grid, hidden.Target, hidden.DefensiveThreat),
                "远处隐形辅助威胁对目标不可观测");
            _test.Eq(BattleFacingRules.ChooseDefensiveFacing(hidden.Battle.State, hidden.Target, grid), BattleFacing.West,
                "未知威胁不得改变正式防御朝向预测");
            BattleAiScoreInput hiddenScore = hidden.Score();
            _test.True(hiddenScore.preview.allowed, "后续攻击者隐形不影响当前影缝命令合法性");
            _test.Eq(hiddenScore.estimated_facing_lock_follow_up_damage_basis_points, 0,
                "未知后续攻击者不得制造虚构的锁向收益");
            AssertAutomaticWaitFacing(hidden, BattleFacing.West,
                "等待命令的正式自动朝向与隐藏威胁预测一致");
        }

        using (var revealed = new ScoreFixture(stitch, followUp, concealedFacingGeometry: true))
        {
            revealed.Target.SetFacing(BattleFacing.West);
            revealed.Target.ControlModeKind = BattleUnitControlMode.Ai;
            BattleGridService grid = revealed.Battle.Runtime.GetGridService();
            var concealment = new BattleConcealmentService(revealed.Battle.State, grid, () => 20);
            concealment.GrantInvisibility(revealed.Ally, "hidden_follow_up", 120);
            concealment.GrantInvisibility(revealed.DefensiveThreat, "hidden_defensive_threat", 120);
            concealment.Reveal(revealed.Ally);
            concealment.Reveal(revealed.DefensiveThreat);

            _test.True(BattleObservationRules.CanTarget(revealed.Battle.State, grid, revealed.Target, revealed.Ally),
                "显形后续攻击者应恢复可观测");
            _test.True(BattleObservationRules.CanTarget(revealed.Battle.State, grid, revealed.Target, revealed.DefensiveThreat),
                "显形辅助威胁应恢复可观测");
            _test.Eq(BattleFacingRules.ChooseDefensiveFacing(revealed.Battle.State, revealed.Target, grid), BattleFacing.East,
                "可观测的后方威胁应改变正式防御朝向预测");
            BattleAiScoreInput revealedScore = revealed.Score();
            _test.True(revealedScore.preview.allowed, "后续攻击者显形后当前影缝命令仍合法");
            _test.True(revealedScore.estimated_facing_lock_follow_up_damage_basis_points > 0,
                "显形后续攻击者才能产生真实锁向收益");
            AssertAutomaticWaitFacing(revealed, BattleFacing.East,
                "等待命令的正式自动朝向与显形威胁预测一致");
        }
    }

    private void AssertAutomaticWaitFacing(ScoreFixture fixture, BattleFacing expected, string message)
    {
        fixture.Battle.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.Battle.State.active_unit_id = fixture.Target.unit_id;
        fixture.Target.SetCurrentAp(1);
        var wait = new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = fixture.Target.unit_id };
        try
        {
            using var batch = fixture.Battle.Runtime.IssueCommand(wait);
            _test.Eq(fixture.Target.Facing, expected, message);
        }
        finally { BattleTestFixture.DisposeBattleCommand(wait); }
    }

    private void TestNoOpportunity(SkillDefinition stitch, SkillDefinition followUp, string condition)
    {
        using var fixture = new ScoreFixture(stitch, followUp);
        switch (condition)
        {
            case "no_ally": fixture.Ally.SetCurrentHp(0); break;
            case "out_of_range":
                fixture.Battle.Runtime.GetGridService().MoveUnit(fixture.Battle.State, fixture.Ally, new(0, 7));
                break;
            case "cooldown": fixture.Ally.SetCooldownTyped(followUp.SkillId, 200); break;
            case "already_locked":
                fixture.Target.SetStatusEffect(new BattleStatusEffectState
                {
                    status_id = "facing_locked", stacks = 1, duration = 80, lock_facing = true,
                    consume_after_normal_turn = true,
                });
                break;
            case "immune":
                fixture.Target.SetStatusEffect(new BattleStatusEffectState
                {
                    status_id = "test_facing_immunity", stacks = 1, duration = 200,
                    save_immunity_tags = new List<StringName> { "facing_lock" },
                });
                break;
            case "hard_control":
                fixture.Target.SetStatusEffect(new BattleStatusEffectState
                {
                    status_id = "test_hard_control", stacks = 1, duration = 100, skip_turn = true,
                });
                break;
            case "ally_too_early": fixture.Ally.SetActionProgressTyped(35); break;
            case "same_tu": fixture.Ally.SetActionProgressTyped(20); break;
            case "target_too_late":
                fixture.Target.SetActionThresholdTyped(100);
                fixture.Target.SetActionProgressTyped(0);
                break;
        }
        BattleAiScoreInput score = fixture.Score();
        _test.True(score.preview.allowed, condition + " 仍可合法施放影缝本次攻击");
        _test.Eq(score.estimated_facing_lock_follow_up_damage_basis_points, 0,
            condition + " 没有可利用的新锁向机会不虚增收益");
        _test.Eq(score.estimated_control_count, 0, condition + " 不回退成固定禁行动分");
    }

    private static SkillDefinition BuildFollowUp()
    {
        using var effect = new CombatEffectDef
        {
            effect_type = "damage", damage_tag = "fire", dice_count = 2, dice_sides = 6,
        };
        using var profile = new CombatSkillDef
        {
            skill_id = "facing_follow_up", target_mode = "unit", target_team_filter = "enemy",
            target_selection_mode = "single_unit", range_pattern = "diamond", range_value = 4,
            requires_los = true, ap_cost = 1, attack_resolution_mode = "fate_attack",
        };
        profile.effect_defs.Add(effect);
        try
        {
            return TestSkillDefinitionProjection.BuildSkill(profile.skill_id,
                combatProfile: CombatSkillDefinition.FromDiagnosticFixture(profile, profile.skill_id, "facing-follow-up"));
        }
        finally { profile.effect_defs.Clear(); }
    }

    private sealed class ScoreFixture : IDisposable
    {
        internal BattleTestFixture Battle { get; }
        internal BattleUnitState Actor { get; }
        internal BattleUnitState Ally { get; }
        internal BattleUnitState DefensiveThreat { get; }
        internal BattleUnitState Target { get; }
        internal BattleAiContext Context { get; }
        internal BattleCommand Command { get; }
        private readonly BattleAiScoreService _scorer = new();
        private readonly SkillDefinition _stitch;

        internal ScoreFixture(SkillDefinition stitch, SkillDefinition followUp, bool concealedFacingGeometry = false)
        {
            _stitch = stitch;
            Actor = Unit("stitch_actor", "player", new(2, 3));
            Ally = Unit("stitch_follow_up", "player", concealedFacingGeometry ? new(5, 3) : new(1, 3));
            DefensiveThreat = concealedFacingGeometry
                ? Unit("stitch_defensive_threat", "player", new(5, 2)) : null;
            Target = Unit("stitch_target", "enemy", new(3, 3));
            Actor.AddKnownActiveSkill(stitch.SkillId);
            Actor.SetKnownSkillLevelTyped(stitch.SkillId, 0, preserveZero: true);
            Ally.AddKnownActiveSkill(followUp.SkillId);
            Ally.SetKnownSkillLevelTyped(followUp.SkillId, 1);
            Actor.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_item_id = "test_dagger", weapon_profile_type_id = "dagger",
                weapon_range_type = "melee", weapon_family = "sword", weapon_current_grip = "one_handed", weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_pierce",
            });
            Battle = BattleTestFixture.CreateFlatBattle("ai_facing_lock", new(8, 8),
                DefensiveThreat == null ? new[] { Actor, Ally } : new[] { Actor, Ally, DefensiveThreat }, new[] { Target });
            var definitions = new Dictionary<StringName, SkillDefinition>
            {
                [stitch.SkillId] = stitch, [followUp.SkillId] = followUp,
            };
            Battle.Runtime.setup(skill_definitions: definitions);
            Battle.Runtime.SetupStateForTests(Battle.State);
            Target.SetFacing(BattleFacing.East);
            Target.SetActionThresholdTyped(40);
            Target.SetActionProgressTyped(20);
            Ally.SetActionThresholdTyped(40);
            Ally.SetActionProgressTyped(0);
            Context = new BattleAiContext
            {
                state = Battle.State, unit_state = Actor, grid_service = Battle.Runtime.GetGridService(),
                skill_cast_block_reason_callback = Battle.Runtime.GetSkillCastBlockReason,
                projected_skill_target_allowed_callback = Battle.Runtime.CanProjectedSkillAffectTarget,
            };
            Context.SetSkillDefinitions(definitions);
            _scorer.Setup(Battle.Runtime.GetDamageResolver());
            Command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id,
                skill_id = stitch.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(stitch.SkillId),
                target_unit_id = Target.unit_id, target_coord = Target.GetAnchorCoord(),
            };
        }

        internal BattleAiScoreInput Score() => _scorer.BuildSkillScoreInput(Context, _stitch, Command,
            Battle.Runtime.PreviewCommand(Command),
            _stitch.CombatProfile.EffectDefinitions.Where(effect => effect.IsUnlockedAtSkillLevel(0)).ToArray());

        public void Dispose()
        {
            Context.ClearRuntimeBindings();
            _scorer.Dispose();
            BattleTestFixture.DisposeBattleCommand(Command);
            Battle.Dispose();
        }

        private static BattleUnitState Unit(string id, string faction, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
            unit.ControlModeKind = BattleUnitControlMode.Manual;
            unit.SetCurrentStamina(100);
            unit.attribute_snapshot.SetValue("stamina_max", 100);
            unit.attribute_snapshot.SetValue("armor_class", 15);
            unit.attribute_snapshot.SetValue("base_attack_bonus", 5);
            unit.attribute_snapshot.SetValue("action_points", 2);
            return unit;
        }
    }
}
