using System;
using System.Linq;
using Godot;

public partial class run_prepared_spell_hud_cost_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade facade = null;
        BattleState state = null;
        try
        {
            using var source = new TemporarySkillRuntimeFixture();
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            facade = new GameRuntimeFacade();
            facade.Setup(session);
            var runtime = facade.GetBattleRuntime();
            runtime.setup(skill_definitions: source.Skills, item_defs: source.Snapshot.Items,
                trait_defs: source.Snapshot.Traits, equipment_ability_bindings: source.Bindings);
            var actor = source.Actor.DuplicateForPreview();
            actor.source_member_id = "";
            actor.AddKnownActiveSkill("mage_blur");
            actor.SetKnownSkillLevelTyped("mage_blur", 5);
            actor.SetCurrentMp(20);
            state = BattleTestFixture.BuildFlatState("prepared_hud_cost", new(8, 8));
            BattleTestFixture.InstallUnits(state, new[] { actor }, Array.Empty<BattleUnitState>());
            state.active_unit_id = actor.unit_id;
            runtime.SetupStateForTests(state);
            var availability = new BattleSkillAvailabilityService(null, source.Skills, source.Bindings, source.Snapshot.Items);
            var entry = availability.BuildView(new BattleSkillAvailabilityQuery
            {
                User = actor, BattleState = state, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                IncludeKnownSkills = true, IncludeEquipmentSkills = true,
            }).SkillEntries.Single(e => e.EntryRef.SkillId == "mage_blur" && e.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill);
            IBattleHudContext context = facade;
            _test.Eq(context.GetBattleSkillEntryCastBlockMessage(actor, entry), "",
                "A skill slot stays selectable when only the canonical prepared cost is affordable.");
            actor.SetCurrentMp(19);
            _test.True(context.GetBattleSkillEntryCastBlockMessage(actor, entry) != "",
                "One MP below the prepared cost remains blocked.");
            actor.SetCurrentMp(20);
            facade._selected_battle_skill_id = entry.EntryRef.SkillId;
            facade._selected_battle_skill_entry_id = entry.EntryRef.SkillEntryId;
            string modifier = BattleEquipmentSpellOptionRules.Query(runtime.GetEquipmentAbilityRuntimeService(), actor,
                entry.SkillDefinition, null, 0).Prepared.ModifierId.ToString();
            var port = (IGameRuntimeBattleSelectionPort)facade;
            port.SetSelectedPreparedSpellModifierId(modifier);
            using var hud = new BattleHudAdapter();
            hud.SetupRuntimeContext(context);
            BattleHudSkillSlotSnapshot Slot() => hud.BuildSnapshot(state, actor.GetAnchorCoord(), "mage_blur", "", "",
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "", null,
                entry.EntryRef.SkillEntryId).SkillSlots.Single(s => s.SkillEntryId == entry.EntryRef.SkillEntryId);
            var selected = Slot();
            _test.False(selected.IsDisabled, "The production HUD entry gate uses prepared affordability.");
            _test.Eq(selected.Tooltip.Costs.MpCost, 20, "The selected checkbox reaches the production tooltip's canonical cost.");
            port.SetSelectedPreparedSpellModifierId("");
            _test.Eq(Slot().Tooltip.Costs.MpCost, 40, "Clearing the checkbox restores the ordinary tooltip price.");
            _test.Eq(actor.GetCurrentMp(), 20, "HUD construction never pays MP.");
            _test.Eq(BattleEquipmentSpellOptionRules.Query(runtime.GetEquipmentAbilityRuntimeService(), actor,
                entry.SkillDefinition, null, 0).Prepared.RemainingUses, 2, "HUD construction never consumes preparation.");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally
        {
            facade?.Dispose();
            BattleTestFixture.DisposeBattleState(state);
            session?.Dispose();
        }
        RequestTestExit(_test.Finish("Prepared spell HUD costs regression"));
    }
}
