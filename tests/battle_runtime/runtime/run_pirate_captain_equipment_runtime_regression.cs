using System;
using System.Linq;
using Godot;

public partial class run_pirate_captain_equipment_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { HookSaveAndMovement(); FlagUsage(); FlagExpiry(); Flask(); AiClassification(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Pirate captain equipment runtime regression"));
    }
    private void HookSaveAndMovement()
    {
        using var f = new run_prepared_targeted_movement_regression.Fixture(5);
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Target, new Vector2I(6, 4));
        var snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var effects = snapshot.Skills["equipment_pirate_hook"].CombatProfile.EffectDefinitions;
        var effect = effects.Single(e => e.EffectKind == BattleEffectKind.ForcedMove);
        _test.Eq(BattleSaveResolver.ResolveSaveDc(f.Captain, effect), 18, "钩索使用固定力量 DC18。");
        var success = BattleSaveResolver.ResolveSaveResult(f.Captain, f.Target, effect, BattleSaveContext.WithSaveRollOverrides(new[] { 20 }));
        var failure = BattleSaveResolver.ResolveSaveResult(f.Captain, f.Target, effect, BattleSaveContext.WithSaveRollOverrides(new[] { 1 }));
        _test.True(success.Success, "自然20通过钩索豁免。");
        _test.False(failure.Success, "自然1未通过钩索豁免。");
        var preview = BattlePullTowardSourceRules.BuildPreview(f.State, f.Runtime.GetGridService(), f.Captain, f.Target,
            effects, BattleSaveContext.ForSkill("equipment_pirate_hook").WithForcedMoveRider());
        var start = f.Target.GetAnchorCoord();
        using (var batch = new BattleEventBatch())
        {
            int moved = f.Runtime._special_skill_resolver.ApplyForcedMoveEffect(f.Captain, f.Target, effect, batch,
                BattleForcedMoveContext.Empty, BattleSaveContext.WithSaveRollOverrides(new[] { 1 }));
            _test.True(moved > 0, "豁免失败时正式拉近 owner 应移动目标。");
            _test.Eq(f.Target.GetAnchorCoord(), preview.DestinationCoord, "失败分支真实落点应与预览一致。");
        }
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Target, start);
        using (var batch = new BattleEventBatch())
        {
            int moved = f.Runtime._special_skill_resolver.ApplyForcedMoveEffect(f.Captain, f.Target, effect, batch,
                BattleForcedMoveContext.Empty, BattleSaveContext.WithSaveRollOverrides(new[] { 20 }));
            _test.Eq(moved, 0, "成功豁免不拉近。");
        }
        f.Target.SetBodySizeProjection(4);
        using (var batch = new BattleEventBatch())
            _test.Eq(f.Runtime._special_skill_resolver.ApplyForcedMoveEffect(f.Captain, f.Target, effect, batch,
                BattleForcedMoveContext.Empty, BattleSaveContext.WithSaveRollOverrides(new[] { 1 })), 0, "体型4超过上限，不拉近。");
        f.Target.SetBodySizeProjection(1);
        f.Target.SetStatusEffect(new BattleStatusEffectState { status_id = "pirate_test_move_immunity", stacks = 1, duration = 60, forced_move_immune = true });
        var command = f.Skill("equipment_pirate_hook");
        var commandPreview = f.Runtime.PreviewCommand(command);
        _test.True(commandPreview.allowed, "免疫只降低收益，不禁止合法钩索。");
        using (var batch = f.Runtime.IssueCommand(command)) { }
        _test.Eq(f.Target.GetAnchorCoord(), start, "强制位移免疫时真实命令不移动目标。");
        _test.False(f.Runtime.PreviewCommand(command).allowed, "第一次钩索进入60 TU冷却。");
        BattleTestFixture.DisposeBattlePreview(commandPreview);
        BattleTestFixture.DisposeBattleCommand(command);
    }
    private void FlagUsage()
    {
        using var f = new run_prepared_targeted_movement_regression.Fixture(10);
        var command = f.Skill("equipment_pirate_black_flag");
        int nonce = f.State.attack_roll_nonce;
        var preview = f.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "升旗可预览。");
        _test.True(preview.DamagePreviewTyped == null, "升旗预览不伪造伤害。");
        var grants = preview.EquipmentAbilityPreviewTyped.Actions.SelectMany(action => action.PreparedMovements).ToArray();
        _test.True(grants.Length > 0 && grants.All(grant => grant.MaxDistance == 3),
            "升旗预览的赠送登船步显示强化后的三格上限。");
        _test.Eq(f.State.attack_roll_nonce, nonce, "升旗预览不消费随机数。");
        _test.False(f.Captain.HasStatusEffect("pirate_black_flag"), "预览不产生正式黑帆。");
        using (var batch = f.Runtime.IssueCommand(command)) { }
        var status = f.Captain.GetStatusEffect("pirate_black_flag");
        _test.True(status != null, "升旗真实命令产生状态。");
        _test.Eq(status?.duration ?? 0, 240, "黑帆持续240 TU。");
        _test.True(status?.source_unit_id == f.Captain.unit_id, "黑帆绑定发令者。");
        _test.Eq(AttackAura(f), 2, "旗域为圈内队友提供攻击+2。");
        _test.Eq(SaveAura(f), 1, "旗域为圈内队友提供豁免+1。");
        f.ReplaceHeadWithTrinket();
        _test.Eq(AttackAura(f), 0, "低于十件后旗域攻击加值立即消失。");
        _test.Eq(SaveAura(f), 0, "低于十件后旗域豁免加值立即消失。");
        f.Activate(f.Captain);
        _test.False(f.Runtime.PreviewCommand(command).allowed, "同一战斗升旗不可第二次使用。");
        BattleTestFixture.DisposeBattlePreview(preview);
        BattleTestFixture.DisposeBattleCommand(command);
    }
    private void FlagExpiry()
    {
        using var f = new run_prepared_targeted_movement_regression.Fixture(10);
        f.Grant("equipment_pirate_black_flag");
        _test.Eq(AttackAura(f), 2, "升旗后光环有效。");
        f.State.phase = "timeline_running"; f.State.active_unit_id = "";
        f.State.timeline.ready_unit_ids.Clear(); f.State.timeline.tu_per_tick = 5;
        foreach (var unit in f.State.GetUnitsTyped()) unit.SetActionThresholdTyped(1_000_000);
        using (var batch = f.Runtime.advance(48)) { }
        _test.Eq(f.State.timeline.current_tu, 240, "时间线实际推进到240 TU。");
        _test.Eq(AttackAura(f), 0, "240 TU 到期后旗域攻击加值消失。");
        _test.Eq(SaveAura(f), 0, "240 TU 到期后旗域豁免加值消失。");
    }
    private static int AttackAura(run_prepared_targeted_movement_regression.Fixture f)
    {
        var skill = TestSkillDefinitionProjection.BuildSkill("pirate_aura_probe");
        var policy = f.Runtime.GetAttackCheckPolicyService();
        var context = policy.BuildSkillDefinitionAttackContext(f.State, f.A, f.Target, skill,
            "pirate_aura_probe", "pirate_aura_probe", false);
        return policy.BuildModifierBundle(context).Breakdown
            .Where(spec => spec.source_domain == "equipment_ability_aura").Sum(spec => spec.modifier_delta);
    }
    private static int SaveAura(run_prepared_targeted_movement_regression.Fixture f)
    {
        var query = f.Runtime.GetEquipmentAbilityRuntimeService().SaveModifierQuery as IBattleEquipmentCheckAuraQuery;
        return BattleEquipmentCheckAuraRules.SelectHighestPerGroup(query?.CollectSaveAuras(
            new BattleEquipmentSaveModifierContext { SourceUnit = f.Target, TargetUnit = f.A,
                BattleState = f.State, SaveAbility = "agility", SaveTag = "magic" })
            ?? Array.Empty<BattleEquipmentCheckAuraBonus>()).Sum(candidate => candidate.Bonus);
    }
    private void Flask()
    {
        using var f = new run_prepared_targeted_movement_regression.Fixture(10);
        f.A.SetStatusEffect(new BattleStatusEffectState { status_id = "frightened", source_unit_id = f.Target.unit_id,
            duration = 180, stacks = 1, power = 1 });
        var command = f.Skill("equipment_pirate_flask", f.A);
        _test.True(f.Runtime.PreviewCommand(command).allowed, "酒壶能选择范围内友军。");
        using (var batch = f.Runtime.IssueCommand(command)) { }
        _test.False(f.A.HasStatusEffect("frightened"), "酒壶解除恐惧。");
        var status = f.A.GetStatusEffect("pirate_flask_courage");
        _test.True(status != null, "酒壶授予来源绑定的勇气状态。");
        _test.Eq(status?.duration ?? 0, 120, "酒壶勇气持续120 TU。");
        var fear = BattleSaveResolver.ResolveSaveResult(f.Captain, f.A,
            BattleRuntimeEffectDefinitions.StaticSave(14, "willpower", "frightened"), BattleSaveContext.WithSaveRollOverrides(new[] { 10 }));
        var other = BattleSaveResolver.ResolveSaveResult(f.Captain, f.A,
            BattleRuntimeEffectDefinitions.StaticSave(14, "willpower", "poison"), BattleSaveContext.WithSaveRollOverrides(new[] { 10 }));
        _test.Eq(fear.Bonus - other.Bonus, 2, "勇气只给恐惧豁免+2，不给全部豁免。");
        var equipment = f.Captain.GetEquipmentView().DuplicateState();
        f.Captain.SetEquipmentView(new EquipmentState());
        f.Runtime._unit_factory.RefreshEquipmentProjection(f.Captain);
        _test.False(f.A.HasStatusEffect("pirate_flask_courage"), "来源移除时队友身上的酒壶状态清理。");
        f.Captain.SetEquipmentView(equipment);
        f.Runtime._unit_factory.RefreshEquipmentProjection(f.Captain);
        f.Activate(f.Captain);
        var restored = f.Skill("equipment_pirate_flask", f.A);
        _test.False(f.Runtime.PreviewCommand(restored).allowed, "同一酒壶实例拆装后当日不能重复使用。");
        BattleTestFixture.DisposeBattleCommand(restored);
        BattleTestFixture.DisposeBattleCommand(command);
    }
    private void AiClassification()
    {
        var snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var binding = snapshot.EquipmentAbilityBindings.Values.Single(value =>
            value.GrantedActions.Any(grant => grant.SkillId == "equipment_pirate_boarding_command"));
        _test.True(BattleAiSkillAffordanceClassifier.HasGrantedTargetedMovementPreparation(binding,
            "equipment_pirate_boarding_command"), "AI 应识别单技能绑定的正式准备动作。");
        var ambiguous = new EquipmentAbilityBindingDefinition
        {
            BindingId = "pirate_test_ambiguous", Reactions = binding.Reactions,
            GrantedActions = binding.GrantedActions.Concat(new[] { new EquipmentGrantedActionDefinition
            { GrantedKind = EquipmentGrantedActionKind.Skill, SkillId = "pirate_test_other" } }).ToArray(),
        };
        _test.False(BattleAiSkillAffordanceClassifier.HasGrantedTargetedMovementPreparation(ambiguous,
            "equipment_pirate_boarding_command"), "多技能 grant 的未限定反应不得归属为准备动作。");
    }

}
