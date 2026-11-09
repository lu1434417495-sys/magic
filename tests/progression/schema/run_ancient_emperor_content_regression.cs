using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_ancient_emperor_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            GearSetDefinition set = snapshot.GearSets["ancient_emperor_set"];
            ItemDefinition[] members = set.MemberItemIds.Select(id => snapshot.Items[id]).ToArray();
            _test.Eq(members.Length, 10, "Production snapshot publishes ten members.");
            _test.Eq(members.Select(x => x.ItemId).Distinct().Count(), 10, "Members are unique.");
            _test.Eq(members.SelectMany(x => x.EquipmentSlotIds).Distinct().Count(), 10, "Ten distinct slots leave weapon/shield free.");
            _test.Eq(members.Sum(x => x.BuyPrice), 150000, "Approved ten-piece buy budget.");
            _test.Eq(members.Sum(x => x.SellPrice), 75000, "Approved sell budget.");
            foreach (var (id, amount) in new (string, int)[] {
                ("armor_ac_bonus", 10), ("deflection_bonus", 1), ("hp_max", 50),
                ("mp_max", 30), ("attack_bonus", 2), ("willpower", 2), ("move_point_capacity_bonus", 2) })
                _test.Eq(members.SelectMany(x => x.AttributeModifiers)
                    .Where(x => x.AttributeId == id && x.Mode == "flat").Sum(x => x.Value), amount, $"Fixed total: {id}.");
            _test.True(set.Thresholds.Select(x => x.RequiredPieceCount).SequenceEqual(new[] { 2, 5, 8, 10 }),
                "Approved threshold topology.");
            _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 15, "Acquisition requires rank 15.");
            _test.Eq(members[0].MaxDexBonus, 2, "Crown uses medium-armor dex cap.");
            _test.Eq(members[1].MaxDexBonus, 2, "Chest uses medium-armor dex cap.");
            _test.True(members.All(x => x.TraitRollGroups.Count == 0 && !x.IsStackable), "Fixed unique equipment does not roll traits.");
            TestHpAndThresholds(snapshot, set);
            TestGrantedSkillCosts(snapshot);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Ancient Emperor production content regression"));
    }

    private void TestHpAndThresholds(ContentSnapshot snapshot, GearSetDefinition set)
    {
        foreach (int count in new[] { 1, 2, 4, 5, 7, 8, 9, 10 })
        {
            var equipment = new EquipmentState();
            var modifiers = new List<AttributeModifierDefinition>();
            foreach (StringName id in set.MemberItemIds.Take(count))
            {
                ItemDefinition item = snapshot.Items[id];
                EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(id, $"emperor:{count}:{id}");
                instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
                instance.current_durability = EquipmentDurabilityRules.GetDefaultCurrentDurability(instance.rarity);
                _test.Eq(instance.current_durability, 200, "Legendary factory durability is 200.");
                _test.True(equipment.SetEquippedEntry(item.EquipmentSlotIds[0], id, item.GetEquipmentSlotIdsTyped(), instance),
                    "Actual equipment accepts each approved slot.");
                modifiers.AddRange(item.AttributeModifiers);
            }
            GearSetEvaluationSnapshot evaluation = GearSetEvaluationService.Evaluate(equipment, snapshot.Items, snapshot.GearSets);
            _test.True(evaluation.ActiveSets.Single().Thresholds.Select(x => x.IsActive)
                .SequenceEqual(new[] { count >= 2, count >= 5, count >= 8, count >= 10 }),
                $"Actual evaluator threshold boundary {count}.");
            modifiers.AddRange(evaluation.AttributeModifiers);
            var progress = new UnitProgress { unit_id = "emperor_hp" };
            progress.unit_base_attributes.SetAttributeValue(AttributeService.HP_MAX, 300);
            var service = new AttributeService();
            service.SetupContext(new AttributeSourceContext { unit_progress = progress, equipment_state = modifiers });
            int fixedHp = set.MemberItemIds.Take(count).SelectMany(id => snapshot.Items[id].AttributeModifiers)
                .Where(x => x.AttributeId == "hp_max" && x.Mode == "flat").Sum(x => x.Value);
            _test.Eq(service.GetTotalValue(AttributeService.HP_MAX), (count >= 2 ? 345 : 300) + fixedHp,
                "Pure-character percentage applies before flat equipment HP.");
        }
    }

    private void TestGrantedSkillCosts(ContentSnapshot snapshot)
    {
        foreach (string suffix in new[] { "edict", "domain", "edict_heal", "edict_guard", "edict_assault" })
        {
            SkillDefinition skill = snapshot.Skills["equipment_ancient_emperor_" + suffix];
            _test.Eq(skill.CombatProfile.ApCost, suffix == "domain" ? 2 : 1, $"Approved AP cost: {suffix}.");
            _test.Eq(skill.CombatProfile.MpCost, 0, "Equipment commands do not consume MP.");
            _test.Eq(skill.CombatProfile.StaminaCost, 0, "Equipment commands do not consume stamina.");
            _test.True(skill.CombatProfile.RequiresLos, "Formal command checks LOS.");
        }
        _test.Eq(snapshot.Skills["equipment_ancient_emperor_edict"].CombatProfile.CooldownTu, 120,
            "Edict declares a 120 TU cooldown.");
        _test.Eq(snapshot.Skills["equipment_ancient_emperor_edict_heal"].CombatProfile.EffectDefinitions.Single().HealMaxHpPercent,
            25, "Jade relief uses the canonical maximum-HP heal effect.");
        var seal = snapshot.EquipmentAbilityBindings.Values.Single(x => x.TraitId == "equipment.ancient_emperor.trinket");
        _test.Eq(seal.GrantedActions.Count, 3, "Jade seal provides all three actions.");
        _test.True(seal.GrantedActions.All(x => x.UsageGroupId == "imperial_seal_edict"
            && x.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay && x.MaxUsesPerPeriod == 1),
            "All three seal actions share one physical-instance daily allowance.");
    }
}
