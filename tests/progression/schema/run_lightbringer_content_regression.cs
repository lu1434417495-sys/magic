using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_lightbringer_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            GearSetDefinition set = snapshot.GearSets["lightbringer_set"];
            ItemDefinition[] members = set.MemberItemIds.Select(id => snapshot.Items[id]).ToArray();
            _test.Eq(members.Length, 10, "Ten set members are published.");
            _test.Eq(members.Select(x => x.ItemId).Distinct().Count(), 10, "Members are unique.");
            _test.Eq(members.SelectMany(x => x.EquipmentSlotIds).Distinct().Count(), 10, "Ten distinct slots.");
            _test.Eq(members.Sum(x => x.BuyPrice), 129000, "Approved total price.");
            AssertFlatTotal(members, "armor_ac_bonus", 11);
            AssertFlatTotal(members, "hp_max", 50);
            AssertFlatTotal(members, "mp_max", 200);
            AssertFlatTotal(members, "attack_bonus", 2);
            AssertFlatTotal(members, "willpower", 2);
            AssertFlatTotal(members, "move_point_capacity_bonus", 1);
            _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "Acquisition rank.");
            _test.True(set.Thresholds.Select(x => x.RequiredPieceCount).SequenceEqual(new[] { 2, 5, 8, 10 }), "Thresholds are 2/5/8/10.");
            _test.Eq(set.UsageAnchorItemId.ToString(), "acc_lightbringer_trinket", "Candle anchors set usage.");
            foreach (GearSetThresholdDefinition threshold in set.Thresholds.Where(x => x.RequiredPieceCount >= 8))
                _test.True(threshold.MandatoryMemberItemIds.Any(x => x == "acc_lightbringer_trinket"), "Higher thresholds require the candle.");
            _test.Eq(members.Single(x => x.ItemId == "armor_lightbringer_head").MaxDexBonus, 1, "Head dexterity cap.");
            _test.Eq(members.Single(x => x.ItemId == "armor_lightbringer_body").MaxDexBonus, 1, "Body dexterity cap.");
            var handsAction = snapshot.EquipmentAbilityBindings["lightbringer_hands"].Reactions.Single().Actions.Single();
            _test.True(handsAction.PayloadDefinition is AddDamageDiceActionPayloadDefinition handsDice
                && handsDice.RequireActiveCommand && handsDice.MeleeOnly && handsDice.RequireWeaponDamage
                && handsDice.OncePerCommandTarget && !handsDice.AllowEquipmentTriggeredSkill,
                "Glove damage requires a main active melee weapon command and one roll per target.");
            var domainLifetime = snapshot.EquipmentAbilityBindings["lightbringer_domain"].GetProfiles<EquipmentTemporalProfileDefinition>().Single();
            _test.Eq(domainLifetime.RequiredStatusId.ToString(), "lightbringer_domain", "Domain has source-bound lifetime.");
            var costs = new Dictionary<string, int>
            {
                ["touch"] = 1, ["mass_heal"] = 2, ["purification"] = 2, ["cleanse"] = 1,
                ["candle_heal"] = 2, ["rescue"] = 1, ["burst"] = 2, ["burst_exalted"] = 2, ["domain"] = 2,
            };
            var progression = new ProgressionService();
            progression.SetupDefinitions(new UnitProgress(), snapshot.Skills, snapshot.Professions);
            foreach (var pair in costs)
            {
                SkillDefinition skill = snapshot.Skills["equipment_lightbringer_" + pair.Key];
                _test.Eq(skill.LearnSourceKind, SkillLearnSourceKind.Internal, $"Internal equipment skill: {pair.Key}.");
                _test.False(progression.CanLearnSkill(skill.SkillId), $"Cannot manually learn equipment skill: {pair.Key}.");
                _test.False(progression.LearnSkill(skill.SkillId), $"Cannot add equipment skill to progression: {pair.Key}.");
                _test.False(progression.GrantSkillMastery(skill.SkillId, 20, "training"), $"Cannot train unlearned equipment skill: {pair.Key}.");
                _test.Eq(skill.MaxLevel, 1, $"Absolute maximum is level one: {pair.Key}.");
                _test.Eq(skill.NonCoreMaxLevel, 1, $"Non-core maximum is level one: {pair.Key}.");
                _test.Eq(skill.CombatProfile.ApCost, pair.Value, $"AP cost: {pair.Key}.");
                _test.Eq(skill.CombatProfile.MpCost, 0, $"No MP cost: {pair.Key}.");
            }
            var grants = snapshot.EquipmentAbilityBindings.Values.SelectMany(binding => binding.GrantedActions)
                .Where(grant => costs.ContainsKey(grant.SkillId.ToString().Replace("equipment_lightbringer_", ""))).ToArray();
            _test.Eq(grants.Length, 9, "All nine equipment actions are granted.");
            _test.True(grants.All(grant => grant.SkillLevel == 1), "Equipment grants are fixed at level one.");
            var prayer = snapshot.EquipmentAbilityBindings["lightbringer_trinket"].GrantedActions.Single();
            var domain = snapshot.EquipmentAbilityBindings["lightbringer_domain"].GrantedActions.Single();
            _test.True(prayer.UsageGroupId == "lantern_prayer" && domain.UsageGroupId == prayer.UsageGroupId
                && domain.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay && domain.MaxUsesPerPeriod == 1,
                "Prayer and domain share the candle daily use.");
            foreach (string id in new[] { "lightbringer_burst", "lightbringer_burst_exalted" })
                _test.True(snapshot.EquipmentAbilityBindings[id].GrantedActions.All(x =>
                    x.UsageGroupId == "lantern_burst" && x.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle && x.MaxUsesPerPeriod == 1),
                    "Both burst variants share one battle use.");
            _test.True(snapshot.EquipmentAbilityBindings["lightbringer_five"].GrantedActions.Single().MaxUsesPerPeriod == 2,
                "Rescue is usable twice per battle.");
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Lightbringer production content regression"));
    }

    private void AssertFlatTotal(IEnumerable<ItemDefinition> members, string attributeId, int expected) =>
        _test.Eq(members.SelectMany(x => x.AttributeModifiers)
            .Where(x => x.AttributeId == attributeId && x.Mode == "flat").Sum(x => x.Value),
            expected, $"Approved fixed total: {attributeId}.");
}
