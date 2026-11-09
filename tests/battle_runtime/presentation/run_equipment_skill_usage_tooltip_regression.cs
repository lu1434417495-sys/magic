using System;
using System.Linq;
using Godot;

public partial class run_equipment_skill_usage_tooltip_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var bindings = snapshot.EquipmentAbilityBindings;
            var holder = BattleTestFixture.BuildUnit("holder", "player", new Vector2I(1, 1), currentHp: 100);
            var equipment = new EquipmentState();
            _test.True(equipment.SetEquippedEntry("special_trinket", "acc_lightbringer_trinket", new StringName[] { "special_trinket" },
                new EquipmentInstanceState { instance_id = "candle.instance", item_id = "acc_lightbringer_trinket" }), "Equip physical candle.");
            holder.SetEquipmentView(equipment);
            var battle = BattleTestFixture.BuildFlatState("tooltip_usage", new Vector2I(8, 8));
            var prayer = Entry(bindings["lightbringer_trinket"].GrantedActions.First(x => x.SkillId == "equipment_lightbringer_candle_heal"));
            var domain = Entry(bindings["lightbringer_domain"].GrantedActions.Single());
            var burst = Entry(bindings["lightbringer_burst"].GrantedActions.Single(), "lightbringer_set");
            var exalted = Entry(bindings["lightbringer_burst_exalted"].GrantedActions.Single(), "lightbringer_set");
            BattleHudEquipmentSkillUsageSnapshot Query(BattleAvailableSkillEntry entry, int day) =>
                BattleHudAdapter.BuildEquipmentSkillUsage(holder, entry, battle, day, bindings);
            _test.Eq(Query(prayer, 7).Remaining, 1, "Prayer starts with one daily use.");
            _test.Eq(Query(burst, 7).Remaining, 1, "Burst starts with a separate battle use.");
            _test.True(Query(prayer, 7).IsShared && Query(domain, 7).IsShared && Query(burst, 7).IsShared && Query(exalted, 7).IsShared, "Each group is marked shared without displaying its internal ID.");
            _test.True(EquipmentAbilityUsageRuntime.TryCommitUsage(holder, prayer, 7, battle), "Use the real daily usage owner.");
            _test.Eq(Query(prayer, 7).Remaining, 0, "Consumed prayer displays zero of one.");
            _test.Eq(Query(domain, 7).Remaining, 0, "Domain shares the consumed candle group.");
            _test.Eq(Query(burst, 7).Remaining, 1, "Prayer does not consume burst group.");
            _test.True(EquipmentAbilityUsageRuntime.TryCommitUsage(holder, burst, 7, battle), "Use real set battle burst owner.");
            _test.Eq(Query(exalted, 7).Remaining, 0, "Exalted burst displays the shared spent battle use.");
            _test.Eq(Query(prayer, 22).Remaining, 1, "Next world day displays refreshed use.");
            _test.Eq(Query(prayer, -1).Remaining, -1, "Unavailable period is not presented as a fabricated zero.");
            var rescueGrant = bindings["lightbringer_five"].GrantedActions.Single();
            var rescue = Entry(rescueGrant, "lightbringer_set");
            _test.Eq(Query(rescue, 7).Remaining, 2, "Per-battle allowance starts full.");
            _test.True(EquipmentAbilityUsageRuntime.TryCommitUsage(holder, rescue, 7, battle), "Use real gear-set battle owner.");
            _test.Eq(Query(rescue, 7).Remaining, 1, "One consumed rescue leaves one use.");
            _test.Eq(Query(rescue, 22).Remaining, 1, "Day change does not refresh a battle allowance.");
            foreach (var skill in snapshot.Skills.Values.Where(x => x.SkillId.ToString().StartsWith("equipment_lightbringer_", StringComparison.Ordinal)))
                _test.True(!string.IsNullOrWhiteSpace(skill.LevelDescriptionTemplate), $"{skill.SkillId} has tooltip effect text.");
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Equipment skill usage tooltip regression"));
    }
    private static BattleAvailableSkillEntry Entry(EquipmentGrantedActionDefinition grant, StringName gearSet = default) => new()
    {
        EntryRef = new BattleSkillEntryRef("test", grant.SkillId, BattleSkillEntrySourceKind.EquipmentSkill, "candle.instance"),
        EquipmentGrantedActionId = grant.GrantedActionId, EquipmentUsageGroupId = grant.UsageGroupId,
        EquipmentGearSetId = gearSet, EquipmentUsageOwnerKind = grant.UsageOwnerKind,
        EquipmentUsagePeriodKind = grant.UsagePeriodKind, EquipmentMaxUsesPerPeriod = grant.MaxUsesPerPeriod,
    };
}
