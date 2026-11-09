using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_star_weaver_equipment_skills_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            StarStepUsesEightCellBlink();
            NorthernLightHealsAndCleansesExactlySpecifiedStatuses();
            MeteorUsesOneFixedDcSavePerTarget();
            GalaxySharesDamageSaveWithPull(false);
            GalaxySharesDamageSaveWithPull(true);
            GalaxyStopsAtOccupiedCell();
            GalaxyControlSaveBonusDoesNotLeakToTerrain();
            GalaxyPreviewAllowsSurvivingBarrierPassage();
            BadgeGrantsOneTemporaryHpPool();
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Star Weaver equipment skills regression"));
    }
    private void StarStepUsesEightCellBlink()
    {
        using var fixture = new Fixture();
        var destination = new Vector2I(9, 1);
        using var batch = fixture.Cast("star_step", destination);
        _test.Eq(fixture.Source.GetAnchorCoord(), destination, "production star step blinks eight cells to a legal ground target");
        _test.Eq(fixture.Source.GetCurrentAp(), 1, "star step costs one AP");
        fixture.Prime();
        var blocked = fixture.Command("star_step", fixture.Enemy.GetAnchorCoord());
        _test.False(fixture.Runtime.PreviewCommand(blocked).allowed, "star step rejects occupied destination");
    }
    private void NorthernLightHealsAndCleansesExactlySpecifiedStatuses()
    {
        using var fixture = new Fixture();
        fixture.Ally.SetCurrentHp(10);
        foreach (string id in new[] { "frightened", "madness", "blind", "marked", "poisoned" })
            fixture.Ally.SetStatusEffect(new BattleStatusEffectState { status_id = id, duration = 120, stacks = 1 });
        using var batch = fixture.Cast("northern_light", fixture.Ally);
        _test.Eq(fixture.Ally.GetCurrentHp(), 78, "6d8 + 20 uses canonical healing dice (max-die fixture)");
        _test.False(fixture.Ally.HasStatusEffect("frightened"), "northern light removes frightened");
        _test.False(fixture.Ally.HasStatusEffect("madness"), "northern light removes canonical madness");
        _test.False(fixture.Ally.HasStatusEffect("blind"), "northern light removes blind");
        _test.True(fixture.Ally.HasStatusEffect("marked"), "northern light preserves ordinary marked status");
        _test.True(fixture.Ally.HasStatusEffect("poisoned"), "northern light preserves unrelated harmful status");
    }
    private void MeteorUsesOneFixedDcSavePerTarget()
    {
        using var fixture = new Fixture();
        fixture.Resolver.SaveRoll = 1;
        using var batch = fixture.Cast("meteor_fall", fixture.Enemy.GetAnchorCoord());
        _test.Eq(fixture.Enemy.GetCurrentHp(), 140, "meteor deals 10d6, without the full set's ordinary-spell fifty-percent bonus");
        _test.Eq(fixture.SecondEnemy.GetCurrentHp(), 140, "meteor radius two reaches each enemy separately");
        _test.True(fixture.Enemy.HasStatusEffect("prone"), "failed meteor save applies prone");
        _test.Eq(fixture.Enemy.GetStatusEffect("prone")?.duration ?? 0, 120, "meteor prone duration is 120 TU");
        var saves = fixture.Resolver.Results.SelectMany(r => r.DamageEvents ?? Array.Empty<DamageEventResult>()).Where(e => e.SaveResult.HasSave).ToArray();
        _test.Eq(saves.Length, 2, "two meteor targets perform exactly one damage save each");
        _test.True(saves.All(e => e.SaveResult.Dc == 22), "equipment meteor DC remains fixed at 22 despite full-set dynamic DC bonus");
        using var successFixture = new Fixture();
        successFixture.Resolver.SaveRoll = 20;
        using var success = successFixture.Cast("meteor_fall", successFixture.Enemy.GetAnchorCoord());
        _test.Eq(successFixture.Enemy.GetCurrentHp(), 170, "meteor successful save halves 60 to 30");
        _test.False(successFixture.Enemy.HasStatusEffect("prone"), "successful save prevents meteor prone rider");
    }
    private void GalaxySharesDamageSaveWithPull(bool succeeds)
    {
        using var fixture = new Fixture();
        fixture.Resolver.SaveRoll = succeeds ? 20 : 1;
        var before = fixture.Enemy.GetAnchorCoord();
        using var batch = fixture.Cast("galaxy_gravity", fixture.Enemy);
        _test.Eq(fixture.Enemy.GetCurrentHp(), succeeds ? 168 : 136, "galaxy applies 8d8 with one canonical half-on-success save");
        _test.Eq(fixture.Enemy.GetAnchorCoord(), succeeds ? before : before + new Vector2I(-3, 0),
            "galaxy pulls a surviving failed-save enemy three cells and leaves successful saves in place");
        var saves = fixture.Resolver.Results.SelectMany(r => r.DamageEvents ?? Array.Empty<DamageEventResult>()).Where(e => e.SaveResult.HasSave).ToArray();
        _test.Eq(saves.Length, 1, "galaxy's pull shares exactly one damage save");
        _test.Eq(saves.FirstOrDefault().SaveResult.Dc, 22, "galaxy equipment save remains static DC22");
    }
    private void GalaxyStopsAtOccupiedCell()
    {
        using var fixture = new Fixture(blockPull: true);
        fixture.Resolver.SaveRoll = 1;
        using var batch = fixture.Cast("galaxy_gravity", fixture.Enemy);
        _test.Eq(fixture.Enemy.GetAnchorCoord(), new Vector2I(5, 1), "pull stops before allied blocker at four-one");
        _test.Eq(fixture.Ally.GetAnchorCoord(), new Vector2I(4, 1), "pull does not displace or overlap blocking ally");
    }
    private void BadgeGrantsOneTemporaryHpPool()
    {
        using var fixture = new Fixture();
        using var batch = fixture.Cast("starlight_shelter", fixture.Source);
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Source, fixture.State.timeline.current_tu).Remaining, 40,
            "badge grants holder forty temporary HP");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Ally, fixture.State.timeline.current_tu).Remaining, 40,
            "badge grants nearby ally forty temporary HP");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Enemy, fixture.State.timeline.current_tu).Remaining, 0,
            "badge never grants enemy temporary HP");
        using var repeated = fixture.Cast("starlight_shelter", fixture.Source);
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Ally, fixture.State.timeline.current_tu).Remaining, 40,
            "second badge grant shares the global pool rather than stacking to eighty");
    }
    private void GalaxyControlSaveBonusDoesNotLeakToTerrain()
    {
        using var fixture = new Fixture();
        StringName skillId = "equipment_star_weaver_11_galaxy_gravity";
        var effects = fixture.Snapshot.Skills[skillId].CombatProfile.EffectDefinitions;
        var damage = effects.Single(effect => effect.EffectKind == BattleEffectKind.Damage);
        var ordinaryContext = fixture.Resolver.AttachEquipmentSaveModifierPorts(
            BattleSaveContext.ForSkill(skillId), fixture.State, isPreview: false);
        _test.False(ordinaryContext.IncludesForcedMoveRider,
            "generic ports used by terrain do not infer a movement rider from the initiating skill identity");
        var baseline = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
            fixture.Enemy, fixture.Source, damage, ordinaryContext);
        var context = DamageResolutionContext.ForSkill(skillId).WithBattleState(fixture.State)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        var preview = fixture.Resolver.PreviewDamageEffectTyped(fixture.Enemy, fixture.Source, damage, context);
        var result = fixture.Resolver.ResolveEffects(fixture.Enemy, fixture.Source, effects, context);
        _test.Eq(preview.SaveEstimate.Bonus, baseline.Bonus + 3,
            "damage preview includes Star Weaver boots for the same-save pull rider");
        _test.Eq(result.DamageEvents.Single().SaveResult.Bonus, baseline.Bonus + 3,
            "actual damage save receives the same boots bonus exactly once");
        var terrainSave = BattleRuntimeEffectDefinitions.StaticSave(22, "strength", "terrain");
        var terrain = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
            fixture.Enemy, fixture.Source, terrainSave, ordinaryContext);
        var plainTerrain = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
            fixture.Enemy, fixture.Source, terrainSave,
            fixture.Resolver.AttachEquipmentSaveModifierPorts(BattleSaveContext.Empty, fixture.State, false));
        _test.Eq(terrain.Bonus, plainTerrain.Bonus,
            "subsequent non-control terrain save keeps the same bonus regardless of the pull's initiating skill");
    }
    private void GalaxyPreviewAllowsSurvivingBarrierPassage()
    {
        using var fixture = new Fixture();
        var layer = new BattleBarrierLayerState { LayerId = "harmless_layer" };
        var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "pull_barrier", ProfileId = "test",
            SourceUnitId = fixture.Ally.unit_id, AnchorCoord = new(4, 1), RadiusCells = 0, RemainingTu = 360 };
        barrier.SetLayers(new[] { layer });
        fixture.State.LayeredBarrierStore.Put(barrier.BarrierInstanceId, barrier);
        StringName skillId = "equipment_star_weaver_11_galaxy_gravity";
        var preview = BattlePullTowardSourceRules.BuildPreview(fixture.State, fixture.Runtime.GetGridService(),
            fixture.Source, fixture.Enemy, fixture.Snapshot.Skills[skillId].CombatProfile.EffectDefinitions,
            fixture.Resolver.AttachEquipmentSaveModifierPorts(BattleSaveContext.ForSkill(skillId), fixture.State, true)
                .WithForcedMoveRider());
        _test.Eq(preview.Distance, 3, "barrier boundary is not treated as certain movement obstruction in pull preview");
        _test.True(preview.SummaryText.Contains("屏障边界"), "preview describes conditional passage outcome");
        _test.Eq(fixture.Enemy.GetAnchorCoord(), new Vector2I(6, 1), "barrier path preview leaves the live target untouched");
        using var batch = fixture.Cast("galaxy_gravity", fixture.Enemy);
        _test.Eq(fixture.Enemy.GetAnchorCoord(), new Vector2I(3, 1), "actual pull crosses a non-stopping barrier layer");
    }
    private sealed class InspectDamageResolver : FixedRollDamageResolver
    {
        internal int SaveRoll = 1;
        internal readonly List<AttackEffectResolutionResult> Results = new();
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
        {
            var result = base.ResolveEffects(source, target, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { SaveRoll }));
            Results.Add(result);
            return result;
        }
    }
    private sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly InspectDamageResolver Resolver = new();
        internal readonly ContentSnapshot Snapshot;
        internal readonly BattleState State;
        internal readonly BattleUnitState Source;
        internal readonly BattleUnitState Ally;
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState SecondEnemy;
        internal Fixture(bool blockPull = false)
        {
            Snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "hero", display_name = "Hero",
                progression = new UnitProgress { unit_id = "hero", display_name = "Hero" }, equipment_state = new EquipmentState() };
            foreach (var pair in new[] { ("head", "armor_star_weaver_head_11"), ("body", "armor_star_weaver_body_11"),
                ("hands", "armor_star_weaver_hands_11"), ("feet", "armor_star_weaver_feet_11"),
                ("cloak", "acc_star_weaver_11_cloak"), ("necklace", "acc_star_weaver_11_necklace"),
                ("ring_1", "acc_star_weaver_11_ring_1"), ("ring_2", "acc_star_weaver_11_ring_2"),
                ("special_trinket", "acc_star_weaver_11_trinket"), ("badge", "acc_star_weaver_11_badge") })
                member.equipment_state.SetEquippedEntry(pair.Item1, pair.Item2, new StringName[] { pair.Item1 },
                    EquipmentInstanceState.CreateInstance(pair.Item2, $"test:{pair.Item2}"));
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements, Snapshot.Items,
                Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
            Runtime.setup(_characters, Snapshot.Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
                equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, Resolver);
            Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Source.SetAnchorCoord(new(1, 1)); Source.faction_id = "player"; Source.control_mode = "manual";
            Source.attribute_snapshot.SetValue("hp_max", 200); Source.SetCurrentHp(200);
            Ally = BattleTestFixture.BuildUnit("ally", "player", blockPull ? new(4, 1) : new(2, 1), currentHp: 200);
            Enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(6, 1), currentHp: 200);
            SecondEnemy = BattleTestFixture.BuildUnit("enemy_two", "enemy", new(6, 2), currentHp: 200);
            foreach (var unit in new[] { Ally, Enemy, SecondEnemy })
            {
                unit.attribute_snapshot.SetValue("agility", 10); unit.attribute_snapshot.SetValue("strength", 10);
                unit.attribute_snapshot.SetValue("armor_class", 10);
            }
            State = BattleTestFixture.BuildFlatState("star_weaver_skills", new(15, 8));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { Enemy, SecondEnemy });
            Runtime.SetupStateForTests(State); Prime();
        }
        internal void Prime()
        {
            Source.SetCurrentAp(2); Source.ResetPerTurnCharges();
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Source.unit_id;
            Runtime.OnEquipmentActivationAccepted(Source);
        }
        private BattleAvailableSkillEntry Entry(string shortId)
        {
            StringName skill = $"equipment_star_weaver_11_{shortId}";
            return new BattleSkillAvailabilityService(Snapshot.Skills, Snapshot.EquipmentAbilityBindings, Snapshot.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection, WorldStep = 0, BattleState = State })
                .SkillEntries.Single(entry => entry.EntryRef.SkillId == skill);
        }
        internal BattleCommand Command(string shortId, Vector2I coord)
        {
            var entry = Entry(shortId);
            var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = Source.unit_id,
                skill_entry_id = entry.EntryRef.SkillEntryId, skill_id = entry.EntryRef.SkillId, target_coord = coord };
            command.AddTargetCoord(coord);
            return command;
        }
        internal BattleEventBatch Cast(string shortId, Vector2I coord)
        { Prime(); return Execute(Command(shortId, coord)); }
        internal BattleEventBatch Cast(string shortId, BattleUnitState target)
        {
            Prime(); var entry = Entry(shortId);
            return Execute(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, entry.EntryRef.SkillId));
        }
        private BattleEventBatch Execute(BattleCommand command)
        {
            var preview = Runtime.PreviewCommand(command);
            if (!preview.allowed) throw new InvalidOperationException($"{command.skill_id}: {string.Join(" | ", preview.LogLinesTyped)}");
            Resolver.Results.Clear();
            return Runtime.IssueCommand(command) ?? throw new InvalidOperationException("skill command returned no event batch");
        }
        public void Dispose()
        { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
