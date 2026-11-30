using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using Godot;

public partial class run_iron_bulwark_special_preview_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var skill = TestSkillDefinitionProjection.LoadSkillDefinition("archer_breach_barrage", "iron_bulwark_special_preview");
            CheckPiercing(skill, false, false);
            CheckPiercing(skill, true, false);
            CheckPiercing(skill, false, true);
            CheckPiercing(skill, true, false, onPathRecovery: true);
            CheckProductionNecklaceBranchCost();
            CheckUnrelatedNecklacePreservesEquipmentDamage();
        }
        catch (Exception error) { _test.Fail($"Unhandled exception: {error}"); }
        RequestTestExit(_test.Finish("Iron bulwark special preview regression"));
    }

    private void CheckUnrelatedNecklacePreservesEquipmentDamage()
    {
        var snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var actor = Unit("bonus_archer", "hostile", new(1, 1));
        var target = Unit("bonus_target", "player", new(3, 1));
        var observer = Unit("bonus_observer", "player", new(3, 4));
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", addWeaponDice: true,
            useWeaponPhysicalDamageTag: true, resolveAsWeaponAttack: true);
        var skill = TestSkillDefinitionProjection.BuildSkill("bonus_preview_attack", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("bonus_preview_attack", effects: new[] { effect },
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 6));
        var party = new PartyState();
        var member = new PartyMemberState { member_id = "preview_archer", display_name = "预览弓手",
            progression = new UnitProgress { unit_id = "preview_archer" }, equipment_state = new() };
        party.SetMemberState(member);
        party.active_member_ids.Add(member.member_id);
        party.leader_member_id = member.member_id;
        using var characters = new CharacterManagementModule();
        characters.setup(party, snapshot.Skills, snapshot.Professions, snapshot.Achievements,
            snapshot.Items, snapshot.Quests, snapshot.Traits, null, new ProgressionIdentityCatalogData());
        actor.source_member_id = member.member_id;
        using var fixture = BattleTestFixture.CreateFlatBattle("bonus_preview_fallback", new(10, 6),
            new[] { target, observer }, new[] { actor });
        fixture.Runtime.setup(characters, new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill },
            item_defs: snapshot.Items, trait_defs: snapshot.Traits,
            equipment_ability_bindings: snapshot.EquipmentAbilityBindings);
        fixture.Runtime.SetupStateForTests(fixture.State);
        var item = snapshot.Items["weapon_unique_bow_thunderbow_156"];
        var equipment = new EquipmentState();
        var instance = EquipmentInstanceState.CreateInstance(item.ItemId, "preview_thunderbow");
        instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
        instance.current_durability = 200;
        StringName entrySlotId = item.EquipmentSlotIds[0];
        _test.True(equipment.SetEquippedEntry(entrySlotId, item.ItemId,
                item.GetFinalOccupiedSlotIdsTyped(entrySlotId), instance),
            "雷鸣弓应按照正式装备定义占用主手和副手。");
        member.equipment_state = equipment;
        actor.SetEquipmentView(equipment);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(actor);
        actor.AddKnownActiveSkill(skill.SkillId);
        actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
        actor.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 200);
        actor.SetCurrentStamina(200);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        actor.attribute_snapshot.SetValue("strength_modifier", 0);
        actor.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 100);
        actor.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 100);
        fixture.State.active_unit_id = actor.unit_id;
        _test.True(fixture.Runtime.GetEquipmentAbilityRuntimeService().CollectActiveBindings(actor)
            .Any(binding => binding.Binding.BindingId == "binding.weapon.bow.thunderbow.thunder_arrow"),
            "附伤反例必须具备正式雷鸣弓实例投影出的雷鸣矢binding。");
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id,
            skill_id = skill.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord() };
        command.AddTargetUnitId(target.unit_id);
        BattlePreview baseline = null;
        BattlePreview unrelated = null;
        try
        {
            baseline = fixture.Runtime.PreviewCommand(command);
            observer.EquipmentDefenseState.Sources = new[] { new BattleEquipmentDefenseSource("necklace", "necklace",
                new EquipmentLowHpRecoveryDefenseDefinition { ProfileId = "necklace", ReplacementGroupId = "necklace",
                    ThresholdPercent = 20, RecoveryDice = new DiceExpressionDefinition { FlatBonus = 10 },
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKinds.PerWorldDay, MaxUsesPerPeriod = 1, UsageKey = "necklace" }) };
            unrelated = fixture.Runtime.PreviewCommand(command);
            _test.True(baseline.allowed && unrelated.allowed, "有无路人项链时普通装备附伤攻击均应合法。");
            _test.True((baseline.DamagePreviewTyped?.MaxDamage ?? 0) > 10,
                "无项链对照必须包含雷鸣弓1d8+2主伤害之外的1d6雷鸣矢。");
            _test.Eq(unrelated.DamagePreviewTyped?.MinDamage ?? -1, baseline.DamagePreviewTyped?.MinDamage ?? -2,
                "无关路人项链不得阻断原装备附伤的最小伤害projection。");
            _test.Eq(unrelated.DamagePreviewTyped?.MaxDamage ?? -1, baseline.DamagePreviewTyped?.MaxDamage ?? -2,
                "无关路人项链不得阻断原装备附伤的最大伤害projection。");
            _test.Eq(target.GetCurrentHp(), 200, "装备附伤预览不得修改正式目标HP。");
            _test.Eq(instance.ability_usage_periods.Count, 0, "装备附伤预览不得写回实例次数。");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(baseline);
            BattleTestFixture.DisposeBattlePreview(unrelated);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void CheckProductionNecklaceBranchCost()
    {
        using var fixture = new IronBulwarkBattleFixture();
        var template = fixture.Equip(5);
        var item = fixture.Snapshot.Items["acc_iron_bulwark_necklace_9"];
        var targets = new BattleUnitState[8];
        for (int index = 0; index < targets.Length; index++)
        {
            var target = template.DuplicateForPreview();
            target.unit_id = $"necklace_target_{index}";
            target.SetAnchorCoord(new(3 + index % 4, 1 + index / 4));
            var equipment = new EquipmentState();
            var instance = EquipmentInstanceState.CreateInstance(item.ItemId, $"preview_necklace_{index}");
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            equipment.SetEquippedEntry("necklace", item.ItemId, item.GetEquipmentSlotIdsTyped(), instance);
            target.SetEquipmentView(equipment);
            fixture.Runtime._unit_factory.RefreshEquipmentProjection(target);
            target.attribute_snapshot.SetValue("hp_max", 100);
            target.attribute_snapshot.SetValue("agility", 10);
            target.SetCurrentHp(30);
            targets[index] = target;
        }
        var actor = Unit("necklace_enemy", "hostile", new(1, 1));
        fixture.Start(targets, new[] { actor });
        _test.True(actor.EquipmentTemporalState.HuntBindings.Any(binding =>
                binding.GetProfiles<EquipmentHuntProfileDefinition>().Any(profile => profile.BonusOncePerRoot || profile.CaptureBattleLimit > 0)),
            "攻击者应收到含命令级附伤或收网限次的正式猎物目录。");
        _test.Eq(actor.GetEquipmentAbilitySourcesReadViewTyped().Count, 0,
            "攻击者没有实际装备能力来源。");
        _test.Eq(BattleEquipmentHuntRules.GetActiveProfiles(fixture.State, actor).Count, 0,
            "投影目录中的猎物规则没有在攻击者身上生效。");
        bool requiresCommandScope = fixture.Resolver.RequiresCommandScopedPreview(actor, fixture.State);
        _test.False(requiresCommandScope, "未激活的猎物目录不得阻止独立目标预览分解。");
        if (requiresCommandScope)
            return;

        _test.True(targets.All(t => t.GetEquipmentAbilitySourcesReadViewTyped().Count > 0
            && t.EquipmentDefenseState.Sources.Any(s => s.Profile is EquipmentLowHpRecoveryDefenseDefinition)),
            "成本检查必须使用正式项链物品、能力binding和factory投影。");
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 20, damageTag: "physical_blunt",
            saveDc: 11, saveAbility: "agility", savePartialOnSuccess: true);
        var effects = new[] { effect, effect };
        var skill = TestSkillDefinitionProjection.BuildSkill("production_necklace_saves", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("production_necklace_saves", effects: effects,
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 8,
                targetSelectionMode: "multi_unit", minTargetCount: 1, maxTargetCount: 8));
        var watch = Stopwatch.StartNew();
        var result = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(fixture.State, actor, skill, effects,
            targets.Select(t => t.unit_id).ToArray(), fixture.Resolver, fixture.Runtime.GetGridService(), 1, false);
        watch.Stop();
        GD.Print($"Production necklace save diagnostic: targets=8 effects=2 peak_branches={result.PeakBranchCount} packet_resolutions={result.PacketResolutionCount} elapsed_ms={watch.ElapsedMilliseconds}");
        _test.True(result.PeakBranchCount <= 4, "正式纯防守项链八目标也必须按独立目标分解，不能累乘为数千分支。");
        _test.True(result.PacketResolutionCount <= targets.Length * 6,
            "独立目标的两个二分豁免效果合计至多结算六个伤害包。");
        _test.True(targets.All(t => result.Units[t.unit_id].RecoveryHealing > 0), "每个项链目标都应实际进入恢复分支。");
        _test.True(targets.All(t => t.GetCurrentHp() == 30), "正式项链preview不得写回单位HP。");
        for (int index = 0; index < targets.Length; index++)
            _test.True(EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(targets[index], $"preview_necklace_{index}",
                "bulwark.necklace.unyielding_soul", EquipmentAbilityUsagePeriodKind.PerWorldDay, 1, 3, fixture.State),
                "正式项链实例的每日次数不得被恢复分支污染。");
    }

    private void CheckPiercing(SkillDefinition skill, bool unrelatedRecovery, bool guard, bool onPathRecovery = false)
    {
        var actor = Unit("archer", "hostile", new(1, 1));
        actor.AddKnownActiveSkill(skill.SkillId);
        actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
        actor.attribute_snapshot.SetValue("strength_modifier", 0);
        actor.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 100);
        actor.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 100);
        actor.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "preview_bow", weapon_profile_type_id = "preview_bow",
            weapon_range_type = "ranged", weapon_family = "bow", weapon_current_grip = "two_handed",
            weapon_attack_range = 6, weapon_uses_two_hands = true,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 10 },
            weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 10 }, weapon_physical_damage_tag = "physical_pierce",
        });
        var first = Unit("first", "player", new(3, 1));
        var second = Unit("second", "player", new(4, 1));
        var observer = Unit("observer", "player", new(3, 4));
        void InstallDefense()
        {
        if (unrelatedRecovery)
            (onPathRecovery ? first : observer).EquipmentDefenseState.Sources = new[] { new BattleEquipmentDefenseSource("necklace", "necklace",
                new EquipmentLowHpRecoveryDefenseDefinition { ProfileId = "necklace", ReplacementGroupId = "necklace",
                    ThresholdPercent = 20, RecoveryDice = new DiceExpressionDefinition { FlatBonus = 10 },
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKinds.PerWorldDay, MaxUsesPerPeriod = 1, UsageKey = "necklace" }) };
        if (guard)
        {
            first.EquipmentDefenseState.Sources = new[] { new BattleEquipmentDefenseSource("guard", "guard",
                new EquipmentPreparedGuardDefenseDefinition { ProfileId = "guard", ReplacementGroupId = "guard",
                    ActivationSkillId = "guard", SelfReductionBasisPoints = 5000, CooldownTu = 60, OpportunityGroupId = "guard" }) };
            first.EquipmentDefenseState.Preparations["guard"] = new("guard", first.unit_id);
        }
        }
        using var fixture = BattleTestFixture.CreateFlatBattle($"special_preview_{unrelatedRecovery}_{guard}", new(10, 6),
            new[] { first, second, observer }, new[] { actor });
        fixture.Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = actor.unit_id;
        // Runtime setup reconciles equipment projection. Install this focused rule
        // fixture only after setup, so preview starts from a real prepared state.
        InstallDefense();
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id,
            skill_id = skill.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
            target_coord = actor.GetAnchorCoord() + Vector2I.Right };
        command.AddTargetCoord(command.target_coord);
        try
        {
            var preview = fixture.Runtime.PreviewCommand(command);
            _test.True(preview.allowed, $"production贯阵一矢应可用: {string.Join("|", preview.LogLinesTyped)}");
            _test.Eq(preview.TargetUnitIdsTyped.Count, 2, "正式预览应保留直线路径的两个目标。");
            _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? -1, guard ? 26 : 20,
                "无防守/无关项链保留正式首目标200%展示；真实守护命令为首10+次16。");
            var scenario = BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(fixture.State, actor, skill,
                skill.CombatProfile.EffectDefinitions, preview.TargetUnitIdsTyped, fixture.Runtime.GetDamageResolver(),
                fixture.Runtime.GetGridService(), BattleDamagePreviewRollMode.Maximum, 1, 1, true);
            _test.Eq(scenario.Units[first.unit_id].DirectHpDamage, guard ? 10 : 20, "第一段必须先保留200%再施加守护。");
            _test.Eq(scenario.Units[second.unit_id].DirectHpDamage, 16, "第二段必须保留成功命中后的160%伤害。");
            var context = new BattleAiContext { state = fixture.State, unit_state = actor, grid_service = fixture.Runtime.GetGridService() };
            context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
            using var scorer = new BattleAiScoreService();
            scorer.Setup(fixture.Runtime.GetDamageResolver());
            var score = scorer.BuildSkillScoreInput(context, skill, command, preview, skill.CombatProfile.EffectDefinitions);
            int firstDamage = score.damage_estimates_by_target_id[first.unit_id].Sum(e => e.HpDamage);
            int secondDamage = score.damage_estimates_by_target_id[second.unit_id].Sum(e => e.HpDamage);
            _test.Eq(firstDamage, guard ? 6 : 12, "AI应使用200%弓均值及守护，不能被原始1W覆盖。");
            _test.True(secondDamage >= 9, "AI后续段应保留canonical命中衰减期望，不能退回1W。");
            _test.Eq(first.GetCurrentHp(), 200, "HUD和AI不得写回首目标HP。");
            _test.Eq(second.GetCurrentHp(), 200, "HUD和AI不得写回后续目标HP。");
            _test.Eq(first.EquipmentDefenseState.Preparations.Count, guard ? 1 : 0, "preview不得消费正式守护准备。");
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        finally { BattleTestFixture.DisposeBattleCommand(command); }
    }

    private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, coord, currentAp: 2, currentHp: 200);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 200);
        unit.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 200);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 1);
        unit.SetCurrentStamina(200);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        return unit;
    }
}
