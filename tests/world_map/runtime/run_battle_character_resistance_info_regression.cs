using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_character_resistance_info_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestDamageCategories();
            TestSaveCategories();
            TestTemporaryStatusRefresh();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected character-info projection failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle character resistance info regression"));
        }
    }

    private void TestDamageCategories()
    {
        var unit = new BattleUnitState();
        SetDamageTier(unit, "immune",
            "physical_slash", "physical_pierce", "physical_blunt",
            "fire", "freeze");
        SetDamageTier(unit, "half",
            "lightning", "negative_energy", "force",
            "psychic", "radiant");
        SetDamageTier(unit, "double",
            "thunder", "magic", "acid", "poison");
        SetDamageTier(unit, "normal", "physical_slash");

        var rows = ResistanceRows(unit);
        AssertRow(rows, "伤害免疫", "穿刺", "钝击", "火焰", "寒冷");
        AssertRow(rows, "伤害抗性", "闪电", "负能量", "力场", "心灵", "光耀");
        AssertRow(rows, "伤害弱点", "雷鸣", "魔法", "强酸", "毒素");

        SetDamageTier(unit, "immune", "physical_slash");
        AssertRow(ResistanceRows(unit), "伤害免疫", "挥砍", "穿刺", "钝击", "火焰", "寒冷");
    }

    private void TestSaveCategories()
    {
        var unit = new BattleUnitState();
        unit.ReplaceSaveTagsTyped(
            Tags("dragon_breath", "fireball", "chain_lightning", "equipment_disjunction",
                "magic", "illusion", "frightened", "dragon_frightful_presence"),
            Tags("execute", "temporal", "petrification", "antidote", "strength", "agility",
                "constitution", "perception", "intelligence", "willpower"),
            Tags("forced_move", "sleep", "facing_lock", "paralysis", "charm", "poison")
        );

        var rows = ResistanceRows(unit);
        AssertRow(rows, "豁免优势", "龙息", "火球", "连锁闪电", "装备解离", "法术", "幻术", "恐惧", "龙威");
        AssertRow(rows, "豁免劣势", "即死", "时间", "石化", "解毒", "力量", "敏捷", "体质", "感知", "智力", "意志");
        AssertRow(rows, "豁免免疫", "强制位移", "睡眠", "锁向", "麻痹", "魅惑", "毒素");
    }

    private void TestTemporaryStatusRefresh()
    {
        var unit = new BattleUnitState();
        _test.Eq(ResistanceRows(unit).Count, 0, "A unit with no modifiers omits resistance rows.");
        unit.SetDamageResistanceTyped("fire", "immune");
        unit.AddSaveImmunityTagTyped("forced_move");
        unit.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "temporary_ward",
            stacks = 1,
            duration = 20,
            mitigation_tier = "half",
            damage_tag = "fire",
            damage_tags = new List<StringName> { "fire", "freeze", "freeze" },
            forced_move_immune = true,
            save_immunity_tags = new List<StringName> { "poison" },
            save_advantage_tags = new List<StringName> { "charm" },
            save_disadvantage_tags = new List<StringName> { "sleep" },
        });

        var rows = ResistanceRows(unit);
        AssertRow(rows, "伤害免疫", "火焰");
        AssertRow(rows, "伤害抗性", "寒冷");
        AssertRow(rows, "豁免免疫", "强制位移", "毒素");
        AssertRow(rows, "豁免优势", "魅惑");
        AssertRow(rows, "豁免劣势", "睡眠");

        _test.True(unit.RemoveStatusEffect("temporary_ward"), "The temporary ward can expire.");
        rows = ResistanceRows(unit);
        _test.Eq(rows.Count, 2, "Removing the ward clears its resistance and save modifier rows.");
        AssertRow(rows, "伤害免疫", "火焰");
        AssertRow(rows, "豁免免疫", "强制位移");
    }

    private static StringName[] Tags(params string[] ids) =>
        ids.Select(id => new StringName(id)).ToArray();

    private static Dictionary<string, string> ResistanceRows(BattleUnitState unit) =>
        GameRuntimeCharacterInfoBuilder.BuildBattleCharacterResistanceEntries(unit)
            .ToDictionary(entry => entry.Label, entry => entry.Value);

    private static void SetDamageTier(
        BattleUnitState unit,
        StringName tier,
        params string[] tags
    )
    {
        foreach (string tag in tags)
            unit.SetDamageResistanceTyped(tag, tier);
    }

    private void AssertRow(Dictionary<string, string> rows, string heading, params string[] expected)
    {
        if (!rows.TryGetValue(heading, out string displayed))
        {
            _test.Fail($"Missing character-info row '{heading}'.");
            return;
        }

        string[] labels = displayed.Split('、');
        _test.Eq(labels.Length, expected.Length, $"'{heading}' should show each label only once.");
        foreach (string label in expected)
            _test.True(labels.Contains(label), $"'{heading}' should display '{label}': {displayed}");
    }
}
