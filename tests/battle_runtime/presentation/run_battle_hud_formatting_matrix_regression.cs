using System;
using Godot;

public partial class run_battle_hud_formatting_matrix_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestPhaseControlResourceAndCostLabels();
            TestDamageAndMitigationLabels();
            TestSaveLabels();
            TestAreaTargetAndMovementLabels();
            TestWeaponAndStatusLabels();
            TestFormattingBoundaryBehavior();

            RequestTestExit(_test.Finish("Battle HUD formatting matrix regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"Battle HUD formatting matrix regression crashed: {exception}"
            );
            RequestTestExit(_test.Finish("Battle HUD formatting matrix regression", 1));
        }
    }

    private void TestPhaseControlResourceAndCostLabels()
    {
        AssertStringNameLabels(
            BattleHudFormatting.FormatPhase,
            ("", "无"),
            ("unit_acting", "单位行动"),
            ("timeline_running", "时间推进"),
            ("choosing_facing", "选择面向"),
            ("choosing_bonus_step", "命中撤步"),
            ("battle_ended", "战斗结束"),
            ("setup", "进行中")
        );
        AssertStringNameLabels(
            BattleHudFormatting.FormatControlMode,
            ("manual", "手动"),
            ("ai", "自动"),
            ("auto", "自动"),
            ("", "手动")
        );
        AssertStringNameLabels(
            BattleHudFormatting.FormatResourceName,
            ("", ""),
            ("ap", "AP"),
            ("hp", "生命"),
            ("mp", "MP"),
            ("stamina", "体力"),
            ("aura", "斗气"),
            ("focus", "focus")
        );

        _test.Eq(
            BattleHudFormatting.FormatResourceName(CombatResourceIdKind.Unknown),
            "",
            "unknown typed resource has no label"
        );
        _test.Eq(
            BattleHudFormatting.FormatSkillTooltipCosts(CombatSkillResourceCosts.Zero),
            "无消耗",
            "zero resource costs are explicit"
        );
        var allCosts = new CombatSkillResourceCosts(2, 3, 4, 5, 0);
        _test.Eq(
            BattleHudFormatting.FormatSkillTooltipCosts(allCosts),
            "2 AP · 3 MP\n4 体力 · 5 斗气",
            "tooltip wraps a four-resource cost after the second item"
        );
        _test.Eq(
            BattleHudFormatting.FormatCompactSkillCost(allCosts),
            "2AP 3MP 4体 5斗",
            "compact cost keeps all non-zero resources"
        );
        _test.Eq(
            BattleHudFormatting.FormatCompactSkillCost(CombatSkillResourceCosts.Zero),
            "免费",
            "compact zero cost is shown as free"
        );
    }

    private void TestDamageAndMitigationLabels()
    {
        AssertStringNameLabels(
            BattleHudFormatting.FormatDamageTag,
            ("", ""),
            ("physical_slash", "挥砍"),
            ("physical_pierce", "穿刺"),
            ("physical_blunt", "钝击"),
            ("fire", "火焰"),
            ("freeze", "寒冷"),
            ("lightning", "闪电"),
            ("negative_energy", "负能量"),
            ("force", "力场"),
            ("psychic", "心灵"),
            ("radiant", "光耀"),
            ("thunder", "雷鸣"),
            ("magic", "魔法"),
            ("acid", "强酸"),
            ("poison", "毒素"),
            ("untyped_damage", "untyped_damage")
        );
        AssertStringNameLabels(
            BattleHudFormatting.FormatDamageMitigationTier,
            ("", ""),
            ("immune", "免疫"),
            ("half", "抗性（减半）"),
            ("double", "弱点（双倍）"),
            ("normal", "普通"),
            ("custom_tier", "custom_tier")
        );
    }

    private void TestSaveLabels()
    {
        AssertStringNameLabels(
            BattleHudFormatting.FormatSaveAbility,
            ("", ""),
            ("strength", "力量"),
            ("agility", "敏捷"),
            ("constitution", "体质"),
            ("perception", "感知"),
            ("intelligence", "智力"),
            ("willpower", "意志"),
            ("luck", "luck")
        );
        AssertStringNameLabels(
            BattleHudFormatting.FormatSaveTag,
            ("", ""),
            ("forced_move", "强制位移"),
            ("sleep", "睡眠"),
            ("facing_lock", "锁向"),
            ("paralysis", "麻痹"),
            ("charm", "魅惑"),
            ("poison", "毒素"),
            ("dragon_breath", "龙息"),
            ("fireball", "火球"),
            ("chain_lightning", "连锁闪电"),
            ("equipment_disjunction", "装备解离"),
            ("magic", "法术"),
            ("illusion", "幻术"),
            ("frightened", "恐惧"),
            ("dragon_frightful_presence", "龙威"),
            ("execute", "即死"),
            ("temporal", "时间"),
            ("petrification", "石化"),
            ("antidote", "解毒"),
            ("strength", "力量"),
            ("agility", "敏捷"),
            ("constitution", "体质"),
            ("perception", "感知"),
            ("intelligence", "智力"),
            ("willpower", "意志"),
            ("control", "控制"),
            ("knockdown", "knockdown"),
            ("custom_save", "custom_save")
        );
    }

    private void TestAreaTargetAndMovementLabels()
    {
        AssertAreaLabel("single", 0, "单体");
        AssertAreaLabel("self", 0, "自身");
        AssertAreaRangeLabel("diamond", "菱形范围", "菱形半径 3 格");
        AssertAreaRangeLabel("square", "方形范围", "方形半径 3 格");
        AssertAreaRangeLabel("radius", "圆形范围", "半径 3 格");
        AssertAreaRangeLabel("cross", "十字范围", "十字 3 格");
        AssertAreaRangeLabel("line", "直线", "直线 3 格");
        AssertAreaRangeLabel("cone", "锥形", "锥形 3 格");
        AssertAreaRangeLabel("narrow_cone", "窄锥", "窄锥 3 格");
        AssertAreaRangeLabel("front_arc", "前方扇形", "前方扇形 3 格");
        AssertAreaLabel("custom_shape", 3, "");

        AssertEnumLabels(
            BattleHudFormatting.FormatTargetFilter,
            (BattleTargetFilter.Self, "自身"),
            (BattleTargetFilter.Ally, "友方"),
            (BattleTargetFilter.Enemy, "敌方"),
            (BattleTargetFilter.Any, "任意单位"),
            (BattleTargetFilter.Unknown, "")
        );
        AssertEnumLabels(
            BattleHudFormatting.FormatForcedMoveMode,
            (BattleForcedMoveMode.Jump, "跳跃"),
            (BattleForcedMoveMode.Blink, "瞬移"),
            (BattleForcedMoveMode.WindPush, "击退"),
            (BattleForcedMoveMode.Knockback, "击退"),
            (BattleForcedMoveMode.Evasive, "后撤"),
            (BattleForcedMoveMode.Retreat, "后撤"),
            (BattleForcedMoveMode.Reposition, "换位"),
            (BattleForcedMoveMode.GrappleAscent, "抓取腾跃"),
            (BattleForcedMoveMode.AirbornePull, "拉近"),
            (BattleForcedMoveMode.PullTowardSource, "拉向自身"),
            (BattleForcedMoveMode.PullTowardCoord, "拉向目标格"),
            (BattleForcedMoveMode.Unknown, "位移")
        );
    }

    private void TestWeaponAndStatusLabels()
    {
        AssertStringNameLabels(
            BattleHudFormatting.FormatWeaponFamily,
            ("", ""),
            ("sword", "剑"),
            ("greatsword", "巨剑"),
            ("longsword", "长剑"),
            ("shortsword", "短剑"),
            ("rapier", "细剑"),
            ("katana", "太刀"),
            ("axe", "斧"),
            ("spear", "枪"),
            ("halberd", "戟"),
            ("glaive", "长刀"),
            ("polearm", "长柄武器"),
            ("mace", "锤"),
            ("hammer", "战锤"),
            ("dagger", "匕首"),
            ("bow", "弓"),
            ("crossbow", "弩"),
            ("staff", "法杖"),
            ("wand", "魔杖"),
            ("shield", "盾牌"),
            ("thrown", "投掷武器"),
            ("flail", "连枷"),
            ("whip", "鞭"),
            ("fist", "拳套"),
            ("unarmed", "徒手"),
            ("improvised", "improvised")
        );

        _test.Eq(
            BattleHudFormatting.FormatStatusDisplayName("prone", "  自定义倒地  "),
            "自定义倒地",
            "an explicit status display name wins and is trimmed"
        );
        _test.Eq(
            BattleHudFormatting.FormatStatusDisplayName("", ""),
            "",
            "an empty status has no label"
        );
        AssertStatusLabel("prone", "倒地");
        AssertStatusLabel("armor_break", "破甲");
        AssertStatusLabel("tendon_cut", "断筋");
        AssertStatusLabel("pinned", "钉刺");
        AssertStatusLabel("taunted", "嘲讽");
        AssertStatusLabel("guarding", "格挡");
        AssertStatusLabel("attack_up", "攻击提升");
        AssertStatusLabel("attack_roll_bonus_up", "命中提升");
        AssertStatusLabel("damage_reduction_up", "减伤提升");
        AssertStatusLabel("dodge_bonus_up", "闪避提升");
        AssertStatusLabel("time_stasis", "时间静滞");
        AssertStatusLabel("time_slow", "时间迟缓");
        AssertStatusLabel("time_reverberation", "时间回响");
        AssertStatusLabel("unregistered_status", "unregistered_status");
    }

    private void TestFormattingBoundaryBehavior()
    {
        _test.Eq(BattleHudFormatting.FormatCoord(new Vector2I(-2, 7)), "(-2, 7)", "coord label");
        _test.Eq(BattleHudFormatting.CloneVector2IList(null).Count, 0, "null coord list clones empty");
        _test.Eq(
            BattleHudFormatting.CloneVector2IList(
                new[] { new Vector2I(1, 2), new Vector2I(3, 4) }
            ).Count,
            2,
            "coord list clone preserves entries"
        );
        _test.Eq(BattleHudFormatting.CloneStringNameList(null).Count, 0, "null id list clones empty");
        var ids = BattleHudFormatting.CloneStringNameList(
            new StringName[] { "", "first", null, "second" }
        );
        _test.Eq(ids.Count, 2, "id clone filters empty values");
        _test.Eq(ids[0], new StringName("first"), "id clone keeps order");
        _test.Eq(ids[1], new StringName("second"), "id clone keeps later values");
        _test.True(BattleHudFormatting.IsEmpty(null), "null StringName is empty");
        _test.True(BattleHudFormatting.IsEmpty(""), "empty StringName is empty");
        _test.False(BattleHudFormatting.IsEmpty("value"), "non-empty StringName is not empty");
        _test.Eq(
            BattleHudFormatting.NormalizeStringName(null),
            new StringName(""),
            "normalization returns a non-null empty StringName"
        );
    }

    private void AssertAreaRangeLabel(string input, string emptyRange, string sizedRange)
    {
        AssertAreaLabel(input, 0, emptyRange);
        AssertAreaLabel(input, 3, sizedRange);
    }

    private void AssertAreaLabel(string input, int areaValue, string expected)
    {
        _test.Eq(
            BattleHudFormatting.FormatAreaPattern(input, areaValue),
            expected,
            $"area label for {input}/{areaValue}"
        );
    }

    private void AssertStatusLabel(string input, string expected)
    {
        _test.Eq(
            BattleHudFormatting.FormatStatusDisplayName(input),
            expected,
            $"status label for {input}"
        );
    }

    private void AssertStringNameLabels(
        Func<StringName, string> formatter,
        params (string Input, string Expected)[] cases
    )
    {
        foreach ((string input, string expected) in cases)
        {
            _test.Eq(formatter(input), expected, $"label for '{input}'");
        }
    }

    private void AssertEnumLabels<T>(
        Func<T, string> formatter,
        params (T Input, string Expected)[] cases
    )
    {
        foreach ((T input, string expected) in cases)
        {
            _test.Eq(formatter(input), expected, $"label for {input}");
        }
    }
}
