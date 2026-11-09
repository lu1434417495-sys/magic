using System;
using Godot;

public partial class run_equipment_ritual_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestPreparationIsBoundedAndConsumedBeforeHit();
            TestFrozenCostAndIdempotentEnd();
            TestScarSurvivesCloneAndStrictSave();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment ritual regression"));
    }

    private static EquipmentRitualProfileDefinition Profile() => new()
    {
        EndSaveAbility = "constitution", EndSaveDc = 15, HpMaxPenalty = 10,
        PreparationDurationTu = 80, PreparationMaxUses = 3, PreparationCooldownTu = 60,
        PreparationDiceCount = 3, PreparationDiceSides = 6, PreparationDamageTag = "psychic",
        UnderwaterBreathing = true,
    };

    private void TestPreparationIsBoundedAndConsumedBeforeHit()
    {
        var ritual = new BattleEquipmentRitualState
        { Phase = BattleEquipmentRitualPhase.Active, ExpiresAtTu = 300, Profile = Profile() };
        _test.True(BattleEquipmentRitualRules.TryPrepare(ritual, 0), "First insight consumption grants a preparation.");
        _test.True(!BattleEquipmentRitualRules.TryPrepare(ritual, 60), "An existing preparation is never replaced or extended.");
        _test.Eq(ritual.PreparationsGranted, 1, "An occupied preparation slot consumes no authorization.");
        _test.Eq(ritual.PreparationExpiresAtTu, 80, "Repeated insight cannot extend expiry.");
        var clone = ritual.Clone();
        _test.True(BattleEquipmentRitualRules.ConsumePreparation(clone, 79) != null, "A committed attack consumes preparation before its hit result.");
        _test.True(!clone.HasPreparation(79), "A miss cannot retain preparation.");
        _test.True(ritual.HasPreparation(79), "A detached attack cannot consume the real preparation.");
        _test.True(BattleEquipmentRitualRules.ConsumePreparation(ritual, 80) == null, "Exact expiry cannot add damage.");
        _test.True(BattleEquipmentRitualRules.TryPrepare(ritual, 80), "Expired preparation can be replaced using the next authorization.");
        BattleEquipmentRitualRules.ConsumePreparation(ritual, 81);
        _test.True(!BattleEquipmentRitualRules.TryPrepare(ritual, 139), "Cooldown is measured from grant.");
        _test.True(BattleEquipmentRitualRules.TryPrepare(ritual, 140), "The third authorization opens at the exact cooldown boundary.");
        BattleEquipmentRitualRules.ConsumePreparation(ritual, 141);
        _test.True(!BattleEquipmentRitualRules.TryPrepare(ritual, 200), "One ritual cannot exceed its three authorizations.");
        _test.True(!ritual.IsActive(300), "Absolute expiry wins over a new action at 300 TU.");
    }

    private void TestFrozenCostAndIdempotentEnd()
    {
        var state = new BattleState();
        using var batch = new BattleEventBatch();
        var owner = Unit("owner");
        var summon = Unit("summon");
        state.SetUnit(owner); state.SetUnit(summon);
        int removed = 0;
        var runtime = new BattleEquipmentRitualRuntime(state, null,
            (unit, batch, text) => { removed++; unit.MarkDead(); },
            (_, _, _) => true);
        var source = new BattleEquipmentAbilitySourceReadView(new BattleEquipmentAbilitySourceState
            { SourceEquipmentInstanceId = "badge-instance" });
        var binding = new EquipmentAbilityBindingDefinition { BindingId = "ritual-binding" };
        _test.True(runtime.Begin(owner, summon, source, binding, Profile(), 300, 19), "A successful summon starts one ritual.");
        owner.attribute_snapshot.SetValue("constitution", 40);
        owner.attribute_snapshot.SetValue("constitution_modifier", 15);
        _test.True(runtime.End(owner, batch, BattleSaveContext.WithSaveRollOverride(10)), "The first end settles the ritual.");
        _test.Eq(owner.PersistentHpMaxPenalty, 10, "End uses the original constitution context rather than a later buff.");
        _test.Eq(owner.attribute_snapshot.GetValue("hp_max"), 90, "Scar reduces HP maximum once.");
        _test.Eq(owner.GetCurrentHp(), 90, "Scar only clamps current HP downward.");
        _test.True(!runtime.End(owner, batch, BattleSaveContext.WithSaveRollOverride(1)), "Repeated ending producer is idempotent.");
        _test.Eq(removed, 1, "The same summon is removed once.");
        _test.Eq(owner.EquipmentRitualState.Phase, BattleEquipmentRitualPhase.Settled, "The terminal token remains settled.");
    }

    private void TestScarSurvivesCloneAndStrictSave()
    {
        var progress = new UnitProgress { unit_id = "scar", display_name = "Scar", PersistentHpMaxPenalty = 10 };
        progress.unit_base_attributes.SetAttributeValue("hp_max", 100);
        _test.Eq(progress.DuplicateState().PersistentHpMaxPenalty, 10, "Party transaction clone retains character scar.");
        using var wire = progress.ToDictionary();
        var restored = UnitProgress.FromDictionary(wire, out var reason);
        _test.True(restored != null, "The current strict progression payload round trips: " + reason);
        _test.Eq(restored?.PersistentHpMaxPenalty ?? -1, 10, "Save/load preserves the character-owned penalty.");
        var party = new PartyState();
        party.SetMemberState(new PartyMemberState { member_id = "scar", display_name = "Scar", progression = progress });
        using (var partyLease = party.ToDictionaryLease("ritual_scar_plain_save"))
        using (var members = partyLease.Value["member_states"].AsGodotDictionary())
        using (var member = members["scar"].AsGodotDictionary())
        using (var savedProgress = member["progression"].AsGodotDictionary())
        {
            var fromPartySnapshot = UnitProgress.FromDictionary(savedProgress, out var partyReason);
            _test.True(fromPartySnapshot != null, "The actual party plain save producer matches the strict progression schema: " + partyReason);
            _test.Eq(fromPartySnapshot?.PersistentHpMaxPenalty ?? -1, 10, "The party save producer preserves the nonzero scar.");
        }
        var service = new AttributeService(); service.Setup(progress);
        _test.Eq(service.GetSnapshot().GetValue("hp_max"), 90, "World attributes include the scar.");
        progress.PersistentHpMaxPenalty = 0;
        service.Setup(progress);
        _test.Eq(service.GetSnapshot().GetValue("hp_max"), 100, "Removing scar restores capacity without granting current HP.");
        wire.Remove("persistent_hp_max_penalty");
        _test.True(UnitProgress.FromDictionary(wire) == null, "Missing current-schema penalty field fails closed.");
        _test.Eq(BattleEquipmentRitualRules.ApplyHpMaxPenalty(5, 10), 1, "Scar never lowers HP maximum below one.");
    }

    private static BattleUnitState Unit(string id)
    {
        var unit = new BattleUnitState { unit_id = id };
        unit.attribute_snapshot.SetValue("hp_max", 100);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("constitution_modifier", 0);
        unit.SetCombatResources(100, 0, 0, 0, 2, 4);
        return unit;
    }
}
