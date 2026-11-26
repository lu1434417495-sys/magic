using System;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_equipment_preview_projection_contract_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestCommandPreviewProjectsActionSpecificFacts();
        }
        catch (Exception exception)
        {
            _test.Fail($"Equipment preview projection threw: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Equipment preview projection contract regression"));
        }
    }

    private void TestCommandPreviewProjectsActionSpecificFacts()
    {
        var action = new BattleEquipmentAbilityActionPreviewResult
        {
            BindingId = "equipment_binding",
            ActionId = "equipment_action",
            ActionKind = "prepare",
            TriggerSkillId = "spell",
            TriggerProbabilityBasisPoints = 6250,
            Applied = true,
            Conditional = true,
            MpRecovery = 3,
            TemporarySkillGrant = new BattleTemporarySkillGrant
            {
                SkillId = "observed_spell", SkillLevel = 2, RemainingUses = 1, ExpiresAtTu = 50,
                Kind = EquipmentTemporarySkillActionKind.Copy,
            },
            HealingArea = new BattleEquipmentHealingAreaPreview(
                new Vector2I(2, 3), 2, 25, 5, new[] { new BattleEquipmentHealingGrantPreview("ally", 3, 3) }
            ),
        };
        var preview = new BattlePreview();
        preview.SetEquipmentAbilityPreview(new BattleEquipmentAbilityCommandPreviewResult
        {
            SourceUnitId = "source",
            Triggered = true,
            Actions = new[] { action, new BattleEquipmentAbilityActionPreviewResult { ActionId = "spend" } },
        });
        using var lease = BattlePreviewProjection.BuildLease(preview);
        using GDictionary summary = lease.Value["equipment_ability_preview"].AsGodotDictionary();
        using GArray actions = summary["actions"].AsGodotArray();
        _test.True(summary["triggered"].AsBool(), "The projection marks a triggered command preview.");
        _test.Eq(summary["source_unit_id"].AsStringName().ToString(), "source", "The projection keeps the source unit.");
        _test.Eq(actions.Count, 2, "Action details stay in command order.");
        using GDictionary first = actions[0].AsGodotDictionary();
        _test.Eq(first["trigger_probability_basis_points"].AsInt32(), 6250, "A conditional action retains its trigger chance.");
        _test.Eq(first["mp_recovery"].AsInt32(), 3, "MP recovery belongs to the action that changes it.");
        using GDictionary skill = first["temporary_skill_grant"].AsGodotDictionary();
        _test.Eq(skill["skill_id"].AsStringName().ToString(), "observed_spell", "The temporary grant names its observed skill.");
        _test.Eq(skill["remaining_uses"].AsInt32(), 1, "The grant displays remaining uses.");
        using GDictionary healingArea = first["healing_area"].AsGodotDictionary();
        _test.Eq(healingArea["center"].AsVector2I(), new Vector2I(2, 3), "The heal area retains its center.");

        using GDictionary second = actions[1].AsGodotDictionary();
        using GDictionary noSkill = second["temporary_skill_grant"].AsGodotDictionary();
        _test.Eq(noSkill.Count, 0, "Actions with no grant do not borrow a neighboring grant.");
        _test.False(second.ContainsKey("healing_area"), "Actions with no area omit the optional section.");
    }
}
