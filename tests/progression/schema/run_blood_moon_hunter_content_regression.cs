using System;
using System.Linq;
using Godot;

public partial class run_blood_moon_hunter_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            GearSetDefinition set = snapshot.GearSets["blood_moon_hunter_set"];
            ItemDefinition[] items = set.MemberItemIds.Select(id => snapshot.Items[id]).ToArray();
            _test.Eq(items.Length, 10, "Ten production members.");
            _test.Eq(items.Select(x => x.ItemId).Distinct().Count(), 10, "No duplicated members.");
            _test.Eq(items.SelectMany(x => x.EquipmentSlotIds).Distinct().Count(), 10, "Ten occupied slots.");
            _test.Eq(items.Sum(x => x.BasePrice), 123000, "Approved original total price.");
            _test.True(set.Thresholds.Select(x => x.RequiredPieceCount).SequenceEqual(new[] { 3, 5, 7, 10 }), "Cumulative threshold topology.");
            _test.Eq(set.UsageAnchorItemId.ToString(), "acc_blood_moon_hunter_cloak", "Real cloak anchors daily form use.");
            _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "Acquisition uses profession rank twelve.");
            _test.Eq(items.Single(x => x.ItemId == "armor_blood_moon_hunter_head").MaxDexBonus, 3, "Medium head dexterity AC cap.");
            _test.Eq(items.Single(x => x.ItemId == "armor_blood_moon_hunter_body").MaxDexBonus, 3, "Medium body dexterity AC cap.");
            foreach (var expected in new[] { ("armor_ac_bonus", 9), ("hp_max", 5), ("mp_max", 10), ("attack_bonus", 1), ("move_point_capacity_bonus", 2) })
                _test.Eq(items.SelectMany(x => x.AttributeModifiers).Where(x => x.AttributeId == expected.Item1).Sum(x => x.Value), expected.Item2, "Approved total: " + expected.Item1);
            var progression = new ProgressionService();
            progression.SetupDefinitions(new UnitProgress(), snapshot.Skills, snapshot.Professions);
            foreach (SkillDefinition skill in snapshot.Skills.Values.Where(x => x.SkillId.ToString().StartsWith("equipment_blood_moon_", StringComparison.Ordinal)))
            {
                _test.Eq(skill.MaxLevel, 1, "Equipment skill stays level one.");
                _test.Eq(skill.NonCoreMaxLevel, 1, "Equipment skill has no learned progression.");
                _test.Eq(skill.LearnSourceKind, SkillLearnSourceKind.Internal, "Equipment skills are internal.");
                _test.False(progression.CanLearnSkill(skill.SkillId), "Equipment actions cannot be manually learned.");
            }
            var borrow = snapshot.EquipmentAbilityBindings["bloodmoon_cloak"].GrantedActions.Single();
            var form = snapshot.EquipmentAbilityBindings["bloodmoon_full_form"].GrantedActions.Single();
            _test.True(borrow.UsageGroupId == "bloodmoon_form" && form.UsageGroupId == borrow.UsageGroupId
                && borrow.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay && form.MaxUsesPerPeriod == 1,
                "Single cloak and full form share one daily ledger.");
            var flute = snapshot.EquipmentAbilityBindings["bloodmoon_trinket"].GrantedActions;
            _test.Eq(flute.Count, 4, "Four flute choices remain authored.");
            _test.True(flute.All(x => x.UsageGroupId == "bloodmoon_flute" && x.MaxUsesPerPeriod == 1), "Flute choices share one use.");
            var curse = snapshot.Skills["equipment_blood_moon_curse"].CombatProfile.EffectDefinitions.Single();
            _test.True(curse.SaveFailureStatusOutcomes.Count == 1, "Curse carries its bleeding on the same failed save.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Blood moon hunter production content regression"));
    }
}
