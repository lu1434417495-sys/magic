using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_shadow_stitch_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_shadow_stitch";
    private static readonly StringName StatusId = "facing_locked";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        // Report the original skill-domain diagnostics before cross-domain startup
        // can reduce them to missing skill references in enemy content.
        using var registry = new SkillContentRegistry();
        var errors = registry.Validate();
        _test.Eq(errors.Count, 0, "生产技能目录通过正式领域校验: " + string.Join(" | ", errors));
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(SkillId);
            TestContent(skill);
            TestSchema();
            TestStatusRoundTrip(skill);
            foreach (string outcome in new[] { "hit", "shield", "miss", "critical", "immune", "status_immune", "kill", "repeat" })
                TestAttackOutcome(skill, outcome);
            foreach (string weapon in new[] { "dagger", "shortsword", "longsword" })
                TestPreviewAndWeaponGate(skill, weapon);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Shadow stitch content regression"));
    }

    private void TestContent(SkillDefinition skill)
    {
        CombatSkillDefinition combat = skill.CombatProfile;
        _test.Eq(skill.NonCoreMaxLevel, 3, "成长前3级上限");
        _test.Eq(skill.MaxLevel, 5, "成长后5级上限");
        _test.Eq(skill.MasteryCurve.Take(3).Sum(), 200, "成长门槛累计200熟练度");
        _test.Eq(skill.MasteryCurve.Sum(), 560, "满级累计560熟练度");
        _test.Eq(skill.AttributeGrowthProgress[new StringName("agility")], 40, "敏捷成长进度40");
        _test.Eq(skill.AttributeGrowthProgress[new StringName("willpower")], 20, "意志成长进度20");
        _test.True(skill.Tags.Contains(new StringName("rogue")), "刺客职业标签");
        _test.True(combat.RequiresLos, "要求视线");
        _test.Eq(combat.WeaponRangePolicy, new StringName("configured"), "固定配置范围");
        for (int level = 0; level <= 5; level++)
        {
            var costs = combat.GetEffectiveResourceCostValues(level);
            var effects = ActiveEffects(skill, level);
            CombatEffectDefinition damage = effects.Single(e => e.EffectKind == BattleEffectKind.Damage);
            CombatEffectDefinition status = effects.Single(e => e.LockFacing);
            _test.Eq(effects.Length, 2, $"L{level}一次伤害与一次锁向");
            _test.Eq(costs.ApCost, 1, $"L{level} AP");
            _test.Eq(costs.StaminaCost, level < 2 ? 22 : level < 4 ? 20 : 18, $"L{level}体力");
            _test.Eq(costs.MpCost + costs.AuraCost, 0, $"L{level}无MP斗气消耗");
            _test.Eq(costs.CooldownTu, level < 5 ? 80 : 60, $"L{level}冷却");
            _test.Eq(combat.GetEffectiveRangeValue(level), 1, $"L{level}距离1");
            _test.Eq(damage.DiceCount, 1, $"L{level}技能骰数量");
            _test.Eq(damage.DiceSides, level < 3 ? 4 : 6, $"L{level}技能骰面");
            _test.True(damage.ResolveAsWeaponAttack && damage.AddWeaponDice, "沿用正式武器攻击伤害");
            _test.Eq(status.DurationTu, 80, "锁向时限固定80TU");
            _test.True(status.ConsumeAfterNormalTurn && !status.SkipTurn && !status.BreakOnPositiveDamage,
                "正常行动结束消费，不跳过行动也不受伤解除");
            _test.Eq(status.SaveDc, 0, "没有额外豁免");
            _test.Eq(status.SaveTag, new StringName("facing_lock"), "精准锁向免疫标签");
            _test.Eq(status.StatusReapplicationPolicy, CombatStatusReapplicationPolicy.IgnoreWhileActive,
                "有效状态期间忽略重施");
        }
    }

    private void TestSchema()
    {
        using var fixtureEffect = new CombatEffectDef
        {
            effect_type = "status", status_id = StatusId, duration_tu = 80,
            lock_facing = true, consume_after_normal_turn = true,
            status_reapplication_policy = "ignore_while_active", save_tag = "facing_lock",
        };
        var fixtureErrors = TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(fixtureEffect, "lock_schema");
        _test.Eq(fixtureErrors.Count, 0, "锁向可仅检查免疫而不投豁免: " + string.Join(" | ", fixtureErrors));
        fixtureEffect.lock_facing = false;
        _test.True(TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(fixtureEffect, "lock_schema")
            .Any(e => e.Contains("save_tag requires")), "无锁向声明不得放宽历史无DC豁免配置");
        string effect = """
            {"effect_type":"status","payload":{},"status_id":"facing_locked","duration_tu":80,"lock_facing":true,"consume_after_normal_turn":true,"status_reapplication_policy":"ignore_while_active","save_tag":"facing_lock"}
            """;
        var parsed = Parse(effect);
        _test.True(parsed.HasValue, "完整锁向字段可导入");
        if (parsed.HasValue)
        {
            var projected = SkillDefinitionProjector.Project(parsed.Value).CombatProfile.EffectDefinitions.Single();
            _test.True(projected.LockFacing && projected.ConsumeAfterNormalTurn, "正式定义保存生命周期字段");
            _test.True(projected.WithEffectType("apply_status").LockFacing, "effect copy保留锁向");
            _test.Eq(projected.WithWeaponDiceMultiplier(2).StatusReapplicationPolicy,
                CombatStatusReapplicationPolicy.IgnoreWhileActive, "damage multiplier copy保留重施策略");
            string json = new ContentCanonicalJsonWriter().Write(parsed.Value, SkillCanonicalJsonSchema.EntrySchema, indented: false);
            var roundTrip = SkillJsonImportParser.Parse(new JsonContentEntryContext("skills", "probe", "probe", ""), json);
            _test.True(roundTrip.HasValue && roundTrip.Value.CombatProfile.EffectDefs.Single().LockFacing,
                "canonical JSON roundtrip不丢状态字段");
            var wrongKind = Parse(effect.Replace("\"effect_type\":\"status\"", "\"effect_type\":\"damage\""));
            _test.True(wrongKind.HasValue && new SkillImportModelValidator().ValidateMessages(wrongKind.Value)
                .Any(e => e.Contains("status lifecycle fields")), "非状态效果拒绝锁向与消费字段");
        }
        foreach (string bad in new[] { "\"unknown\"", "\"\"", "null", "42" })
        {
            var invalid = Parse(effect.Replace("\"ignore_while_active\"", bad));
            _test.False(invalid.HasValue, "重施策略严格拒绝非法值 " + bad);
            _test.True(invalid.Diagnostics.Any(d => d.JsonPointer.EndsWith("/status_reapplication_policy")),
                "非法重施策略定位精确字段");
        }
        _test.False(Parse(effect.Replace("\"lock_facing\":true", "\"lock_facing\":\"true\"")).HasValue,
            "锁向必须是布尔值");
    }

    private void TestStatusRoundTrip(SkillDefinition skill)
    {
        CombatEffectDefinition effect = skill.CombatProfile.EffectDefinitions.Single(e => e.LockFacing);
        BattleStatusEffectState status = BattleStatusSemanticTable.MergeStatus(effect, "source");
        _test.True(status.lock_facing && status.consume_after_normal_turn, "状态投影保存锁向与正常行动消费");
        _test.True(BattleStatusSemanticTable.IsDispellableHarmfulStatusEntry(status), "锁向属于可驱散负面状态");
        _test.True(status.DuplicateState().lock_facing, "clone保留锁向");
        using var lease = status.ToDictionaryLease();
        BattleStatusEffectState restored = BattleStatusEffectState.FromDictionary(lease.Value);
        _test.True(restored?.lock_facing == true && restored.consume_after_normal_turn, "strict codec保留生命周期");
        var parameters = lease.Value["params"].AsGodotDictionary();
        parameters["lock_facing"] = "true";
        _test.True(BattleStatusEffectState.FromDictionary(lease.Value) == null, "strict codec拒绝锁向字符串伪布尔");
        status.duration = 30;
        _test.True(BattleStatusSemanticTable.MergeStatus(effect, "other", status) == null, "重复施加无新增结果");
        _test.Eq(status.duration, 30, "重复不延长剩余时限");
        _test.Eq(status.source_unit_id, new StringName("source"), "重复不替换原来源");
        status.duration = 0;
        _test.True(BattleStatusSemanticTable.MergeStatus(effect, "other", status)?.duration == 80,
            "过期状态可重新施加");
    }

    private void TestAttackOutcome(SkillDefinition skill, string outcome)
    {
        var actor = Unit("actor", "player", new(1, 1));
        var target = Unit("target", "enemy", new(2, 1));
        actor.source_member_id = "member";
        ApplyWeapon(actor, "dagger");
        if (outcome == "shield") target.ReplaceShieldStateTyped(100, 100, 100, "shield", target.unit_id, "shield");
        if (outcome == "immune") target.AddSaveImmunityTagTyped("facing_lock");
        if (outcome == "status_immune") target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "lock_immunity", stacks = 1, duration = 80,
            save_immunity_tags = new List<StringName> { "facing_lock" },
        });
        if (outcome == "kill") target.SetCurrentHp(1);
        if (outcome == "repeat") target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = StatusId, stacks = 1, duration = 20, source_unit_id = "earlier", lock_facing = true,
            consume_after_normal_turn = true,
        });
        using var resolver = new FixedHitMaxDamageResolver();
        using var hit = new OutcomeHitResolver { Miss = outcome == "miss", Critical = outcome == "critical" };
        resolver.SetHitResolver(hit);
        CombatEffectDefinition[] effects = ActiveEffects(skill, 0);
        AttackEffectResolutionResult result = resolver.ResolveAttackEffects(actor, target, effects,
            hit.BuildSkillAttackCheck(actor, target, skill), new AttackContext { SkillId = SkillId });
        bool expected = outcome is "hit" or "shield" or "critical";
        _test.Eq(hit.Calls, 1, outcome + "伤害与状态共用一次命中检定");
        _test.Eq(result.StatusEffectIds.Contains(StatusId), expected, outcome + "只按新增状态报告成功");
        _test.Eq(result.SaveResults.Length, 0, outcome + "不额外豁免");
        if (outcome == "shield") _test.True(result.ShieldAbsorbed > 0 && target.GetCurrentHp() == 100,
            "护盾全吸收仍允许锁向");
        if (outcome == "repeat") _test.Eq(target.GetStatusEffect(StatusId).duration, 20, "真实重复命中不刷新");
        if (outcome == "kill") _test.False(target.HasStatusEffect(StatusId), "直接击杀不留下锁向");
        AttackEffectResolutionResult? repeatedResult = expected
            ? resolver.ResolveAttackEffects(actor, target, effects,
                hit.BuildSkillAttackCheck(actor, target, skill), new AttackContext { SkillId = SkillId })
            : null;
        if (repeatedResult.HasValue)
            _test.False(repeatedResult.Value.StatusEffectIds.Contains(StatusId),
                outcome + "再次真实命中已有锁向不报告新增状态");
        using var mastery = new BattleSkillMasteryService();
        foreach (int rank in new[] { 1, 2, 3 })
        {
            target.attribute_snapshot.SetValue("fortune_mark_target", rank == 2 ? 1 : 0);
            target.attribute_snapshot.SetValue("boss_target", rank == 3 ? 1 : 0);
            mastery.Clear();
            mastery.RecordTargetResult(actor, target, skill, result);
            if (repeatedResult.HasValue)
                mastery.RecordTargetResult(actor, target, skill, repeatedResult.Value);
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), expected ? rank : 0,
                outcome + "按普通/精英/Boss结算，重复锁向无额外熟练度 " + rank);
        }
    }

    private void TestPreviewAndWeaponGate(SkillDefinition skill, string weapon)
    {
        var actor = Unit("actor", "player", new(1, 1));
        var target = Unit("target", "enemy", new(2, 1));
        actor.AddKnownActiveSkill(SkillId); actor.SetKnownSkillLevelTyped(SkillId, 0, preserveZero: true);
        ApplyWeapon(actor, weapon);
        using var fixture = BattleTestFixture.CreateFlatBattle("stitch", new(5, 5), new[] { actor }, new[] { target });
        fixture.Runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id, skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        var previews = new List<BattlePreview>();
        try
        {
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            previews.Add(preview);
            _test.Eq(preview.allowed, weapon != "longsword", weapon + "正式武器门槛");
            if (weapon == "longsword")
            {
                using var rejected = fixture.Runtime.IssueCommand(command);
                _test.Eq(actor.GetCurrentAp(), 2, "非法武器拒绝前不付AP");
                _test.Eq(actor.GetCooldownTyped(SkillId), 0, "非法武器不启动冷却");
                return;
            }
            _test.Eq(preview.StatusContributionPreviewsTyped.Count, 1, "合法目标预览本次锁向");
            _test.True(preview.StatusContributionPreviewsTyped.Single().LocksFacing, "预览使用typed锁向事实");
            _test.False(target.HasStatusEffect(StatusId), "预览不施加真实状态");
            target.SetStatusEffect(BattleStatusSemanticTable.MergeStatus(skill.CombatProfile.EffectDefinitions.Single(e => e.LockFacing), actor.unit_id));
            BattlePreview repeated = fixture.Runtime.PreviewCommand(command);
            previews.Add(repeated);
            _test.Eq(repeated.StatusContributionPreviewsTyped.Count, 0, "已有锁向不预览新增控制");
            target.EraseStatusEffect(StatusId); target.AddSaveImmunityTagTyped("facing_lock");
            BattlePreview immune = fixture.Runtime.PreviewCommand(command);
            previews.Add(immune);
            _test.True(immune.allowed, "状态免疫不禁止武器伤害");
            _test.Eq(immune.StatusContributionPreviewsTyped.Count, 0, "免疫无新增控制预览");
            fixture.State.PutTemporaryEdgeFeature(new BattleTemporaryEdgeFeatureState
            {
                OriginCoord = actor.GetAnchorCoord(), Direction = Vector2I.Right,
                BindingId = "stitch_wall", ActionId = "stitch_wall",
                CreatedAtTu = 0, ExpiresAtTu = 100, Feature = BattleEdgeFeatureState.MakeWall(),
            }, false, 0);
            BattlePreview wall = fixture.Runtime.PreviewCommand(command);
            previews.Add(wall);
            _test.False(wall.allowed, "相邻目标隔墙不可见，付费前拒绝");
            _test.False(fixture.Runtime.CanProjectedSkillAffectTarget(actor, target, skill),
                "AI目标投影与正式预览共同拒绝隔墙锁向攻击");
            using var blocked = fixture.Runtime.IssueCommand(command);
            _test.Eq(actor.GetCurrentAp(), 2, "墙体遮挡不消耗AP");
            _test.Eq(actor.GetCooldownTyped(SkillId), 0, "墙体遮挡不启动冷却");
        }
        finally
        {
            foreach (BattlePreview item in previews) BattleTestFixture.DisposeBattlePreview(item);
        }
    }

    private static ContentImportStageResult<SkillImportModel> Parse(string effect) => SkillJsonImportParser.Parse(
        new JsonContentEntryContext("skills", "probe", "probe", ""),
        "{\"skill_id\":\"probe\",\"display_name\":\"Probe\",\"combat_profile\":{\"skill_id\":\"probe\",\"effect_defs\":[" + effect + "]}}");
    private static CombatEffectDefinition[] ActiveEffects(SkillDefinition skill, int level) =>
        skill.CombatProfile.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
    private static BattleUnitState Unit(string id, string faction, Vector2I coord)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
        unit.attribute_snapshot.SetValue("stamina_max", 100); unit.SetCurrentStamina(100);
        unit.attribute_snapshot.SetValue("armor_class", 15);
        unit.attribute_snapshot.SetValue("base_attack_bonus", 5);
        return unit;
    }
    private static void ApplyWeapon(BattleUnitState actor, string type) => actor.ApplyWeaponProjectionTyped(new WeaponProjection
    {
        weapon_profile_kind = "equipped", weapon_item_id = "test_weapon", weapon_profile_type_id = type,
        weapon_range_type = "melee", weapon_family = "sword", weapon_current_grip = "one_handed", weapon_attack_range = 3,
        weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
        weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_slash",
    });
    private sealed class OutcomeHitResolver : FixedHitResolver
    {
        internal bool Miss, Critical;
        internal int Calls;
        public override AttackResolutionMetadata ResolveAttackMetadata(BattleUnitState source, BattleUnitState target,
            AttackCheckInput check, AttackContext context)
        {
            Calls++;
            return BuildFixedAttackMetadata(check, context, Miss ? "miss" : Critical ? "critical_hit" : "hit",
                !Miss, Critical, Miss);
        }
    }
}
