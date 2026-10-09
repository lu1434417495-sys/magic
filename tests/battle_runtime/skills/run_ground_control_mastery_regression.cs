using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_ground_control_mastery_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var frost = TestSkillDefinitionProjection.LoadSkillDefinition("mage_rime_burst");
            var sand = TestSkillDefinitionProjection.LoadSkillDefinition("mage_sandstorm");
            CheckDirectDamageExcluded(frost, sand);
            CheckRuntimeGrantsAndActivations(frost, sand);
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Ground control mastery regression"));
    }
    private void CheckDirectDamageExcluded(params SkillDefinition[] skills)
    {
        using var mastery = new BattleSkillMasteryService();
        var source = Unit("source", "player", Vector2I.Zero, skills);
        var target = Unit("enemy", "enemy", new Vector2I(2,0));
        var result = new AttackEffectResolutionResult { Applied = true, Damage = 20, DamageDiceHighTotalRoll = true };
        foreach (var skill in skills)
        {
            mastery.Clear();
            mastery.RecordTargetResult(source, target, skill, result, additionalEffectApplied: true);
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0,
                "initial damage and field placement do not qualify for terrain mastery");
            var grant = mastery.BuildTerrainControlGrant(source, target, skill, skill.CombatProfile.MasteryTriggerModeKind);
            _test.True(grant?.Amount > 0, "real hostile terrain control has a positive grant");
            target.faction_id = "player";
            _test.True(mastery.BuildTerrainControlGrant(source, target, skill, skill.CombatProfile.MasteryTriggerModeKind) == null,
                "allied terrain side effects grant no practice");
            target.faction_id = "enemy";
        }
    }
    private void CheckRuntimeGrantsAndActivations(SkillDefinition frost, SkillDefinition sand)
    {
        var source = Unit("source", "player", Vector2I.Zero, frost, sand);
        var ally = Unit("ally", "player", new Vector2I(1,1));
        var enemy = Unit("enemy", "enemy", new Vector2I(4,0));
        var gateway = new MasteryGatewayStub();
        using var fixture = BattleTestFixture.CreateFlatBattle("terrain_mastery", new Vector2I(6,3),
            new[] { source, ally }, new[] { enemy });
        fixture.Runtime.setup(gateway, new Dictionary<StringName, SkillDefinition> {
            [frost.SkillId] = frost, [sand.SkillId] = sand });
        fixture.Runtime.SetupStateForTests(fixture.State);
        using var batch = new BattleEventBatch();
        var state = fixture.State;
        state.timeline.ready_unit_ids.Clear(); state.timeline.ready_unit_ids.Add(enemy.unit_id);
        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, batch,
            BattleEffectOrigin.Timeline("ready_unit_activation"),
            () => fixture.Runtime._timeline_driver.ActivateNextReadyUnit(batch));
        long activation = state.GetTerrainMoveActivationSequence(enemy.unit_id);
        _test.Eq(activation, 1L, "timeline activation establishes movement credit identity");
        var cost = new BattleTerrainMoveCostResult(2, "frost_field", source.unit_id, frost.SkillId, 7, 0, 1);
        var paid = new BattleVoluntaryMoveStepPaymentFact(enemy.unit_id, activation,
            new Vector2I(4,0), new Vector2I(3,0), 3, cost);
        fixture.Runtime.OnVoluntaryTerrainStepPaid(paid with { TotalPaidCost = 0 }, batch);
        _test.Eq(gateway.Grants.Count, 0, "no paid points means no mastery grant");
        fixture.Runtime.OnVoluntaryTerrainStepPaid(paid with { UnitId = ally.unit_id }, batch);
        _test.Eq(gateway.Grants.Count, 0, "allied payment cannot consume enemy reward opportunity");
        fixture.Runtime.OnVoluntaryTerrainStepPaid(paid, batch);
        _test.Eq(gateway.Grants.Count, 1, "hostile paid step reaches real mastery gateway");
        _test.Eq(gateway.Grants[^1].SkillId, frost.SkillId, "frozen field skill owns reward");
        fixture.Runtime.OnVoluntaryTerrainStepPaid(paid with { ToCoord = new Vector2I(2,0) }, batch);
        fixture.Runtime.OnVoluntaryTerrainStepPaid(paid with { TerrainCost = cost with { FieldInstanceId = "replacement" } }, batch);
        _test.Eq(gateway.Grants.Count, 1, "same activation dedupes steps and same-source recasts");
        state.timeline.ready_unit_ids.Add(enemy.unit_id);
        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, batch,
            BattleEffectOrigin.Timeline("ready_unit_activation"),
            () => fixture.Runtime._timeline_driver.ActivateNextReadyUnit(batch));
        _test.Eq(state.GetTerrainMoveActivationSequence(enemy.unit_id), activation + 1,
            "next timeline activation advances credit identity");
        source.SetCurrentHp(0);
        fixture.Runtime.OnVoluntaryTerrainStepPaid(paid with { TargetActivationSequence = activation + 1 }, batch);
        _test.Eq(gateway.Grants.Count, 2, "new activation grants even after field caster dies");
        var sink = (IBattleTerrainAttackDisadvantageSink)fixture.Runtime;
        var attack = new BattleTerrainAttackDisadvantageFact(source.unit_id, sand.SkillId, 7,
            "sand_field", 2, new BattleAttackActionId(7), 11, enemy.unit_id, ally.unit_id);
        sink.OnTerrainAttackDisadvantageApplied(attack with { AttackerUnitId = ally.unit_id }, batch);
        _test.Eq(gateway.Grants.Count, 2, "allied attack disadvantage grants nothing");
        sink.OnTerrainAttackDisadvantageApplied(attack, batch);
        _test.Eq(gateway.Grants.Count, 3, "enemy disadvantage reaches gateway after caster death");
        _test.Eq(gateway.Grants[^1].SkillId, sand.SkillId, "sand field owns attack reward");
        sink.OnTerrainAttackDisadvantageApplied(attack, batch);
        sink.OnTerrainAttackDisadvantageApplied(attack with { FieldInstanceId = "overlap" }, batch);
        _test.Eq(gateway.Grants.Count, 3, "same logical attack and root boundary grant once");
        sink.OnTerrainAttackDisadvantageApplied(attack with { RootBoundaryId = 12 }, batch);
        sink.OnTerrainAttackDisadvantageApplied(attack with { AttackActionId = new BattleAttackActionId(8) }, batch);
        _test.Eq(gateway.Grants.Count, 5, "distinct attack or boundary has independent reward identity");
        var clone = BattleDetachedPreviewState.Create(state).State;
        _test.False(clone.TryRecordTerrainMoveMastery(source.unit_id, frost.SkillId, enemy.unit_id, activation + 1),
            "detached clone retains previously credited movement");
        _test.False(clone.TryRecordTerrainAttackMastery(source.unit_id, sand.SkillId, 7, 11),
            "detached clone retains previously credited attacks");
        clone.BeginTerrainMoveActivation(enemy.unit_id);
        _test.Eq(state.GetTerrainMoveActivationSequence(enemy.unit_id), activation + 1,
            "clone activation cannot mutate live state");
        _test.True(clone.TryRecordTerrainAttackMastery(source.unit_id, sand.SkillId, 99, 99), "clone accepts new identity");
        _test.True(state.TryRecordTerrainAttackMastery(source.unit_id, sand.SkillId, 99, 99),
            "clone dedupe collection is independent from live state");
    }
    private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord, params SkillDefinition[] skills)
    {
        var unit = BattleUnitTestBuilder.Create(id).InFaction(faction).At(coord).WithVitals(100,100)
            .WithResources(ap: 2, mp: 100, stamina: 100, movePoints: 8).Build();
        unit.source_member_id = faction == "player" ? new StringName($"member_{id}") : new StringName("");
        foreach (var skill in skills) { unit.AddKnownActiveSkill(skill.SkillId); unit.SetKnownSkillLevelTyped(skill.SkillId, 7); }
        return unit;
    }
    private sealed class MasteryGatewayStub : IBattleRuntimeCharacterGateway
    {
        internal List<CharacterMasteryChangeFact> Grants { get; } = new();
        public PartyState GetPartyState() => null;
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsTyped() => new Dictionary<StringName, ItemDefinition>();
        public bool HasItemDefCatalog() => false;
        public ItemDefinition GetItemDef(StringName itemId) => null;
        public PartyMemberState GetMemberState(StringName memberId) => null;
        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(StringName memberId, EquipmentState equipmentView) => null;
        public WeaponProjection GetMemberWeaponProjectionForEquipmentViewTyped(StringName memberId, EquipmentState equipmentView) => new();
        public BattleEffectiveTraitProjection BuildEffectiveTraitProjectionForEquipmentView(StringName memberId, EquipmentState equipmentView) => BattleEffectiveTraitProjection.Empty;
        public PassiveSourceContext BuildPassiveSourceContext(StringName memberId, UnitProgress progressionState) => null;
        public CharacterProgressionDelta PromoteProfession(StringName memberId, StringName professionId, PromotionCommitRequest selection) => new() { member_id = memberId };
        public BattleResourceCommitResult CommitBattleResources(StringName memberId, int currentHp, int currentMp, int currentAura) => BattleResourceCommitResult.Success(memberId);
        public ContingencyConsumedCommitResult ValidateContingencyConsumedSetups(StringName memberId, IReadOnlyCollection<StringName> consumedSetupIds) => ContingencyConsumedCommitResult.Success(memberId, consumedSetupIds?.Count ?? 0);
        public ContingencyConsumedCommitResult CommitContingencyConsumedSetups(StringName memberId, IReadOnlyCollection<StringName> consumedSetupIds) => ContingencyConsumedCommitResult.Success(memberId, consumedSetupIds?.Count ?? 0);
        public void CommitBattleDeath(StringName memberId) { }
        public int FlushAfterBattle() => (int)Error.Ok;
        public CharacterProgressionDelta GrantBattleMastery(StringName memberId, StringName skillId, int amount) => RecordGrant(memberId, skillId, amount, "battle");
        public CharacterProgressionDelta GrantSkillMasteryFromSource(StringName memberId, StringName skillId, int amount, StringName sourceType, string sourceLabel, string reasonText, bool emitAchievementEvent) => RecordGrant(memberId, skillId, amount, sourceType);
        public IReadOnlyList<StringName> RecordAchievementEvent(StringName memberId, StringName eventType, int amount) => Array.Empty<StringName>();
        public IReadOnlyList<StringName> RecordAchievementEvent(StringName memberId, StringName eventType, int amount, StringName subjectId, GDictionary meta) => Array.Empty<StringName>();
        public PendingCharacterReward BuildPendingSkillMasteryReward(StringName memberId, StringName sourceType, string sourceLabel, IEnumerable<PendingCharacterRewardEntry> entryOptions, string summaryText) => null;

        private CharacterProgressionDelta RecordGrant(StringName memberId, StringName skillId, int amount, StringName sourceType)
        {
            var change = new CharacterMasteryChangeFact(skillId, skillId.ToString(), amount, sourceType, sourceType.ToString(), "");
            Grants.Add(change);
            var delta = new CharacterProgressionDelta { member_id = memberId };
            delta.AddMasteryChange(change);
            return delta;
        }
    }
}
