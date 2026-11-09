using System;
using System.Linq;
using Godot;

public partial class run_bounty_hunter_resource_refresh_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using var fixture = new BountyHunterRuntimeFixture();
            var unit = fixture.Source;
            var first = unit.GetEquipmentView().GetEquippedInstance("ring_1").DuplicateState();
            var second = unit.GetEquipmentView().GetEquippedInstance("ring_2").DuplicateState();
            int fullMax = unit.attribute_snapshot.GetValue("stamina_max");
            unit.SetCurrentStamina(fullMax);
            Change(fixture, "ring_1", first, false);
            _test.Eq(unit.attribute_snapshot.GetValue("stamina_max"), fullMax - 10, "first formal unequip removes 10 max stamina");
            _test.Eq(unit.GetCurrentStamina(), fullMax - 10, "first unequip clamps current stamina to its new cap");
            Change(fixture, "ring_2", second, false);
            int baseMax = unit.attribute_snapshot.GetValue("stamina_max");
            _test.Eq(baseMax, fullMax - 20, "both formal unequips remove exactly 20 max stamina");
            _test.Eq(unit.GetCurrentStamina(), baseMax, "second unequip clamps current stamina again");
            Change(fixture, "ring_1", first, true);
            _test.Eq(unit.attribute_snapshot.GetValue("stamina_max"), baseMax + 10, "equipping first ring restores its max bonus");
            _test.Eq(unit.GetCurrentStamina(), baseMax, "equipping first ring does not restore current stamina");
            Change(fixture, "ring_2", second, true);
            _test.Eq(unit.attribute_snapshot.GetValue("stamina_max"), baseMax + 20, "equipping both rings restores 20 max stamina");
            _test.Eq(unit.GetCurrentStamina(), baseMax, "equipping both rings does not restore current stamina");
            AssertControlSourceLifecycle();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Bounty Hunter equipment resource refresh regression"));
    }
    private void AssertControlSourceLifecycle()
    {
        foreach ((string slot, string skillId) in new[]
        {
            ("hands", "equipment_bounty_hunter_rope"),
            ("cloak", "equipment_bounty_hunter_net"),
            ("special_trinket", "equipment_bounty_hunter_manacles"),
        })
        {
            using var fixture = new BountyHunterRuntimeFixture();
            var source = fixture.Source;
            var target = fixture.Prey;
            var effect = fixture.Skills[skillId].CombatProfile.EffectDefinitions.Single();
            var context = DamageResolutionContext.ForSkill(skillId).WithBattleState(fixture.State)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithSaveRollOverrides(new[] { 1 });
            var applied = fixture.Runtime.GetDamageResolver().ResolveEffects(source, target, new[] { effect }, context);
            var status = target.GetStatusEffect("rooted");
            string saves = string.Join(" | ", (applied.SaveResults ?? Array.Empty<SaveResolutionResult>())
                .Select(save => $"dc={save.Dc},roll={save.NaturalRoll},success={save.Success},immune={save.Immune}"));
            var identity = BattleStatusSourceIdentity.Skill(source.unit_id, skillId);
            _test.True(status?.GetSourceContributionTyped(identity) != null,
                $"{skillId} must create the formal attributed rooted contribution; status={status != null}; saves={saves}; source={source.unit_id}");
            _test.True(status?.GetSourceContributionTyped(identity)?.DispellableHarmful == true,
                $"{skillId} contribution must be cleansable");
            var item = source.GetEquipmentView().GetEquippedInstance(slot).DuplicateState();
            Change(fixture, slot, item, false);
            _test.True(target.GetStatusEffect("rooted")?.GetSourceContributionTyped(identity) != null,
                $"{skillId} rooted contribution must survive unequipping its source");
            source.MarkDead();
            using (var batch = new BattleEventBatch())
                fixture.Runtime._clear_defeated_unit(source, batch);
            _test.True(target.GetStatusEffect("rooted")?.GetSourceContributionTyped(identity) != null,
                $"{skillId} rooted contribution must survive source death");
            var cleanse = TestSkillDefinitionProjection.BuildEffect("cleanse_harmful");
            fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Ally, target,
                new[] { cleanse }, DamageResolutionContext.Empty());
            _test.False(target.HasStatusEffect("rooted"), $"{skillId} rooted must be removable by harmful cleanse");
        }
    }

    private void Change(BountyHunterRuntimeFixture fixture, StringName slot, EquipmentInstanceState item, bool equip)
    {
        var member = fixture.Runtime.GetCharacterGatewayTyped().GetPartyState()
            .GetMemberState(fixture.Source.source_member_id);
        member.progression.unit_base_attributes.custom_stats[PartyWarehouseService.StorageSpaceAttributeId] = 100;
        fixture.Source.SetCurrentAp(4);
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.active_unit_id = fixture.Source.unit_id;
        var command = new BattleCommand
        {
            command_type = BattleTypedNames.ToStringName(BattleCommandKind.ChangeEquipment),
            unit_id = fixture.Source.unit_id,
            target_unit_id = fixture.Source.unit_id,
            equipment_operation = BattleTypedNames.ToStringName(equip ? BattleEquipmentOperationKind.Equip : BattleEquipmentOperationKind.Unequip),
            equipment_slot_id = slot,
            equipment_instance_id = item.instance_id,
            equipment_item_id = equip ? item.item_id : "",
            equipment_instance = equip ? item.DuplicateState() : null,
        };
        using var batch = fixture.Runtime.IssueCommand(command);
        var expected = equip ? item.instance_id : new StringName("");
        var actual = fixture.Source.GetEquipmentView().GetEquippedInstanceId(slot);
        string reports = string.Join(" | ", batch.ReportEntriesTyped.Select(entry =>
            string.Join(", ", entry.Select(pair => $"{pair.Key}={pair.Value}"))));
        _test.Eq(actual, expected,
            $"formal {(equip ? "equip" : "unequip")} must succeed for {slot}; logs={string.Join(" | ", batch.LogLinesTyped)}; reports={reports}");
    }
}
