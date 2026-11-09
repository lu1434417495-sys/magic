using System;
using System.Linq;
using Godot;

public partial class run_temporary_skill_catalog_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        foreach (var id in new[] { "mage_cinder_bolt", "mage_crystal_pike", "mage_arcane_missile", "mage_blur", "mage_dispel_magic", "mage_blink" })
            for (int grade = 0; grade <= 5; grade++)
                try { ExecuteOriginalDefinition(id, grade); }
                catch (Exception error) { _test.Fail($"{id}/{grade}: {error}"); }
        try { ReproducedDispelBreaksTypedVioletLayer(); }
        catch (Exception error) { _test.Fail("violet: " + error); }
        RequestTestExit(_test.Finish("Temporary skill full catalog 0-5 regression"));
    }

    private void ExecuteOriginalDefinition(string id, int grade)
    {
        using var f = new TemporarySkillRuntimeFixture();
        f.Actor.TemporarySkills.Observe(id, grade, 0, 4);
        string suffix = id.Substring("mage_".Length);
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("copy_" + suffix), f.Actor))) { }
        var entry = f.TemporaryEntry(id);
        _test.Eq(entry.SkillLevel, grade, "Observed complete grade is retained.");
        if (id == "mage_dispel_magic") ApplyBlur(f);
        BattleCommand command = Cast(f, entry, id);
        int slots = id == "mage_arcane_missile" ? 3 : 1;
        var costs = SkillEffectiveCombatDefinition.BuildUncached(f.Skills[id], grade).GetResourceCostsForTargetSlots(slots);
        int expectedMp = (int)(((long)costs.MpCost * 80 + 99) / 100);
        int mp = f.Actor.GetCurrentMp(), stamina = f.Actor.GetCurrentStamina();
        int hp = f.Target.GetCurrentHp();
        _test.True(f.Runtime.PreviewCommand(command).allowed, "Every approved original shape has a canonical legal preview.");
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 1, "Catalog preview does not consume page.");
        using (f.Execute(command)) { }
        _test.Eq(f.Actor.GetCurrentMp(), mp - expectedMp, $"{id}/{grade}: original grade and aggregate-slot MP are charged once.");
        _test.Eq(f.Actor.GetCurrentStamina(), stamina - costs.StaminaCost, $"{id}/{grade}: original slot stamina is preserved.");
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "Catalog cast consumes one page.");
        _test.False(f.Actor.KnowsActiveSkill(id), "Catalog cast never permanently teaches its skill.");
        if (id == "mage_blink") _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(3, 4), "Blink executes canonical relocation.");
        if (id == "mage_blur") _test.True(f.Actor.HasStatusEffect("blurred_form"), "Blur retains native protective status.");
        if (id == "mage_dispel_magic") _test.False(f.Target.HasStatusEffect("blurred_form"), "Dispel retains actual status removal.");
        if (id == "mage_cinder_bolt" || id == "mage_arcane_missile" || id == "mage_crystal_pike")
            _test.True(f.Target.GetCurrentHp() < hp, $"{id}/{grade}: original offensive effect actually resolves.");
        if (id == "mage_cinder_bolt" && grade >= 3)
        {
            var burning = f.Target.GetStatusEffect("burning");
            _test.True(burning != null, $"{id}/{grade}: Cinder retains its native delayed burning.");
            _test.False(burning?.HasEligibleProgression ?? true, $"{id}/{grade}: delayed reproduction remains ineligible for mastery.");
        }
        if (id == "mage_crystal_pike" && grade >= 3)
            _test.True(f.Target.HasStatusEffect("marked"), "Ground spell retains its secondary mark.");
    }

    private static BattleCommand Cast(TemporarySkillRuntimeFixture f, BattleAvailableSkillEntry entry, string id)
    {
        if (id is "mage_crystal_pike" or "mage_blink")
        {
            var coord = id == "mage_blink" ? new Vector2I(3, 4) : f.Target.GetAnchorCoord();
            var result = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = f.Actor.unit_id,
                skill_id = entry.EntryRef.SkillId, skill_entry_id = entry.EntryRef.SkillEntryId, target_coord = coord };
            result.AddTargetCoord(coord);
            return result;
        }
        var command = f.UnitCommand(f.Actor, entry, id == "mage_blur" ? f.Actor : f.Target);
        if (id == "mage_arcane_missile")
        {
            command.target_unit_id = "";
            command.SetTargetUnitIds(new[] { f.Target.unit_id, f.Target.unit_id, f.Target.unit_id });
        }
        return command;
    }

    private static void ApplyBlur(TemporarySkillRuntimeFixture f)
    {
        var effect = f.Skills["mage_blur"].CombatProfile.EffectDefinitions.First(e => e.IsUnlockedAtSkillLevel(5));
        f.Resolver.ResolveEffects(f.Target, f.Target, new[] { effect }, DamageResolutionContext.ForSkill("mage_blur"));
    }

    private void ReproducedDispelBreaksTypedVioletLayer()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_dispel_magic"), f.Actor))) { }
        ApplyBlur(f);
        var layer = new BattleBarrierLayerState { LayerId = "violet", DisplayName = "Violet", Order = 1 };
        layer.SetBlockedCategories(new StringName[] { "spell", "antimagic", "magic" });
        var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "temporary-violet", ProfileId = "fixture",
            DisplayName = "Typed violet", SourceUnitId = f.Target.unit_id, SourceSkillId = "fixture",
            AnchorCoord = f.Target.GetAnchorCoord(), RadiusCells = 1, AreaPattern = "diamond", RemainingTu = 500 };
        barrier.SetLayers(new[] { layer });
        f.State.LayeredBarrierStore.Put(barrier.BarrierInstanceId, barrier);
        var command = Cast(f, f.TemporaryEntry("mage_dispel_magic"), "mage_dispel_magic");
        _test.True(f.Runtime.PreviewCommand(command).allowed, "Reproduced dispel may target across a violet boundary.");
        f.State.LayeredBarrierStore.TryGet(barrier.BarrierInstanceId, out var before);
        _test.False(before.Layers[0].Broken, "Preview never breaks the real layer.");
        using (f.Execute(command)) { }
        f.State.LayeredBarrierStore.TryGet(barrier.BarrierInstanceId, out var after);
        _test.True(after == null || after.Layers[0].Broken, "The typed payload breaks violet without any skill-ID breaker entry.");
        _test.True(f.Target.HasStatusEffect("blurred_form"), "Breaking a boundary consumes this crossing effect before inner target dispel.");
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "A blocked breaker still consumes its paid page.");
    }
}
