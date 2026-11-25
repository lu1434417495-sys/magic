using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_gear_set_battle_usage_summary_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade facade = null;
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            facade = new GameRuntimeFacade();
            facade.Setup(session);
            foreach (string setId in new[]
            {
                "blood_knight_set", "death_reaper_set", "frost_warden_set",
                "iron_bulwark_set", "shadow_assassin_set", "storm_walker_set",
            })
                TestBattleUsageProjection(content, facade, setId);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            try
            {
                facade?.SetRuntimeBattleState(null);
                facade?.Dispose();
                session?.Dispose();
            }
            catch (Exception cleanupException)
            {
                _test.Fail($"Gear-set summary fixture cleanup failed: {cleanupException}");
            }
            RequestTestExit(_test.Finish("Gear set battle usage summary regression"));
        }
    }

    private void TestBattleUsageProjection(
        ContentSnapshot content,
        GameRuntimeFacade facade,
        StringName setId
    )
    {
        var equipment = new EquipmentState();
        foreach (StringName itemId in content.GearSets[setId].MemberItemIds)
        {
            ItemDefinition item = content.Items[itemId];
            var instance = EquipmentInstanceState.CreateInstance(itemId, $"summary:{itemId}");
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            equipment.SetEquippedEntry(item.EquipmentSlotIds[0], itemId, item.GetEquipmentSlotIdsTyped(), instance);
        }
        BattleUnitState wearer = BattleTestFixture.BuildUnit("summary_wearer", "player", new(1, 1));
        wearer.source_member_id = "summary_member";
        wearer.SetEquipmentView(equipment);
        BattleUnitState enemy = BattleTestFixture.BuildUnit("summary_enemy", "enemy", new(3, 1));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "gear_set_usage_summary", new(5, 4), new[] { wearer }, new[] { enemy });
        facade.SetRuntimeBattleState(fixture.State);
        fixture.State.active_unit_id = wearer.unit_id;
        GearSetEvaluationSnapshot evaluation = GearSetEvaluationService.Evaluate(equipment, content.Items, content.GearSets);
        IReadOnlyList<GearSetGrantedActionSummary> initial = Project(fixture.State);
        var limited = initial.Where(action => action.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle).ToArray();
        _test.True(limited.Length > 0, $"{setId}: production set must expose a per-battle grant.");

        var context = new SnapshotTestRuntime
        {
            BattleState = fixture.State, BattleRuntime = fixture.Runtime,
            ItemDefinitions = content.Items, GearSetDefinitions = content.GearSets,
            EquipmentAbilityBindings = content.EquipmentAbilityBindings,
            TraitDefinitions = content.Traits, SkillDefinitions = content.Skills,
        };
        using var hud = new BattleHudAdapter();
        hud.SetupRuntimeContext(context);
        foreach (GearSetGrantedActionSummary action in limited)
        {
            EquipmentGrantedActionDefinition grant = content.EquipmentAbilityBindings.Values
                .SelectMany(binding => binding.GrantedActions)
                .First(candidate => candidate.GrantedActionId == action.GrantedActionId);
            GearSetDerivedTraitInstance source = evaluation.DerivedTraitInstances.First(derived =>
                derived.GearSetId == action.GearSetId && derived.ThresholdId == action.ThresholdId);
            StringName usageId = EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(grant);
            BattleEquipmentUsageOwnerKey owner = grant.UsageOwnerKind
                == EquipmentAbilityUsageOwnerKind.GearSetBattle
                ? BattleEquipmentUsageOwnerKey.GearSetBattle(wearer.unit_id, action.GearSetId)
                : BattleEquipmentUsageOwnerKey.EquipmentInstance(source.SourceEquipmentInstanceId);
            _test.True(owner.IsValid,
                $"{setId}: each per-battle granted action must resolve a live usage owner.");
            _test.Eq(action.RemainingUses, action.MaxUsesPerPeriod, $"{setId}: fresh battle allowance.");
            for (int used = 1; used <= action.MaxUsesPerPeriod; used++)
            {
                _test.True(fixture.State.TryCommitEquipmentPeriodUse(
                    owner, usageId, action.MaxUsesPerPeriod, 0, 0),
                    "Commit usage through the projected battle owner.");
                GearSetGrantedActionSummary current = Project(fixture.State).First(value => value.GrantedActionId == action.GrantedActionId);
                int remaining = action.MaxUsesPerPeriod - used;
                _test.Eq(current.RemainingUses, remaining, $"{setId}: projection must reflect committed consumption.");
                _test.Eq(current.IsAvailable, remaining > 0, $"{setId}: exhausted grant must be disabled.");
                _test.Eq(current.DisabledReason, remaining == 0 ? GearSetGrantedActionProjection.UsageExhaustedReason : new StringName(""),
                    $"{setId}: stable exhaustion reason.");
                BattleHudSnapshot snapshot = hud.BuildSnapshot(fixture.State, wearer.GetAnchorCoord(), "", "", "",
                    Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "", "", null);
                BattleHudGearSetGrantedActionSnapshot hudAction = snapshot.GearSetSummaries
                    .Single(set => set.GearSetId == setId.ToString()).GrantedActions
                    .Single(value => value.GrantedActionId == action.GrantedActionId.ToString());
                _test.Eq(hudAction.RemainingUses, remaining, $"{setId}: HUD must use the same battle ledger.");
                _test.Eq(hudAction.IsAvailable, remaining > 0, $"{setId}: HUD exhaustion state.");
                IReadOnlyList<GearSetGrantedActionSummary> characterInfoProjection =
                    ((IGameRuntimeCharacterInfoQuery)facade).BuildGearSetGrantedActionSummaries(
                        wearer.source_member_id,
                        wearer.GetEquipmentView(),
                        evaluation
                    );
                GearSetGrantedActionSummary characterInfoAction = characterInfoProjection.First(value =>
                    value.GrantedActionId == action.GrantedActionId);
                _test.Eq(characterInfoAction.RemainingUses, remaining,
                    $"{setId}: facade character-info query must use the battle ledger.");
                _test.True(GameRuntimeCharacterInfoBuilder.BuildGearSetEntries(evaluation, characterInfoProjection)
                    .Any(entry => entry.Tooltip.Contains($"本场战斗剩余 {remaining}/{action.MaxUsesPerPeriod} 次")),
                    $"{setId}: character details must show the consumed allowance.");
            }
            _test.False(fixture.State.TryCommitEquipmentPeriodUse(owner, usageId, action.MaxUsesPerPeriod, 0, 0),
                "Reading summaries must not reset the exhausted ledger.");
            _test.Eq(Project(null).First(value => value.GrantedActionId == action.GrantedActionId).RemainingUses,
                action.MaxUsesPerPeriod, "World view describes a fresh battle, independently of the previous battle.");
        }

        IReadOnlyList<GearSetGrantedActionSummary> Project(BattleState state) => GearSetGrantedActionProjection.Build(
            evaluation, equipment, content.EquipmentAbilityBindings, content.Traits, content.Items, content.Skills, 0, state,
            wearer.unit_id);
    }
}
