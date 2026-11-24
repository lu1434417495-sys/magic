using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_p1_tactical_hud_and_info_regression : LifecycleTestSceneTree
{
    private const string BATTLE_MAP_PANEL_SCENE_PATH = "res://scenes/ui/battle_map_panel.tscn";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            TestQueueFocusAndAllyOverviewProjection();
            TestHitBreakdownProjection();
            TestHoverTargetTacticalDataAndEnemyThreatRange();
            TestCharacterInfoBuilderEnemyResistancesShieldSavesAndWeapon();
            TestGenericBattleSkillAvailabilityResourceErrorCopy();
            await TestBattleMapPanelTacticalHudControlsAndSignals();
            await TestBattleMapPanelGearSetMultiSetMandatoryAndUnifiedHud();
            await TestBattleMapPanelExitTreeSignalTeardown();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle P1 tactical HUD and character info regression"));
        }
    }

    private void TestQueueFocusAndAllyOverviewProjection()
    {
        var allies = new List<BattleUnitState>();
        for (int index = 0; index < 9; index++)
        {
            BattleUnitState ally = BattleTestFixture.BuildUnit(
                $"ally_{index}",
                "player",
                new Vector2I(index % 4, index / 4),
                currentAp: 2,
                currentHp: 45 + index
            );
            ally.display_name = $"友军{index + 1}";
            ally.source_member_id = $"member_{index}";
            ally.attribute_snapshot.SetValue("hp_max", 80);
            ally.attribute_snapshot.SetValue("action_points", 3);
            ally.SetCurrentMovePoints(2);
            allies.Add(ally);
        }
        allies[0].ReplaceShieldStateTyped(25, 40, 60, "arcane", allies[0].unit_id, "shield_skill");
        allies[0].SetPendingCast(
            new BattlePendingCastState
            {
                SourceUnitId = allies[0].unit_id,
                SkillId = "mage_fireball",
                BaseCastingTimeTu = 40,
                RemainingCastProgress = 18,
            }
        );
        allies[1].SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = "poisoned",
                display_label = "中毒",
                stacks = 2,
                duration = 25,
            }
        );
        allies[8].SetCurrentHp(0);

        BattleUnitState enemy = BattleTestFixture.BuildUnit(
            "enemy_0",
            "enemy",
            new Vector2I(5, 2),
            currentAp: 1,
            currentHp: 30
        );
        enemy.display_name = "哥布林";

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p1_hud_projection",
            new Vector2I(8, 5),
            allies,
            new[] { enemy }
        );
        BattleUnitState activeAlly = fixture.Allies[0];
        fixture.State.active_unit_id = activeAlly.unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.timeline.ready_unit_ids.Add(activeAlly.unit_id);
        fixture.State.timeline.ready_unit_ids.Add(fixture.Allies[1].unit_id);

        var projector = new BattleHudUnitProjector();
        IReadOnlyList<BattleHudQueueEntrySnapshot> queue = projector.BuildQueueEntries(
            null,
            fixture.State
        );
        _test.True(queue.Count == 8 && queue[^1].IsOverflow, "时间轴队列应保留前7人并附带溢出项。");
        BattleHudQueueEntrySnapshot firstEntry = queue[0];
        _test.Eq(firstEntry.UnitId, activeAlly.unit_id, "队列项应填充 UnitId。");
        _test.Eq(firstEntry.Coord, activeAlly.GetAnchorCoord(), "队列项应填充 Coord。");
        _test.Eq(firstEntry.ShieldCurrent, 25, "队列项应填充当前护盾值。");
        _test.Eq(firstEntry.ShieldMax, 40, "队列项应填充最大护盾值。");
        _test.Eq(firstEntry.ApCurrent, 2, "队列项应填充当前 AP。");
        _test.Eq(firstEntry.ApMax, 3, "队列项应填充最大 AP。");
        _test.Eq(firstEntry.MoveCurrent, 2, "队列项应填充当前移动点。");
        _test.True(firstEntry.MoveText.StartsWith("移动 ", StringComparison.Ordinal), "队列项 MoveText 应使用“移动”。");
        _test.True(
            firstEntry.ApText.Contains("移动", StringComparison.Ordinal)
                && !firstEntry.ApText.Contains("行动", StringComparison.Ordinal),
            $"队列项文本应统一为“移动”而非“行动”，actual={firstEntry.ApText}"
        );

        BattleHudFocusUnitSnapshot focus = BattleHudUnitProjector.BuildFocusUnitSnapshot(
            null,
            activeAlly,
            fixture.State
        );
        _test.Eq(focus.UnitId, activeAlly.unit_id, "焦点单位快照应填充 UnitId。");
        _test.Eq(focus.Coord, activeAlly.GetAnchorCoord(), "焦点单位快照应填充 Coord。");
        _test.Eq(focus.ShieldCurrent, 25, "焦点单位快照应填充护盾当前值。");
        _test.Eq(focus.ShieldMax, 40, "焦点单位快照应填充护盾上限。");
        _test.Eq(focus.ShieldRemainingTu, 60, "焦点单位快照应填充护盾剩余 TU。");
        _test.True(
            focus.ShieldSummaryText.Contains("25/40", StringComparison.Ordinal)
                && focus.ShieldSummaryText.Contains("60 TU", StringComparison.Ordinal),
            $"焦点护盾摘要应包含数值与剩余时间，actual={focus.ShieldSummaryText}"
        );
        _test.True(focus.HasPendingCast, "读条中的焦点单位应标记 HasPendingCast。");
        _test.Eq(focus.PendingCastRemainingTu, 18, "读条中的焦点单位应暴露剩余读条 TU。");
        _test.True(focus.CanCancelPendingCast, "手动行动单位读条中应允许取消读条。");

        IReadOnlyList<BattleHudAllyOverviewEntrySnapshot> allyOverview =
            BattleHudUnitProjector.BuildAllyOverviewEntries(null, fixture.State);
        _test.Eq(allyOverview.Count, 9, "友方全员总览必须覆盖全部9名友军，不受7人上限截断。");
        _test.True(allyOverview[0].IsActive && allyOverview[0].ShieldCurrent == 25, "总览首名友军应包含激活状态与护盾。");
        _test.True(
            allyOverview[1].StatusSummary.Contains("中毒", StringComparison.Ordinal),
            $"总览应包含紧凑状态摘要，actual={allyOverview[1].StatusSummary}"
        );
        _test.False(allyOverview[8].IsAlive, "总览应保留倒下友军并标记存活状态。");
        _test.Eq(allyOverview[8].StatusSummary, "倒下", "倒下友军状态摘要应显示“倒下”。");
    }

    private void TestHitBreakdownProjection()
    {
        BattleUnitState attacker = BattleTestFixture.BuildUnit("hit_attacker", "player", new Vector2I(1, 1));
        attacker.attribute_snapshot.SetValue("base_attack_bonus", 4);
        attacker.attribute_snapshot.SetValue("attack_bonus", 2);
        BattleUnitState target = BattleTestFixture.BuildUnit("hit_target", "enemy", new Vector2I(2, 1));
        target.attribute_snapshot.SetValue("armor_class", 14);
        target.SetFacing(BattleFacing.East);
        attacker.SetFacing(BattleFacing.East);

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p1_hit_breakdown",
            new Vector2I(4, 3),
            new[] { attacker },
            new[] { target }
        );
        fixture.State.GetCell(new Vector2I(1, 1)).SetBaseHeight(2);
        fixture.State.GetCell(new Vector2I(2, 1)).SetBaseHeight(1);
        fixture.State.RebuildCellColumns();

        using var scope = new NativeLeaseScope("p1-hit-breakdown-skill", LifetimeDomain.Request);
        SkillDef rawSkill = scope.Own(
            new SkillDef { skill_id = "test_strike", display_name = "测试斩击" },
            "p1-hit-breakdown-skill-def"
        );
        SkillDefinition skillDef = SkillDefinition.FromDiagnosticFixture(rawSkill);

        using var hitResolver = new BattleHitResolver();
        AttackPreviewData preview = hitResolver.BuildSkillDefinitionAttackPreview(
            fixture.State,
            fixture.Allies[0],
            fixture.Enemies[0],
            skillDef,
            force_hit_no_crit: false
        );
        _test.True(
            BattleHitResolver.TryGetHitBreakdown(preview, out BattleHitBreakdownInfo breakdown),
            "BuildSkillDefinitionAttackPreview 应附带结构化命中拆解。"
        );
        _test.Eq(breakdown.AttackBonus, 6, "命中拆解应汇总攻击加值 (+6)。");
        _test.Eq(breakdown.HeightDelta, 1, "命中拆解应反映实际高差 (+1)。");
        _test.True(breakdown.TargetArmorClass > 0, "命中拆解应包含目标有效 AC。");

        string breakdownText = BattleHudSkillPreviewProjector.BuildHitBreakdownText(preview);
        _test.True(
            breakdownText.Contains("命中拆解：", StringComparison.Ordinal)
                && breakdownText.Contains("攻击 +6 vs AC", StringComparison.Ordinal)
                && breakdownText.Contains("高差 +1", StringComparison.Ordinal)
                && breakdownText.Contains("光照", StringComparison.Ordinal)
                && breakdownText.Contains("需骰", StringComparison.Ordinal),
            $"命中拆解文案应完整清晰，actual={breakdownText}"
        );

        AttackPreviewData forceHitPreview = hitResolver.BuildForceHitNoCritAttackPreview();
        _test.Eq(
            BattleHudSkillPreviewProjector.BuildHitBreakdownText(forceHitPreview),
            "命中拆解：必定命中（禁暴击）",
            "必定命中攻击的拆解文案应准确。"
        );
    }

    private void TestHoverTargetTacticalDataAndEnemyThreatRange()
    {
        BattleUnitState ally = BattleTestFixture.BuildUnit("hover_ally", "player", new Vector2I(0, 2));
        BattleUnitState enemy = BattleTestFixture.BuildUnit("hover_enemy", "enemy", new Vector2I(3, 2));
        enemy.display_name = "炎魔卫士";
        enemy.source_member_id = "";
        enemy.attribute_snapshot.SetValue("armor_class", 16);
        enemy.attribute_snapshot.SetValue("base_attack_bonus", 5);
        enemy.attribute_snapshot.SetValue("attack_bonus", 1);
        enemy.attribute_snapshot.SetValue("strength", 16);
        enemy.attribute_snapshot.SetValue("agility", 12);
        enemy.attribute_snapshot.SetValue("constitution", 14);
        enemy.attribute_snapshot.SetValue("perception", 10);
        enemy.attribute_snapshot.SetValue("intelligence", 8);
        enemy.attribute_snapshot.SetValue("willpower", 12);
        enemy.AddSaveBonusByAbilityTyped("willpower", 2);
        enemy.ReplaceShieldStateTyped(18, 30, 45, "fire_ward", enemy.unit_id, "fire_ward");
        enemy.SetDamageResistanceTyped("fire", "immune");
        enemy.SetDamageResistanceTyped("physical_slash", "half");
        enemy.SetDamageResistanceTyped("freeze", "double");
        enemy.AddSaveImmunityTagTyped("fear");
        enemy.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "test_halberd",
                weapon_range_type = "melee",
                weapon_family = "polearm",
                weapon_current_grip = "two_handed",
                weapon_uses_two_hands = true,
                weapon_attack_range = 2,
                weapon_two_handed_dice = new WeaponDice
                {
                    dice_count = 1,
                    dice_sides = 10,
                    flat_bonus = 3,
                },
                weapon_physical_damage_tag = "physical_slash",
            }
        );

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "p1_hover_tactical",
            new Vector2I(7, 5),
            new[] { ally },
            new[] { enemy }
        );
        BattleUnitState liveEnemy = fixture.Enemies[0];
        int nonceBefore = fixture.State.attack_roll_nonce;
        Vector2I enemyAnchorBefore = liveEnemy.GetAnchorCoord();

        BattleHoverTargetUnitSnapshot hoverTarget =
            BattleHudUnitProjector.BuildHoverTargetUnitSnapshot(null, liveEnemy, fixture.State);

        _test.Eq(fixture.State.attack_roll_nonce, nonceBefore, "威胁范围计算不得消耗 RNG nonce。");
        _test.Eq(liveEnemy.GetAnchorCoord(), enemyAnchorBefore, "威胁范围计算不得修改单位坐标。");
        _test.Eq(hoverTarget.ShieldCurrent, 18, "悬停目标应投影当前护盾。");
        _test.Eq(hoverTarget.ShieldMax, 30, "悬停目标应投影护盾上限。");
        _test.Eq(hoverTarget.ShieldRemainingTu, 45, "悬停目标应投影护盾剩余 TU。");
        _test.Eq(hoverTarget.ArmorClass, 16, "悬停目标应投影 AC。");
        _test.True(
            hoverTarget.CombatStatsText.Contains("AC 16", StringComparison.Ordinal)
                && hoverTarget.CombatStatsText.Contains("命中 +6", StringComparison.Ordinal)
                && hoverTarget.CombatStatsText.Contains("射程2格", StringComparison.Ordinal)
                && hoverTarget.CombatStatsText.Contains("1d10+3 挥砍", StringComparison.Ordinal)
                && hoverTarget.CombatStatsText.Contains("豁免", StringComparison.Ordinal),
            $"悬停战斗摘要应包含 AC/命中/武器/豁免，actual={hoverTarget.CombatStatsText}"
        );
        _test.True(
            hoverTarget.ResistancesText.Contains("免疫：火焰", StringComparison.Ordinal)
                && hoverTarget.ResistancesText.Contains("抗性：挥砍", StringComparison.Ordinal)
                && hoverTarget.ResistancesText.Contains("弱点：寒冷", StringComparison.Ordinal)
                && hoverTarget.ResistancesText.Contains("豁免免疫：恐惧", StringComparison.Ordinal),
            $"悬停抗性摘要应读取真实抗性与免疫，actual={hoverTarget.ResistancesText}"
        );
        _test.True(
            hoverTarget.ThreatRangeCoords != null
                && hoverTarget.ThreatRangeCoords.Count > 0
                && hoverTarget.ThreatRangeCoords.Contains(new Vector2I(0, 2)),
            "敌方移动2+射程2应覆盖距离3的友军格(0,2)。"
        );
    }

    private void TestCharacterInfoBuilderEnemyResistancesShieldSavesAndWeapon()
    {
        BattleUnitState enemy = BattleTestFixture.BuildUnit("info_enemy", "enemy", new Vector2I(2, 2));
        enemy.display_name = "寒霜魔像";
        enemy.source_member_id = "";
        enemy.attribute_snapshot.SetValue("hp_max", 120);
        enemy.attribute_snapshot.SetValue("armor_class", 18);
        enemy.attribute_snapshot.SetValue("base_attack_bonus", 5);
        enemy.attribute_snapshot.SetValue("strength", 18);
        enemy.attribute_snapshot.SetValue("agility", 10);
        enemy.attribute_snapshot.SetValue("constitution", 16);
        enemy.attribute_snapshot.SetValue("perception", 10);
        enemy.attribute_snapshot.SetValue("intelligence", 6);
        enemy.attribute_snapshot.SetValue("willpower", 12);
        enemy.ReplaceShieldStateTyped(35, 50, 70, "frost_armor", enemy.unit_id, "frost_armor");
        enemy.SetDamageResistanceTyped("freeze", "immune");
        enemy.SetDamageResistanceTyped("physical_pierce", "half");
        enemy.SetDamageResistanceTyped("fire", "double");
        enemy.AddSaveImmunityTagTyped("poison");
        enemy.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "natural",
                weapon_range_type = "melee",
                weapon_current_grip = "one_handed",
                weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice
                {
                    dice_count = 2,
                    dice_sides = 6,
                    flat_bonus = 4,
                },
                weapon_physical_damage_tag = "physical_blunt",
            }
        );

        var builder = new GameRuntimeCharacterInfoBuilder();
        try
        {
            IReadOnlyList<GameRuntimeCharacterInfoSection> sections =
                builder.BuildBattleCharacterInfoSections(enemy, "敌方单位", "敌方");

            GameRuntimeCharacterInfoSection overview = sections.Single(s => s.Title == "基础概览");
            _test.True(
                overview.Entries.Any(e => e.Label == "护盾" && e.Value.Contains("35 / 50") && e.Value.Contains("70 TU")),
                "人物信息基础概览应显示护盾当前/上限/剩余 TU。"
            );
            _test.True(
                overview.Entries.Any(e => e.Label == "移动"),
                "人物信息基础概览应使用“移动”而非“行动”。"
            );

            GameRuntimeCharacterInfoSection combat = sections.Single(s => s.Title == "战斗属性");
            _test.True(combat.Entries.Any(e => e.Label == "AC" && e.Value == "18"), "人物信息战斗属性应包含 AC。");
            _test.True(
                combat.Entries.Any(e => e.Label == "武器" && e.Value.Contains("射程1格") && e.Value.Contains("2d6+4 钝击")),
                "人物信息战斗属性应包含武器射程与伤害骰。"
            );

            GameRuntimeCharacterInfoSection saves = sections.Single(s => s.Title == "豁免加值");
            _test.Eq(saves.Entries.Count, 6, "人物信息应展示完整六项豁免加值。");

            GameRuntimeCharacterInfoSection resistances = sections.Single(s => s.Title == "抗性与免疫");
            _test.True(
                resistances.Entries.Any(e => e.Label == "伤害免疫" && e.Value.Contains("寒冷")),
                "source_member_id 为空的敌方单位必须显示伤害免疫。"
            );
            _test.True(
                resistances.Entries.Any(e => e.Label == "伤害抗性" && e.Value.Contains("穿刺")),
                "source_member_id 为空的敌方单位必须显示伤害抗性。"
            );
            _test.True(
                resistances.Entries.Any(e => e.Label == "伤害弱点" && e.Value.Contains("火焰")),
                "source_member_id 为空的敌方单位必须显示伤害弱点。"
            );
            _test.True(
                resistances.Entries.Any(e => e.Label == "豁免免疫" && e.Value.Contains("毒素")),
                "source_member_id 为空的敌方单位必须显示豁免免疫。"
            );
        }
        finally
        {
            builder.Dispose();
        }
    }

    private async Task TestBattleMapPanelTacticalHudControlsAndSignals()
    {
        var panel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BATTLE_MAP_PANEL_SCENE_PATH)
            .Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        try
        {
            var allyEntries = Enumerable.Range(0, 9).Select(index =>
                new BattleHudAllyOverviewEntrySnapshot(
                    UnitId: $"panel_ally_{index}",
                    Name: $"队员{index + 1}",
                    Glyph: $"{index + 1}",
                    PortraitKey: $"ally_{index}",
                    Coord: new Vector2I(index % 4, index / 4),
                    HpCurrent: 40 + index,
                    HpMax: 60,
                    ShieldCurrent: index == 0 ? 25 : 0,
                    ShieldMax: index == 0 ? 40 : 0,
                    ApCurrent: 2,
                    ApMax: 3,
                    MoveCurrent: 3,
                    MoveMax: 5,
                    IsAlive: index < 8,
                    IsActive: index == 0,
                    IsReady: index <= 1,
                    StatusSummary: index == 0 ? "强击" : index == 8 ? "倒下" : "",
                    PrimaryColor: Colors.CornflowerBlue,
                    EdgeColor: Colors.Gold
                )
            ).ToArray();

            var queueEntries = new[]
            {
                new BattleHudQueueEntrySnapshot
                {
                    SlotIndex = 1,
                    UnitId = "panel_ally_0",
                    Coord = new Vector2I(0, 0),
                    Name = "队员1",
                    Glyph = "1",
                    HpRatio = 0.66f,
                    HpText = "HP 40/60",
                    ShieldCurrent = 25,
                    ShieldMax = 40,
                    ApCurrent = 2,
                    ApMax = 3,
                    MoveCurrent = 3,
                    MoveMax = 5,
                    ApText = "AP 2/3 · 移动 3/5",
                    MoveText = "移动 3/5",
                    IsActive = true,
                    IsReady = true,
                    IsEnemy = false,
                },
            };

            var focusUnit = new BattleHudFocusUnitSnapshot(
                "队员1",
                "我方 · 手动 · 体型 2",
                new BattleHudResourceInfoSnapshot(
                    new(40, 60, 0.66f, "HP", true),
                    new(20, 40, 0.5f, "MP", true),
                    new(30, 50, 0.6f, "体力", true),
                    new(0, 1, 0.0f, "斗气", false),
                    new(2, 3, 0.66f, "AP", true),
                    new(3, 5, 0.6f, "移动", true)
                ),
                "1",
                "ally_0",
                Colors.CornflowerBlue,
                Colors.DarkSlateBlue,
                Colors.Gold,
                40,
                60,
                20,
                40,
                30,
                50,
                0,
                1,
                2,
                3,
                3,
                5,
                new BattleHudReactionBudgetSnapshot(true, 1, 2, 80),
                StatusEffects: Array.Empty<BattleHudStatusEffectSnapshot>(),
                ShieldCurrent: 25,
                ShieldMax: 40,
                ShieldRemainingTu: 60,
                ShieldSummaryText: "护盾 25/40（剩 60 TU）",
                UnitId: "panel_ally_0",
                Coord: new Vector2I(0, 0)
            );

            var gearSets = new[]
            {
                new BattleHudGearSetSummarySnapshot(
                    "dawn_guard",
                    "黎明守卫",
                    2,
                    4,
                    new[]
                    {
                        new BattleHudGearSetThresholdSnapshot("dawn_2", "晨光壁垒", 2, true),
                        new BattleHudGearSetThresholdSnapshot("dawn_4", "破晓反击", 4, false),
                    },
                    new[]
                    {
                        new BattleHudGearSetGrantedActionSnapshot(
                            "dawn_aegis",
                            "dawn_aegis_skill",
                            "晨光护盾",
                            "per_battle",
                            1,
                            true,
                            1,
                            ""
                        ),
                    }
                ),
            };

            var snapshot = new BattleHudSnapshot(
                headerTitle: "测试战场",
                headerSubtitle: "阶段 Unit Acting  |  友军 9  |  敌军 2  |  当前 队员1",
                roundBadge: new BattleHudRoundBadgeSnapshot("TU 20", "READY 2"),
                modeText: "手动",
                queueEntries: queueEntries,
                focusUnit: focusUnit,
                skillTitle: "技能矩阵",
                selectedSkillVariantName: "",
                skillSubtitle: "",
                skillSlots: Array.Empty<BattleHudSkillSlotSnapshot>(),
                tileText: "",
                selectedSkillHitPreviewText: "",
                hitPreviewPayload: BattlePresentationPayload.Empty,
                selectedSkillHitBadgeText: "",
                selectedSkillHitStageRates: Array.Empty<int>(),
                selectedSkillDamagePreviewText: "",
                selectedSkillDamageMin: 0,
                selectedSkillDamageMax: 0,
                saveBranchPreviewPayload: BattlePresentationPayload.Empty,
                selectedSkillSaveBranchPreviewText: "",
                selectedSkillFatePreviewText: "",
                selectedSkillFateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
                selectedSkillPreviewTooltipText: "",
                selectedSkillTargetSelectionMode: "single_unit",
                selectedSkillTargetMinCount: 1,
                selectedSkillTargetMaxCount: 1,
                selectedSkillTargetCount: 0,
                selectedSkillConfirmReady: false,
                selectedSkillAutoCastReady: false,
                commandDock: BattleHudCommandDockSnapshot.Empty,
                hintText: "点选技能或移动；Enter 结束行动",
                recentBattleLogLines: Array.Empty<string>(),
                equipmentPanel: new BattleHudEquipmentPanelSnapshot(
                    "", "", "", "", 0, false, "", null, null, ""
                ),
                barrierSummaryText: "虹光法球：当前 橙色层 · 剩余 90 TU",
                gearSetSummaries: gearSets
            )
            {
                AllyOverviewEntries = allyEntries,
            };

            panel._apply_snapshot(snapshot);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            var apPrefix = panel.ap_dot_container.GetParent().GetNode<Label>("ApPrefixLabel");
            _test.Eq(apPrefix.Text, "AP", "原 ApDotRow 前缀应更正为 AP。");
            _test.True(panel.ap_value_label.Visible, "AP 数值标签在 <=8 时也必须常驻可见。");
            _test.Eq(panel.ap_value_label.Text, "AP 2/3", "AP 行应显示真实 AP 数值。");
            _test.Eq(panel.ap_dot_container.GetChildCount(), 3, "AP 行应按 AP 上限渲染 pips。");

            _test.True(panel.move_dot_row != null && panel.move_dot_row.Visible, "角色卡应新增独立的移动点行。");
            _test.True(panel.move_value_label.Visible, "移动点数值标签应常驻可见。");
            _test.Eq(panel.move_value_label.Text, "移动 3/5", "移动点行应显示真实移动点数值。");
            _test.Eq(panel.move_dot_container.GetChildCount(), 5, "移动点行应按移动点上限渲染 pips。");

            _test.True(panel.hp_shield_overlay != null && panel.hp_shield_overlay.Visible, "有护盾时 HP 条应显示护盾叠加段。");
            _test.True(
                panel.hp_value_label.Text.Contains("+护盾25", StringComparison.Ordinal),
                $"HP 文本应包含护盾量，actual={panel.hp_value_label.Text}"
            );
            _test.True(
                panel.hp_bar.TooltipText.Contains("60 TU", StringComparison.Ordinal),
                $"HP 条 tooltip 应显示护盾剩余时间，actual={panel.hp_bar.TooltipText}"
            );

            _test.True(panel.reaction_budget_badge != null && panel.reaction_budget_badge.Visible, "有效反应预算应显示反应徽章。");
            _test.Eq(panel.reaction_budget_label.Text, "反应 1/2", "反应徽章应显示当前/上限次数。");
            _test.True(
                panel.reaction_budget_badge.TooltipText.Contains("TU 80", StringComparison.Ordinal),
                "反应徽章 tooltip 应显示下次充能 TU。"
            );

            _test.True(panel.gear_set_summary_badge != null && panel.gear_set_summary_badge.Visible, "套装摘要徽章应可见。");
            _test.True(
                panel.gear_set_summary_badge.TooltipText.Contains("晨光壁垒", StringComparison.Ordinal)
                    && panel.gear_set_summary_badge.TooltipText.Contains("晨光护盾", StringComparison.Ordinal),
                "套装摘要 tooltip 应包含阈值与赐予动作。"
            );

            _test.True(panel.header_subtitle_label != null && panel.header_subtitle_label.Visible, "HeaderSubtitle 应可见。");
            _test.True(panel.barrier_status_label.Visible, "非空 BarrierSummaryText 应使 barrier_status_label 可见。");

            _test.True(panel.ally_overview_strip != null && panel.ally_overview_strip.Visible, "友方全员总览条应可见。");
            _test.Eq(panel.ally_overview_list.GetChildCount(), 9, "友方全员总览条应渲染全部9名友军。");

            StringName focusedUnitId = "";
            Vector2I focusedCoord = new(-1, -1);
            StringName inspectedUnitId = "";
            Vector2I inspectedCoord = new(-1, -1);
            panel.battle_unit_focus_requested += (uid, coord) =>
            {
                focusedUnitId = uid;
                focusedCoord = coord;
            };
            panel.battle_unit_inspect_requested += (uid, coord) =>
            {
                inspectedUnitId = uid;
                inspectedCoord = coord;
            };

            var timelineButton = panel.timeline_row.FindChildren("TimelineEntryButton_1", "Button", true, false)
                .OfType<Button>()
                .FirstOrDefault();
            _test.True(timelineButton != null, "时间轴队列应渲染可点击按钮。");
            timelineButton?.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(focusedUnitId, new StringName("panel_ally_0"), "点击时间轴徽章应发出 battle_unit_focus_requested。");
            _test.Eq(focusedCoord, new Vector2I(0, 0), "点击时间轴徽章应携带单位坐标。");

            focusedUnitId = "";
            Control secondAllyCard = panel.ally_overview_list.GetChild<Control>(1);
            using var leftClick = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Pressed = true,
            };
            secondAllyCard.EmitSignal(Control.SignalName.GuiInput, leftClick);
            _test.Eq(focusedUnitId, new StringName("panel_ally_1"), "左键友方总览项应发出聚焦信号。");
            _test.Eq(focusedCoord, new Vector2I(1, 0), "左键友方总览项应携带目标坐标。");

            using var rightClick = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Right,
                Pressed = true,
            };
            secondAllyCard.EmitSignal(Control.SignalName.GuiInput, rightClick);
            _test.Eq(inspectedUnitId, new StringName("panel_ally_1"), "右键友方总览项应发出查看人物信息信号。");
            _test.Eq(inspectedCoord, new Vector2I(1, 0), "右键友方总览项应携带目标坐标。");
        }
        finally
        {
            panel.QueueFree();
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
    }

    private void TestGenericBattleSkillAvailabilityResourceErrorCopy()
    {
        var customEntry = new BattleAvailableSkillEntry
        {
            BattleResourceAction = new BattleEquipmentResourceActionView
            {
                Profile = new EquipmentBattleResourceProfileDefinition
                {
                    ProfileId = "test_star_energy_profile",
                    DisplayName = "星能",
                    PoolId = "star_energy",
                    Capacity = 5,
                },
            },
        };

        string customInsufficient = BattleSkillAvailabilityService.GetSkillEntryDisabledMessage(
            "equipment_resource_insufficient",
            customEntry
        );
        _test.Eq(
            customInsufficient,
            "星能不足。",
            "自定义战斗资源不足文案应读取 Profile.DisplayName 而非硬编码压力。"
        );
        _test.False(
            customInsufficient.Contains("压力", StringComparison.Ordinal),
            $"自定义战斗资源不足文案不得硬编码“压力”，actual={customInsufficient}"
        );

        string customFull = BattleSkillAvailabilityService.GetSkillEntryDisabledMessage(
            "equipment_resource_full",
            customEntry
        );
        _test.Eq(customFull, "星能已满。", "自定义战斗资源已满文案应读取 Profile.DisplayName。");

        string fallbackInsufficient = BattleSkillAvailabilityService.GetSkillEntryDisabledMessage(
            "equipment_resource_insufficient",
            null
        );
        _test.Eq(
            fallbackInsufficient,
            "战斗资源不足。",
            "entry 为 null 时资源不足文案应回退为泛化“战斗资源不足。”而非“压力不足。”。"
        );
        _test.False(
            fallbackInsufficient.Contains("压力", StringComparison.Ordinal),
            $"entry 为 null 时资源不足文案不得硬编码“压力”，actual={fallbackInsufficient}"
        );
    }

    private async Task TestBattleMapPanelGearSetMultiSetMandatoryAndUnifiedHud()
    {
        var panel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BATTLE_MAP_PANEL_SCENE_PATH)
            .Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        try
        {
            var focusUnit = new BattleHudFocusUnitSnapshot(
                "星辰游侠",
                "我方 · 手动 · 体型 2",
                new BattleHudResourceInfoSnapshot(
                    new(60, 80, 0.75f, "HP", true),
                    new(30, 40, 0.75f, "MP", true),
                    new(40, 50, 0.8f, "体力", true),
                    new(0, 1, 0.0f, "斗气", false),
                    new(2, 3, 0.66f, "AP", true),
                    new(3, 4, 0.75f, "移动", true)
                ),
                "星",
                "ally_0",
                Colors.CornflowerBlue,
                Colors.DarkSlateBlue,
                Colors.Gold,
                60,
                80,
                30,
                40,
                40,
                50,
                0,
                1,
                2,
                3,
                3,
                4,
                BattleHudReactionBudgetSnapshot.Hidden,
                StatusEffects: Array.Empty<BattleHudStatusEffectSnapshot>(),
                UnitId: "panel_ally_0",
                Coord: new Vector2I(1, 1)
            );

            var multiGearSets = new[]
            {
                new BattleHudGearSetSummarySnapshot(
                    "dawn_guard",
                    "黎明守卫",
                    2,
                    4,
                    new[]
                    {
                        new BattleHudGearSetThresholdSnapshot(
                            "dawn_2",
                            "晨光壁垒",
                            2,
                            true,
                            MandatoryMemberDisplayNames: new[] { "晨光盾" },
                            MissingMandatoryMemberDisplayNames: Array.Empty<string>()
                        ),
                        new BattleHudGearSetThresholdSnapshot(
                            "dawn_4",
                            "破晓反击",
                            4,
                            false,
                            MandatoryMemberDisplayNames: new[] { "晨光盾", "破晓大剑" },
                            MissingMandatoryMemberDisplayNames: new[] { "破晓大剑" }
                        ),
                    },
                    new[]
                    {
                        new BattleHudGearSetGrantedActionSnapshot(
                            "dawn_aegis",
                            "dawn_aegis_skill",
                            "晨光护盾",
                            "per_battle",
                            2,
                            false,
                            1,
                            GearSetGrantedActionProjection.CooldownActiveReason.ToString()
                        ),
                        new BattleHudGearSetGrantedActionSnapshot(
                            "dawn_strike",
                            "dawn_strike_skill",
                            "破晓裁决",
                            "per_battle",
                            1,
                            false,
                            0,
                            GearSetGrantedActionProjection.UsageExhaustedReason.ToString()
                        ),
                    }
                ),
                new BattleHudGearSetSummarySnapshot(
                    "astral_weave",
                    "星辉织袍",
                    2,
                    3,
                    new[]
                    {
                        new BattleHudGearSetThresholdSnapshot("astral_2", "星辉共鸣", 2, true),
                    },
                    new[]
                    {
                        new BattleHudGearSetGrantedActionSnapshot(
                            "astral_pulse",
                            "astral_pulse_skill",
                            "星辉脉冲",
                            "per_battle",
                            1,
                            true,
                            1,
                            ""
                        ),
                    }
                ),
            };

            var statusChips = new[]
            {
                new BattleHudGearSetStatusChipSnapshot(
                    "astral_weave",
                    "battle_resource",
                    "星能 3/5",
                    "星能 3/5",
                    "星能 3/5"
                ),
            };

            var meleeStatus = new BattleHudEquipmentMeleeStatusSnapshot(
                Visible: true,
                AvailableCharges: 2,
                PendingCharges: 1,
                PreparedMoveBonus: 0,
                ActiveMoveBonus: 1,
                SummaryText: "星能充能 2 可用 · 1 待成熟"
            );

            var castModifiers = new BattleHudGearSetCastModifiersSnapshot(
                SpellOption: new BattleEquipmentSpellOptionSnapshot(
                    "astral_spell_mod",
                    1,
                    6,
                    2,
                    Available: true,
                    Selected: true
                )
                {
                    DisplayName = "星辉增幅",
                    DamageTagLabel = "奥术伤害",
                },
                MeleeSelection: new BattleEquipmentMeleeSelectionSnapshot(
                    "star_pool",
                    2,
                    1,
                    DischargeSelected: true,
                    BurstModifierId: "",
                    BurstRemaining: 0,
                    BurstSegments: 0
                )
                {
                    ChargeStatusText = "星能充能 2 可用 · 1 待成熟",
                    DischargeButtonText = "[已选] 本次攻击星能释放",
                },
                RangedAugment: BattleEquipmentRangedAugmentSelectionSnapshot.Empty,
                HuntCapture: BattleHuntCaptureSelectionSnapshot.Empty,
                Insight: BattleEquipmentInsightSelection.Empty
            );

            var bonusStep = new BattleHudBonusStepSnapshot(
                Visible: true,
                Choosing: false,
                Enabled: true,
                ActorId: "panel_ally_0",
                Choices: new[]
                {
                    new BattleHudBonusStepChoice(new Vector2I(2, 1), "向东移步", true),
                },
                ActionLabel: "星步追击",
                SkipLabel: "跳过星步"
            );

            var predeterminedRolls = new[]
            {
                new BattlePredeterminedRollOption(
                    "star_roll_1",
                    "星象预言",
                    18,
                    IsAvailable: true,
                    UnavailableReason: "",
                    AllowEnemySave: false
                )
                {
                    Range = 6,
                    DurationTu = 40,
                    RemainingUses = 1,
                },
            };

            BattleHudGearSetTacticalActionsSnapshot tacticalActions =
                BattleHudGearSetProjector.BuildTacticalActions(
                    bonusStep,
                    BattlePreparedMovementView.Empty,
                    predeterminedRolls
                );

            var gearSetHud = new BattleHudGearSetHudSnapshot(
                FocusUnitGearSets: multiGearSets,
                ActiveUnitStatusChips: statusChips,
                ActiveUnitMeleeStatus: meleeStatus,
                CastModifiers: castModifiers,
                TacticalActions: tacticalActions,
                HasSelectionProjection: true
            );

            var snapshot = new BattleHudSnapshot(
                headerTitle: "套装统一快照测试",
                headerSubtitle: "",
                roundBadge: new BattleHudRoundBadgeSnapshot("TU 30", "READY 1"),
                modeText: "手动",
                queueEntries: Array.Empty<BattleHudQueueEntrySnapshot>(),
                focusUnit: focusUnit,
                skillTitle: "技能矩阵",
                selectedSkillVariantName: "",
                skillSubtitle: "",
                skillSlots: Array.Empty<BattleHudSkillSlotSnapshot>(),
                tileText: "",
                selectedSkillHitPreviewText: "",
                hitPreviewPayload: BattlePresentationPayload.Empty,
                selectedSkillHitBadgeText: "",
                selectedSkillHitStageRates: Array.Empty<int>(),
                selectedSkillDamagePreviewText: "",
                selectedSkillDamageMin: 0,
                selectedSkillDamageMax: 0,
                saveBranchPreviewPayload: BattlePresentationPayload.Empty,
                selectedSkillSaveBranchPreviewText: "",
                selectedSkillFatePreviewText: "",
                selectedSkillFateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
                selectedSkillPreviewTooltipText: "",
                selectedSkillTargetSelectionMode: "single_unit",
                selectedSkillTargetMinCount: 1,
                selectedSkillTargetMaxCount: 1,
                selectedSkillTargetCount: 0,
                selectedSkillConfirmReady: false,
                selectedSkillAutoCastReady: false,
                commandDock: new BattleHudCommandDockSnapshot(
                    ResolveEnabled: true,
                    ClearSkillEnabled: false,
                    PrevVariantEnabled: false,
                    NextVariantEnabled: false,
                    BonusStep: bonusStep
                ),
                hintText: "",
                recentBattleLogLines: Array.Empty<string>(),
                equipmentPanel: new BattleHudEquipmentPanelSnapshot(
                    "", "", "", "", 0, false, "", null, null, ""
                )
            )
            {
                GearSetHud = gearSetHud,
            };

            // Apply snapshot without any _runtime_proxy attached.
            panel._apply_snapshot(snapshot);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            // 1. Multi-set mixed wearing badge & tooltip blocks.
            _test.True(
                panel.gear_set_summary_badge != null && panel.gear_set_summary_badge.Visible,
                "混穿多套装备时套装摘要徽章应可见。"
            );
            _test.True(
                panel.gear_set_summary_label.Text.Contains("+1", StringComparison.Ordinal)
                    && panel.gear_set_summary_label.Text.Contains("黎明守卫 2/4 +1", StringComparison.Ordinal),
                $"混穿2套装备时徽章应显示 +{multiGearSets.Length - 1}，actual={panel.gear_set_summary_label.Text}"
            );
            string tooltip = panel.gear_set_summary_badge.TooltipText;
            _test.True(
                tooltip.Contains("黎明守卫（2/4件）", StringComparison.Ordinal)
                    && tooltip.Contains("星辉织袍（2/3件）", StringComparison.Ordinal)
                    && tooltip.Contains("\n\n", StringComparison.Ordinal),
                $"混穿套装 tooltip 应分块展示两套装备，actual={tooltip}"
            );

            // 2. Mandatory pieces (met & unmet) in Battle HUD tooltip.
            _test.True(
                tooltip.Contains("含必需件：晨光盾", StringComparison.Ordinal),
                $"满足必需件的阈值应显示「含必需件：...」，actual={tooltip}"
            );
            _test.True(
                tooltip.Contains("缺少必需件：破晓大剑", StringComparison.Ordinal),
                $"缺少必需件的阈值应显示「缺少必需件：...」，actual={tooltip}"
            );

            // 3. Localized DisabledReason with zero raw English equipment_skill_* leak.
            _test.True(
                tooltip.Contains("[冷却中]", StringComparison.Ordinal)
                    && tooltip.Contains("[次数已用完]", StringComparison.Ordinal),
                $"套装技能禁用原因应本地化为「冷却中」与「次数已用完」，actual={tooltip}"
            );
            _test.False(
                tooltip.Contains("equipment_skill_", StringComparison.Ordinal),
                $"套装 tooltip 不得泄漏原始英文 equipment_skill_* ID，actual={tooltip}"
            );

            // 4. Unified GearSetHud consumed cleanly without _runtime_proxy.
            _test.Eq(
                snapshot.GearSetHud.ActiveUnitStatusChips.Count,
                1,
                "GearSetHud 应承载 ActiveUnitStatusChips。"
            );
            CheckButton spellToggle = panel.GetNodeOrNull<CheckButton>("%EquipmentSpellOptionToggle");
            _test.True(
                spellToggle != null
                    && spellToggle.Visible
                    && spellToggle.Text.Contains("星辉增幅", StringComparison.Ordinal),
                $"无 _runtime_proxy 时也应从 GearSetHud.CastModifiers 渲染法术强化，actual={spellToggle?.Text}"
            );
            Control meleeRow = panel.GetNodeOrNull<Control>("%EquipmentMeleeOptionRow");
            Label meleeStatusLabel = panel.GetNodeOrNull<Label>("%EquipmentMeleeStatusLabel");
            _test.True(
                meleeRow != null
                    && meleeRow.Visible
                    && meleeStatusLabel != null
                    && meleeStatusLabel.Text.Contains("星能充能 2 可用", StringComparison.Ordinal),
                $"无 _runtime_proxy 时也应从 GearSetHud 渲染近战充能状态，actual={meleeStatusLabel?.Text}"
            );
            Button predeterminedRollButton = panel
                .FindChildren("PredeterminedRollButton", "Button", true, false)
                .OfType<Button>()
                .FirstOrDefault();
            _test.True(
                predeterminedRollButton != null
                    && predeterminedRollButton.Visible
                    && predeterminedRollButton.Text.Contains("星象预言 · 0 AP", StringComparison.Ordinal)
                    && predeterminedRollButton.TooltipText.Contains("自然骰 18", StringComparison.Ordinal),
                $"无 _runtime_proxy 时也应从 GearSetHud.TacticalActions 渲染预置检定按钮，actual={predeterminedRollButton?.Text}"
            );
            MenuButton bonusStepButton = panel
                .FindChildren("BonusStepButton", "MenuButton", true, false)
                .OfType<MenuButton>()
                .FirstOrDefault();
            _test.True(
                bonusStepButton != null
                    && bonusStepButton.Visible
                    && bonusStepButton.Text.Contains("星步追击", StringComparison.Ordinal),
                $"无 _runtime_proxy 时也应从 GearSetHud.TacticalActions 渲染追加位移按钮，actual={bonusStepButton?.Text}"
            );
        }
        finally
        {
            panel.QueueFree();
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task TestBattleMapPanelExitTreeSignalTeardown()
    {
        var panel = EngineAssetAccess
            .ResolveCodeAssetBorrowed<PackedScene>(BATTLE_MAP_PANEL_SCENE_PATH)
            .Instantiate<BattleMapPanel>();
        Root.AddChild(panel);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        int resolveCount = 0;
        int clearSkillCount = 0;
        int facingCount = 0;
        int inspectCount = 0;
        try
        {
            panel.battle_resolve_pressed += () => resolveCount++;
            panel.battle_clear_skill_pressed += () => clearSkillCount++;
            panel.battle_facing_direction_selected += _ => facingCount++;
            panel.battle_unit_inspect_requested += (_, _) => inspectCount++;

            var bonusStep = new BattleHudBonusStepSnapshot(
                Visible: true,
                Choosing: false,
                Enabled: true,
                ActorId: "teardown_ally",
                Choices: new[]
                {
                    new BattleHudBonusStepChoice(new Vector2I(1, 0), "向东移步", true),
                },
                ActionLabel: "侧步",
                SkipLabel: "跳过侧步"
            );
            var predeterminedRolls = new[]
            {
                new BattlePredeterminedRollOption("roll_td", "命定一骰", 20, true, "", false)
                {
                    Range = 5,
                    DurationTu = 30,
                    RemainingUses = 1,
                },
            };
            var gearSetHud = new BattleHudGearSetHudSnapshot(
                FocusUnitGearSets: Array.Empty<BattleHudGearSetSummarySnapshot>(),
                ActiveUnitStatusChips: Array.Empty<BattleHudGearSetStatusChipSnapshot>(),
                ActiveUnitMeleeStatus: new BattleHudEquipmentMeleeStatusSnapshot(
                    true, 1, 0, 0, 0, "充能 1 可用"
                ),
                CastModifiers: new BattleHudGearSetCastModifiersSnapshot(
                    SpellOption: new BattleEquipmentSpellOptionSnapshot("td_spell", 1, 4, 1, true, false),
                    MeleeSelection: new BattleEquipmentMeleeSelectionSnapshot("td_pool", 1, 0, false, "", 0, 0),
                    RangedAugment: BattleEquipmentRangedAugmentSelectionSnapshot.Empty,
                    HuntCapture: BattleHuntCaptureSelectionSnapshot.Empty,
                    Insight: BattleEquipmentInsightSelection.Empty
                ),
                TacticalActions: BattleHudGearSetProjector.BuildTacticalActions(
                    bonusStep,
                    BattlePreparedMovementView.Empty,
                    predeterminedRolls
                ),
                HasSelectionProjection: true
            );
            var focusUnit = new BattleHudFocusUnitSnapshot(
                "析构测试者",
                "我方 · 手动",
                new BattleHudResourceInfoSnapshot(
                    new(50, 50, 1.0f, "HP", true),
                    new(20, 20, 1.0f, "MP", true),
                    new(20, 20, 1.0f, "体力", true),
                    new(0, 1, 0.0f, "斗气", false),
                    new(2, 2, 1.0f, "AP", true),
                    new(2, 2, 1.0f, "移动", true)
                ),
                "析",
                "ally_0",
                Colors.CornflowerBlue,
                Colors.DarkSlateBlue,
                Colors.Gold,
                50, 50, 20, 20, 20, 20, 0, 1, 2, 2, 2, 2,
                BattleHudReactionBudgetSnapshot.Hidden,
                StatusEffects: Array.Empty<BattleHudStatusEffectSnapshot>(),
                UnitId: "teardown_ally",
                Coord: new Vector2I(0, 0)
            );
            var snapshot = new BattleHudSnapshot(
                headerTitle: "退树清理测试",
                headerSubtitle: "",
                roundBadge: new BattleHudRoundBadgeSnapshot("TU 10", "READY 1"),
                modeText: "手动",
                queueEntries: Array.Empty<BattleHudQueueEntrySnapshot>(),
                focusUnit: focusUnit,
                skillTitle: "技能矩阵",
                selectedSkillVariantName: "",
                skillSubtitle: "",
                skillSlots: Array.Empty<BattleHudSkillSlotSnapshot>(),
                tileText: "",
                selectedSkillHitPreviewText: "",
                hitPreviewPayload: BattlePresentationPayload.Empty,
                selectedSkillHitBadgeText: "",
                selectedSkillHitStageRates: Array.Empty<int>(),
                selectedSkillDamagePreviewText: "",
                selectedSkillDamageMin: 0,
                selectedSkillDamageMax: 0,
                saveBranchPreviewPayload: BattlePresentationPayload.Empty,
                selectedSkillSaveBranchPreviewText: "",
                selectedSkillFatePreviewText: "",
                selectedSkillFateBadges: Array.Empty<BattleHudFateBadgeSnapshot>(),
                selectedSkillPreviewTooltipText: "",
                selectedSkillTargetSelectionMode: "single_unit",
                selectedSkillTargetMinCount: 1,
                selectedSkillTargetMaxCount: 1,
                selectedSkillTargetCount: 0,
                selectedSkillConfirmReady: false,
                selectedSkillAutoCastReady: false,
                commandDock: new BattleHudCommandDockSnapshot(
                    ResolveEnabled: true,
                    ClearSkillEnabled: true,
                    PrevVariantEnabled: false,
                    NextVariantEnabled: false,
                    ChoosingFacing: true,
                    Facing: BattleFacing.East,
                    FacingUnitId: "teardown_ally",
                    FacingCoord: new Vector2I(0, 0),
                    BonusStep: bonusStep
                ),
                hintText: "",
                recentBattleLogLines: Array.Empty<string>(),
                equipmentPanel: new BattleHudEquipmentPanelSnapshot(
                    "teardown_ally", "析构测试者", "装备", "", 0, true, "", null, null, ""
                )
            )
            {
                GearSetHud = gearSetHud,
            };

            panel._apply_snapshot(snapshot);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            Button resolveButton = panel.resolve_button;
            Button clearSkillButton = panel.clear_skill_button;
            Control portraitFrame = panel.portrait_frame;
            CheckButton spellToggle = panel.GetNodeOrNull<CheckButton>("%EquipmentSpellOptionToggle");
            CheckButton dischargeToggle = panel.GetNodeOrNull<CheckButton>("%EquipmentDischargeToggle");
            Button predeterminedRollButton = panel
                .FindChildren("PredeterminedRollButton", "Button", true, false)
                .OfType<Button>()
                .FirstOrDefault();
            Button faceEastButton = panel
                .FindChildren("FaceEast", "Button", true, false)
                .OfType<Button>()
                .FirstOrDefault();
            Button dockFaceEastButton = panel
                .FindChildren("DockFaceEast", "Button", true, false)
                .OfType<Button>()
                .FirstOrDefault();

            // Confirm signal is live before teardown.
            resolveButton.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(resolveCount, 1, "退树前点击结算按钮应触发 battle_resolve_pressed。");

            resolveCount = 0;
            clearSkillCount = 0;
            facingCount = 0;
            inspectCount = 0;

            // Remove from tree to trigger BattleMapPanel._ExitTree() while child controls are still alive.
            Root.RemoveChild(panel);

            // Re-emitting signals on detached controls must not throw or invoke panel callbacks.
            resolveButton.EmitSignal(BaseButton.SignalName.Pressed);
            clearSkillButton.EmitSignal(BaseButton.SignalName.Pressed);
            faceEastButton?.EmitSignal(BaseButton.SignalName.Pressed);
            dockFaceEastButton?.EmitSignal(BaseButton.SignalName.Pressed);
            spellToggle?.EmitSignal(BaseButton.SignalName.Toggled, true);
            dischargeToggle?.EmitSignal(BaseButton.SignalName.Toggled, true);
            predeterminedRollButton?.EmitSignal(BaseButton.SignalName.Pressed);
            using (
                var leftClick = new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Left,
                    Pressed = true,
                }
            )
            {
                portraitFrame?.EmitSignal(Control.SignalName.GuiInput, leftClick);
            }

            _test.Eq(resolveCount, 0, "_ExitTree 后重发 resolve_button.Pressed 不得触发面板回调。");
            _test.Eq(clearSkillCount, 0, "_ExitTree 后重发 clear_skill_button.Pressed 不得触发面板回调。");
            _test.Eq(facingCount, 0, "_ExitTree 后重发面向按钮 Pressed 不得触发面板回调。");
            _test.Eq(inspectCount, 0, "_ExitTree 后重发头像 GuiInput 不得触发人物查看回调。");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(panel))
                panel.QueueFree();
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
        _test.False(
            GodotObject.IsInstanceValid(panel),
            "BattleMapPanel QueueFree 并等待一帧后应完成释放。"
        );
    }
}
