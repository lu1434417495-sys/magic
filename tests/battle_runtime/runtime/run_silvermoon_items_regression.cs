using System;
using Godot;

public partial class run_silvermoon_items_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestMoonFlashAndDailyPersistence();
            TestSuccessfulSave();
            TestRejectedMoonlightPreservesDailyUse();
            TestMoonlightGrantAndSourceIndependence();
            TestProductionEnvironmentalArmorClass();
            TestEnhancedVolleyFromNightOrArtificialMoonlight();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Silvermoon item battle regression"));
    }

    private void TestMoonFlashAndDailyPersistence()
    {
        using var fixture = new SilvermoonSetTestFixture();
        var target = SilvermoonSetTestFixture.Enemy();
        fixture.Setup(false, target);
        StringName skill = "equipment_silvermoon_moon_flash";
        var entry = fixture.EquipmentSkill(skill);
        _test.True(entry?.IsSelectable == true, "斗篷授予正式每日技能。");
        if (entry == null) return;
        var command = fixture.Command(skill, target, equipment: true);
        int hp = target.GetCurrentHp();
        int ap = fixture.Source.GetCurrentAp();
        int mp = fixture.Source.GetCurrentMp();
        var preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "月光致盲预览合法。");
        _test.True(fixture.EquipmentSkill(skill)?.IsSelectable == true, "预览不消费每日额度。");
        fixture.Runtime.IssueCommand(command);
        _test.Eq(hp - target.GetCurrentHp(), 17, "2D8最大16+吊坠共鸣1，无十件50%或月辉。");
        _test.Eq(fixture.Source.GetCurrentAp(), ap - 1, "仅消费1 AP。");
        _test.Eq(fixture.Source.GetCurrentMp(), mp, "不消费MP。");
        _test.True(target.HasStatusEffect("blind"), "同一次体质豁免失败附加致盲。");
        _test.Eq(target.GetStatusEffect("blind")?.duration ?? 0, 60, "致盲持续60 TU。");
        fixture.ResetActivation();
        _test.False(fixture.EquipmentSkill(skill)?.IsSelectable == true, "同一世界日不允许第二次。");

        var instance = fixture.Source.GetEquipmentView().GetEquippedInstance("cloak");
        using var payload = instance.ToDictionary();
        var restored = EquipmentInstanceState.FromDictionary(payload);
        _test.True(restored != null && restored.instance_id == instance.instance_id, "正式实例保存读回保留身份。");
        fixture.Source.GetEquipmentView().SetEquippedEntry("cloak", restored.item_id, new StringName[] { "cloak" }, restored);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.ResetActivation();
        _test.False(fixture.EquipmentSkill(skill)?.IsSelectable == true, "保存读回/重新穿戴不刷新日额度。");
        fixture.State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
            new Godot.Collections.Dictionary { ["world_step"] = 22 }));
        var nextDayEntry = fixture.EquipmentSkill(skill);
        _test.True(nextDayEntry?.IsSelectable == true, $"进入下一真实世界日后恢复一次。reason={nextDayEntry?.DisabledReason}");
    }

    private void TestSuccessfulSave()
    {
        using var fixture = new SilvermoonSetTestFixture(pieces: 8);
        var target = SilvermoonSetTestFixture.Enemy();
        fixture.Setup(false, target);
        fixture.Resolver.SaveRoll = 20;
        int hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(fixture.Command("equipment_silvermoon_moon_flash", target, equipment: true));
        _test.Eq(hp - target.GetCurrentHp(), 8, "体质豁免成功将2D8减半。");
        _test.False(target.HasStatusEffect("blind"), "豁免成功不致盲。");
        fixture.ResetActivation();
        _test.False(fixture.EquipmentSkill("equipment_silvermoon_moon_flash")?.IsSelectable == true,
            "目标豁免成功仍消费已提交的每日次数。");
    }

    private void TestRejectedMoonlightPreservesDailyUse()
    {
        using var fixture = new SilvermoonSetTestFixture();
        fixture.Setup(false, SilvermoonSetTestFixture.Enemy());
        var entry = fixture.EquipmentSkill("equipment_silvermoon_moonlight");
        var invalid = MoonlightCommand(fixture, new Vector2I(11, 9));
        int ap = fixture.Source.GetCurrentAp();
        _test.False(fixture.Runtime.PreviewCommand(invalid).allowed,
            "超出六格施法范围的人工月光应被预览拒绝。");
        fixture.Runtime.IssueCommand(invalid);
        _test.Eq(fixture.Source.GetCurrentAp(), ap, "被拒绝的人工月光不消费AP。");
        _test.True(fixture.EquipmentSkill(entry.EntryRef.SkillId)?.IsSelectable == true,
            "被拒绝的人工月光不消费每日次数。");
        _test.False(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State,
            fixture.Runtime._grid_service, invalid.target_coord), "非法落点不生成月光场。");
        var valid = MoonlightCommand(fixture, fixture.Source.GetAnchorCoord());
        _test.True(fixture.Runtime.PreviewCommand(valid).allowed, "拒绝后仍能提交合法人工月光。");
        fixture.Runtime.IssueCommand(valid);
        _test.True(BattleLocalIlluminationRules.IsUnitMoonlit(fixture.State,
            fixture.Runtime._grid_service, fixture.Source), "合法重试生成实际月光场。");
        fixture.ResetActivation();
        _test.False(fixture.EquipmentSkill(entry.EntryRef.SkillId)?.IsSelectable == true,
            "合法提交仅消费一次每日额度。");
    }

    private void TestMoonlightGrantAndSourceIndependence()
    {
        using var fixture = new SilvermoonSetTestFixture();
        fixture.Setup(false, SilvermoonSetTestFixture.Enemy());
        StringName skill = "equipment_silvermoon_moonlight";
        var entry = fixture.EquipmentSkill(skill);
        _test.True(entry?.IsSelectable == true, "吊坠授予人工月光技能。");
        if (entry == null) return;
        var center = fixture.Source.GetAnchorCoord();
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = fixture.Source.unit_id,
            skill_id = skill, skill_entry_id = entry.EntryRef.SkillEntryId, target_coord = center,
        };
        command.AddTargetCoord(center);
        _test.True(fixture.Runtime.PreviewCommand(command).allowed, "脚下可放置光源。");
        fixture.Runtime.IssueCommand(command);
        var grid = new BattleGridService();
        _test.True(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State, grid, center + new Vector2I(3, 0)),
            "真实授予技能生成半径3月光。");
        _test.False(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State, grid, center + new Vector2I(4, 0)),
            "半径外一格不受月光影响。");
        _test.False(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State, grid, center + new Vector2I(2, 2)),
            "月光使用曼哈顿距离，斜向2+2格也在半径外。");
        _test.False(fixture.State.GetEnvironmentSnapshot().HasGlobalTag("night"), "白天人工月光不改成夜晚。");
        fixture.Source.GetEquipmentView().PopEquippedInstance("special_trinket");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.Source.SetAnchorCoord(new Vector2I(10, 8));
        _test.True(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State, grid, center),
            "光源提交后保持原落点，不随卸装/人物移动消失。");
        fixture.State.timeline.current_tu = 299;
        _test.True(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State, grid, center), "299 TU仍有效。");
        fixture.State.timeline.current_tu = 300;
        _test.False(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State, grid, center), "300 TU精确到期。");
    }

    private void TestProductionEnvironmentalArmorClass()
    {
        using var fixture = new SilvermoonSetTestFixture();
        var attacker = SilvermoonSetTestFixture.Enemy(coord: new Vector2I(5, 3));
        fixture.Setup(false, attacker);
        _test.True(fixture.Source.SetBodySizeCategory("large"), "多格角色使用正式体型投影。");
        var occupied = new BattleUnitReadView(fixture.Source).GetOccupiedCoords();
        _test.True(occupied.Count > 1, "环境条件必须覆盖多格占地。");
        int Ac()
        {
            var policy = fixture.Runtime.GetAttackCheckPolicyService();
            var context = policy.BuildSkillDefinitionAttackContext(fixture.State, attacker,
                fixture.Source, fixture.Skills["basic_attack"], "skill_attack_preview", "silvermoon_environment", false);
            var check = policy.BuildAttackCheck(context, 0, 0);
            _test.False(check.Invalid, "正式攻击检定应可读取银月防御修正。");
            return check.TargetArmorClass;
        }
        int baseline = Ac();
        foreach (var coord in occupied)
            fixture.State.GetCell(coord).SetBaseTerrain("forest");
        _test.Eq(Ac() - baseline, 2, "正式链甲绑定在全部占地为森林时提供AC2。");
        var nonAnchor = occupied[1];
        fixture.State.GetCell(nonAnchor).SetBaseTerrain("land");
        _test.Eq(Ac(), baseline, "任一占地离开森林，即失去全占地森林AC2。");
        fixture.State.GetCell(nonAnchor).SetBaseTerrain("forest");
        // At distance four from the anchor, only part of the large footprint is moonlit.
        var center = fixture.Source.GetAnchorCoord() + new Vector2I(4, 0);
        fixture.Runtime.IssueCommand(MoonlightCommand(fixture, center));
        _test.False(BattleLocalIlluminationRules.IsCellMoonlit(fixture.State,
            fixture.Runtime._grid_service, fixture.Source.GetAnchorCoord()), "测试锚点应位于月光外。");
        _test.True(BattleLocalIlluminationRules.IsUnitMoonlit(fixture.State,
            fixture.Runtime._grid_service, fixture.Source), "任一占地被照亮即可满足斗篷条件。");
        _test.Eq(Ac() - baseline, 3, "正式斗篷AC3替代森林AC2，不能相加成5。");
        var cloak = fixture.Source.GetEquipmentView().PopEquippedInstance("cloak");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        foreach (var coord in occupied)
            fixture.State.GetCell(coord).SetBaseTerrain("land");
        int withoutCloakBaseline = Ac();
        foreach (var coord in occupied)
            fixture.State.GetCell(coord).SetBaseTerrain("forest");
        _test.Eq(Ac() - withoutCloakBaseline, 2, "卸下正式斗篷后月光仍在，但只剩链甲森林AC2。");
        fixture.Source.GetEquipmentView().SetEquippedEntry("cloak", cloak.item_id,
            new StringName[] { "cloak" }, cloak);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        _test.Eq(Ac() - baseline, 3, "重新穿戴斗篷恢复仍有效的月光防御。");
        fixture.State.timeline.current_tu = 300;
        _test.Eq(Ac() - baseline, 2, "月光到期后回落为森林AC2。");
    }

    private static BattleCommand MoonlightCommand(SilvermoonSetTestFixture fixture, Vector2I center)
    {
        var entry = fixture.EquipmentSkill("equipment_silvermoon_moonlight");
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = fixture.Source.unit_id,
            skill_id = entry.EntryRef.SkillId, skill_entry_id = entry.EntryRef.SkillEntryId,
            target_coord = center,
        };
        command.AddTargetCoord(center);
        return command;
    }

    private void TestEnhancedVolleyFromNightOrArtificialMoonlight()
    {
        foreach (bool night in new[] { false, true })
        {
            using var fixture = new SilvermoonSetTestFixture();
            var target = SilvermoonSetTestFixture.Enemy();
            fixture.Setup(night, target);
            if (!night)
            {
                var moonlight = fixture.EquipmentSkill("equipment_silvermoon_moonlight");
                var cast = new BattleCommand
                {
                    CommandKind = BattleCommandKind.Skill, unit_id = fixture.Source.unit_id,
                    skill_id = moonlight.EntryRef.SkillId, skill_entry_id = moonlight.EntryRef.SkillEntryId,
                    target_coord = fixture.Source.GetAnchorCoord(),
                };
                cast.AddTargetCoord(cast.target_coord);
                fixture.Runtime.IssueCommand(cast);
                fixture.ResetActivation();
            }
            var skill = fixture.Skills["basic_attack"];
            var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(fixture.Source,
                skill, skill.CombatProfile.EffectDefinitions, target);
            _test.True(options.Count == 1 && options[0].Enhanced, "夜晚或真实人工月光均启用强化档。");
            if (options.Count == 0) continue;
            var command = fixture.Command("basic_attack", target);
            command.equipment_ranged_augment_modifier_id = options[0].ModifierId;
            command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
            int hp = target.GetCurrentHp();
            fixture.Runtime.IssueCommand(command);
            _test.Eq(hp - target.GetCurrentHp(), 92,
                $"强化集火应为原生12+月辉16+齐射64，night={night}。");
        }
    }
}
