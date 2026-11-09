using System;
using System.Linq;
using Godot;

public partial class run_prepared_spell_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        Check("known spell affordability and allowance", KnownSpell);
        Check("reproduced spell transaction", ReproducedSpell);
        Check("ordered target total", OrderedTargetCost);
        Check("two independent options", IndependentOptions);
        RequestTestExit(_test.Finish("Prepared spell production runtime regression"));
    }

    private void Check(string name, Action action)
    {
        try { action(); } catch (Exception e) { _test.Fail(name + ": " + e); }
    }

    private static BattleCommand Known(TemporarySkillRuntimeFixture f, string id, BattleUnitState target, int level = 5)
    {
        f.Actor.AddKnownActiveSkill(id);
        f.Actor.SetKnownSkillLevelTyped(id, level);
        return f.UnitCommand(f.Actor, f.Entries().Single(e => e.EntryRef.SkillId == id
            && e.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill), target);
    }

    private static string Preparation(TemporarySkillRuntimeFixture f, string id) =>
        BattleEquipmentSpellOptionRules.Query(f.Runtime.GetEquipmentAbilityRuntimeService(), f.Actor,
            f.Skills[id], f.Skills[id].CombatProfile.EffectDefinitions, 0).Prepared.ModifierId.ToString();

    private void KnownSpell()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var command = Known(f, "mage_blur", f.Actor);
        f.Actor.SetCurrentMp(20);
        var noPreparation = f.Runtime.PreviewCommand(command);
        try { _test.False(noPreparation.allowed, "20 MP cannot pay normal 40 MP after set reduction"); }
        finally { BattleRuntimeModule.DisposeBattlePreview(noPreparation); }
        command.equipment_prepared_spell_modifier_id = Preparation(f, "mage_blur");
        var prepared = f.Runtime.PreviewCommand(command);
        try { _test.True(prepared.allowed, "20 MP can pay the selected half-cost spell"); }
        finally { BattleRuntimeModule.DisposeBattlePreview(prepared); }
        _test.Eq(f.Actor.GetCurrentMp(), 20, "preview preserves MP");
        using (f.Execute(command)) { }
        _test.Eq(f.Actor.GetCurrentMp(), 0, "normal 50 MP becomes 40 then 20 exactly once");
        _test.Eq(f.Actor.GetCurrentAp(), 3, "preparation does not discount AP");
        _test.Eq(f.Actor.GetCooldownTyped("mage_blur"), 160, "preparation does not discount cooldown");
        _test.Eq(BattleEquipmentSpellOptionRules.Query(f.Runtime.GetEquipmentAbilityRuntimeService(), f.Actor,
            f.Skills["mage_blur"], null, 0).Prepared.RemainingUses, 1, "one completed cost transaction consumes one allowance");
        f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
        f.Prime(); f.Actor.SetCurrentMp(20); f.Actor.SetCooldownTyped("mage_blur", 0);
        // This fixture's known spell was injected only on the battle actor; equipment
        // refresh rebuilds that projection from its intentionally untrained member.
        command = Known(f, "mage_blur", f.Actor);
        f.Actor.UnlockCombatResource("mp");
        command.equipment_prepared_spell_modifier_id = Preparation(f, "mage_blur");
        using (f.Execute(command)) { }
        f.Prime(); f.Actor.SetCurrentMp(100); f.Actor.SetCooldownTyped("mage_blur", 0);
        var exhausted = f.Runtime.PreviewCommand(command);
        try { _test.False(exhausted.allowed, "third requested preparation fails after projection refresh"); }
        finally { BattleRuntimeModule.DisposeBattlePreview(exhausted); }
        using (f.Runtime.IssueCommand(command)) { }
        _test.Eq(f.Actor.GetCurrentMp(), 100, "invalid third option spends no MP");
        _test.Eq(f.Actor.GetCurrentAp(), 4, "invalid third option spends no AP");
    }

    private void ReproducedSpell()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using (f.Execute(f.UnitCommand(f.Actor, f.EquipmentEntry("study_blur"), f.Actor))) { }
        var command = f.UnitCommand(f.Actor, f.TemporaryEntry("mage_blur"), f.Actor);
        command.equipment_prepared_spell_modifier_id = Preparation(f, "mage_blur");
        f.Actor.SetCurrentMp(19);
        var rejected = f.Runtime.PreviewCommand(command);
        try { _test.False(rejected.allowed, "19 MP cannot pay the frozen level-five page"); }
        finally { BattleRuntimeModule.DisposeBattlePreview(rejected); }
        using (f.Runtime.IssueCommand(command)) { }
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 1, "unaffordable command preserves page");
        _test.Eq(BattleEquipmentSpellOptionRules.Query(f.Runtime.GetEquipmentAbilityRuntimeService(), f.Actor,
            f.Skills["mage_blur"], null, 0).Prepared.RemainingUses, 2, "unaffordable command preserves preparation");
        f.Actor.SetCurrentMp(20);
        using (f.Execute(command)) { }
        _test.Eq(f.Actor.GetCurrentMp(), 0, "reproduction receives the same discounts");
        _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "page consumed with costs");
        _test.False(f.Actor.KnowsActiveSkill("mage_blur"), "temporary cast does not permanently teach");
        _test.False(f.Actor.GetStatusEffect("blurred_form")?.HasEligibleProgression ?? true,
            "discounted protection remains ineligible for delayed growth");
    }

    private void OrderedTargetCost()
    {
        using var f = new TemporarySkillRuntimeFixture();
        var command = Known(f, "mage_arcane_missile", f.Target);
        command.target_unit_id = "";
        command.AddTargetUnitId(f.Target.unit_id);
        command.AddTargetUnitId(f.Target.unit_id);
        command.equipment_prepared_spell_modifier_id = Preparation(f, "mage_arcane_missile");
        int mpBefore = f.Actor.GetCurrentMp(), staminaBefore = f.Actor.GetCurrentStamina();
        var raw = BattleTargetSlotCostRules.Resolve(f.Skills["mage_arcane_missile"].CombatProfile, 5, 3);
        int normal = (raw.MpCost * 80 + 99) / 100;
        using (f.Execute(command)) { }
        _test.Eq(f.Actor.GetCurrentMp(), mpBefore - (normal + 1) / 2,
            "ordered slots aggregate before one preparation rounding");
        _test.Eq(f.Actor.GetCurrentStamina(), staminaBefore - raw.StaminaCost,
            "slot stamina receives no preparation discount");
    }

    private void IndependentOptions()
    {
        var modifier = new EquipmentSpellModifierDefinition { ModifierId = "prepared", PreparedMpCostReductionPercent = 50 };
        var cast = new BattleEquipmentSpellCast { IsSpell = true, PreparedModifierId = "prepared",
            OptionalModifierId = "fire_bonus", Sources = new[] { new BattleEquipmentSpellSource(modifier, "b", "i", "i", "set") } };
        _test.Eq(cast.MpCost(11), 6, "odd cost rounds up once");
        _test.Eq(cast.MpCost(0), 0, "zero cost remains zero");
        _test.Eq(cast.Clone().PreparedModifierId, new StringName("prepared"), "prepared option survives pending clone");
        _test.Eq(cast.Clone().OptionalModifierId, new StringName("fire_bonus"), "damage option survives independently");
    }
}
