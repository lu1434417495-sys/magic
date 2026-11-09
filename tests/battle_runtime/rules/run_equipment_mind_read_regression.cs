using System;
using Godot;

public partial class run_equipment_mind_read_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { TestAuthorizedFactsAndSharedDailyLedger(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment mind read regression"));
    }

    private void TestAuthorizedFactsAndSharedDailyLedger()
    {
        var reader = new BattleUnitState { unit_id = "reader", attribute_snapshot = new AttributeSnapshot() };
        reader.attribute_snapshot.SetValue(AttributeService.INTELLIGENCE_MODIFIER, 5);
        reader.attribute_snapshot.SetValue(AttributeService.SPELL_PROFICIENCY_BONUS, 4);
        reader.GetEquipmentView().SetEquippedEntry("hands", "test_gloves", new[] { new StringName("hands") },
            EquipmentInstanceState.CreateInstance("test_gloves", "gloves_instance"));
        var target = new BattleUnitState { unit_id = "target", attribute_snapshot = new AttributeSnapshot() };
        var profile = new EquipmentMindReadProfileDefinition { ActivationSkillId = "test_mind_read", SaveDcSourceAbility = "intelligence", Range = 1 };
        var grant = new EquipmentGrantedActionDefinition { GrantedActionId = "mind_read", SkillId = "test_mind_read",
            UsageOwnerKind = EquipmentAbilityUsageOwnerKind.EquipmentInstance,
            UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay, MaxUsesPerPeriod = 3 };
        var failure = BattleSaveContext.WithSaveRollOverride(1);
        _test.True(!EquipmentMindReadRules.TryReadWorld(reader, target, profile, grant, "gloves_instance", 0, out _, failure),
            "A target without authored facts cannot consume an activation.");
        _test.Eq(EquipmentAbilityUsageRuntime.FindEquipmentInstance(reader, "gloves_instance").ability_usage_periods.Count, 0,
            "Rejected no-information reads do not create a usage ledger.");
        target.MindReadFacts = new AuthoredMindReadFactsDefinition("紧张", "等待同伴", new[] { "记得昨天的雨声" });
        _test.Eq(BattleSaveResolver.ResolveSaveDc(reader, EquipmentMindReadRules.CreateSaveEffect(profile)), 17,
            "G uses INT modifier and formal spell proficiency exactly once.");
        _test.True(EquipmentMindReadRules.TryReadWorld(reader, target, profile, grant, "gloves_instance", 0, out string text, failure),
            "A valid read commits its instance usage.");
        _test.Eq(text, "紧张；等待同伴；记得昨天的雨声", "Read output is exclusively authored text.");
        _test.True(EquipmentAbilityUsageRuntime.TryCommitPeriodUse(reader, "gloves_instance", "mind_read",
            EquipmentAbilityUsagePeriodKind.PerWorldDay, 3, 0), "A battle-side activation shares the same period ledger.");
        var restored = new BattleUnitState { attribute_snapshot = reader.attribute_snapshot };
        restored.SetEquipmentView(reader.GetEquipmentView());
        _test.True(EquipmentMindReadRules.TryReadWorld(restored, target, profile, grant, "gloves_instance", 0, out text,
            BattleSaveContext.WithSaveRollOverride(20)), "Transferred/restored instance retains its final daily use.");
        _test.Eq(text, "目标抵抗了读心。", "A successful save never discloses author facts.");
        _test.True(!EquipmentMindReadRules.TryReadWorld(restored, target, profile, grant, "gloves_instance", 0, out _, failure),
            "World and battle cannot each gain a separate daily budget.");
        _test.True(target.DuplicateForPreview().MindReadFacts == target.MindReadFacts,
            "Detached units preserve the immutable authorized fact owner.");
    }
}
