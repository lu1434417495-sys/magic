using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_natures_whisper_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "natures_whisper_set";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(content.GearSets.TryGetValue(SetId, out var set), "production set resolves");
            if (set != null)
            {
                _test.Eq(set.MemberItemIds.Count, 10, "ten members");
                _test.True(set.Thresholds.Select(t => t.RequiredPieceCount).SequenceEqual(new[] { 2, 5, 8, 10 }), "thresholds");
                TestRiteAndHealing(content);
                TestStationaryMovementEpoch(content);
                TestStationaryStasis(content);
                TestAreaTargetsAndLateStep(content);
                TestAreaSkipsStasisTargets(content);
                TestSharedDailyAndNoSpace(content);
                TestDelayedHealingAiScore();
                TestSummonGrowth(content);
            }
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Nature Whisper set regression")); }
    }

    private void TestRiteAndHealing(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        f.Actor.SetCurrentHp(100);
        var orphanPreviews = new List<BattleEquipmentAbilityActionPreviewResult>();
        BattleEquipmentHealingRuntime.OnGrantedSkill(new BattleEquipmentAbilityGrantedSkillUsedContext {
            SourceUnit = f.Actor, BattleState = f.State, BindingId = "binding.gear_set.natures_whisper.10.bonus",
            SkillId = "equipment_natures_whisper_rite_10", IsPreview = true,
            PreviewActionSink = orphanPreviews.Add,
        }, f.Runtime.GetEquipmentAbilityRuntimeService(), f.Runtime.GetGridService());
        _test.Eq(orphanPreviews.Count, 0, "preview cannot promise an area without its same-source summon");
        var entry = f.Entry("equipment_natures_whisper_rite_10");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, entry,
            "equipment_natures_whisper_rite_10");
        var preview = f.Runtime.PreviewCommand(command);
        _test.True(preview?.allowed == true, "full rite should pass canonical preview");
        _test.True(preview?.LogLinesTyped.Any(line => line.Contains("中心(1,2)") && line.Contains("首跳") && line.Contains("延迟")) == true,
            "human preview describes the fixed center and delayed first tick");
        _test.Eq(f.Actor.EquipmentTemporalState.HealingAreas.Count, 0, "preview does not create a healing area");
        var areaPreview = preview?.EquipmentAbilityPreviewTyped.Actions.FirstOrDefault(a => a.HealingArea != null)?.HealingArea;
        _test.True(areaPreview != null, "canonical preview describes the fixed healing area");
        if (areaPreview != null)
        {
            _test.Eq(areaPreview.Center, f.Actor.GetAnchorCoord(), "preview freezes the cast center");
            _test.Eq(areaPreview.FirstTickPotential.Single(g => g.TargetUnitId == f.Actor.unit_id).Amount, 12,
                "preview describes only one potential future 4 percent tick");
        }
        if (preview?.allowed != true) return;
        using (var batch = f.Runtime.IssueCommand(command))
            _test.True(batch.LogLinesTyped.Any(line => line.Contains(f.Actor.display_name.ToString()) && line.Contains("中心(1,2)") && line.Contains("首跳") && line.Contains("延迟")),
                "activation log identifies the wearer, fixed center and delayed healing");
        var summons = f.State.GetUnitsTyped().Where(u => u?.SummonState.IsSummoned == true && u.IsAlive()).ToArray();
        _test.Eq(summons.Length, 1, "rite creates one real living summon");
        _test.Eq(f.Actor.EquipmentTemporalState.HealingAreas.Count, 1, "successful full rite installs fixed area");
        if (f.Actor.EquipmentTemporalState.HealingAreas.Count == 0) return;
        var clock = f.Actor.EquipmentTemporalState.HealingAreas.Values.Single();
        int hp = f.Actor.GetCurrentHp();
        f.State.timeline.current_tu = clock.NextTu;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(f.Actor.GetCurrentHp() - hp, 12, "first tick heals 4 percent of 300 maximum HP");
        f.CycleEquipment();
        _test.Eq(f.Actor.EquipmentTemporalState.HealingAreas.Count, 0, "unequipping removes the area");
        int hpAfterUnequip = f.Actor.GetCurrentHp();
        f.State.timeline.current_tu = clock.NextTu + 60;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(f.Actor.GetCurrentHp(), hpAfterUnequip, "removed area cannot heal on its next scheduled pulse");
    }
    private void TestStationaryMovementEpoch(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        f.Actor.SetCurrentHp(100);
        int start = f.State.timeline.current_tu;
        f.State.timeline.current_tu = start + 119;
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Actor, new(1, 3));
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Actor, new(1, 2));
        f.Runtime.ReconcileEquipmentTemporalState();
        int hp = f.Actor.GetCurrentHp();
        f.State.timeline.current_tu = start + 120;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(f.Actor.GetCurrentHp(), hp, "same-TU move out and back resets stationary healing");
        f.State.timeline.current_tu = start + 239;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(f.Actor.GetCurrentHp(), hp + 2, "stationary heal fires 120 TU after the last movement");
    }

    private void TestStationaryStasis(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        f.Actor.SetCurrentHp(100);
        int initial = f.State.timeline.current_tu;
        f.State.timeline.current_tu = initial + 115;
        f.Actor.SetStatusEffect(new BattleStatusEffectState {
            status_id = BattleStatusSemanticTable.STATUS_TIME_STASIS, stacks = 1, duration = 60 });
        int hp = f.Actor.GetCurrentHp();
        f.AdvanceTimeline(60);
        _test.False(f.Actor.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS), "stasis expires on the frozen step");
        _test.Eq(f.Actor.GetCurrentHp(), hp, "stationary healing does not tick while personal time is frozen");
        f.AdvanceTimeline(5);
        _test.Eq(f.Actor.GetCurrentHp(), hp + 2, "remaining five personal TU elapse after stasis ends");
    }

    private void TestAreaTargetsAndLateStep(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        var positions = new[] { new Vector2I(0, 1), new Vector2I(1, 1), new Vector2I(2, 1), new Vector2I(0, 2), new Vector2I(2, 2) };
        var allies = new List<BattleUnitState>();
        for (int i = 0; i < positions.Length; i++)
        {
            var ally = BattleTestFixture.BuildUnit($"nature_ally_{i}", "player", positions[i], currentHp: 300);
            ally.SetCurrentHp(100);
            f.State.SetUnit(ally);
            f.Runtime.GetGridService().PlaceUnit(f.State, ally, positions[i], true);
            f.State.ally_unit_ids.Add(ally.unit_id);
            allies.Add(ally);
        }
        BattlePeriodicHealingSuppressionRules.Apply(allies[0], "test_wound", "enemy", "test", 0, f.State.timeline.current_tu, durationTu: 300);
        var entry = f.Entry("equipment_natures_whisper_rite_10");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, entry, "equipment_natures_whisper_rite_10");
        using (f.Runtime.IssueCommand(command)) { }
        if (f.Actor.EquipmentTemporalState.HealingAreas.Count == 0) { _test.Fail("rite must create an area"); return; }
        var area = f.Actor.EquipmentTemporalState.HealingAreas.Values.Single();
        f.State.timeline.current_tu = area.NextTu;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(allies.Sum(a => a.GetCurrentHp() - 100), 36,
            "the first pulse affects at most four allies, including the suppressed target");
        f.Runtime.GetGridService().MoveUnitForce(f.State, allies[4], new(8, 8));
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Enemy, new(3, 2));
        f.Enemy.SetCurrentHp(100);
        int enemyHp = f.Enemy.GetCurrentHp();
        f.State.timeline.current_tu = area.ExpiresTu + 5;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(allies[0].GetCurrentHp(), 100, "healing suppression applies on each due tick");
        _test.Eq(allies[4].GetCurrentHp(), 100, "leaving the fixed center prevents healing");
        _test.Eq(f.Enemy.GetCurrentHp(), enemyHp, "enemies never receive friendly area healing");
        _test.Eq(allies.Skip(1).Take(3).Sum(a => a.GetCurrentHp() - 100), 108,
            "a late step resolves three 4 percent ticks for three unsuppressed allies");
        _test.Eq(f.Actor.EquipmentTemporalState.HealingAreas.Count, 0, "area expires after its last due tick");
    }

    private void TestAreaSkipsStasisTargets(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        var frozen = BattleTestFixture.BuildUnit("nature_frozen_ally", "player", new(0, 1), currentHp: 300);
        var free = BattleTestFixture.BuildUnit("nature_free_ally", "player", new(1, 1), currentHp: 300);
        foreach (var ally in new[] { frozen, free })
        {
            ally.SetCurrentHp(100);
            f.State.SetUnit(ally);
            f.Runtime.GetGridService().PlaceUnit(f.State, ally, ally.GetAnchorCoord(), true);
            f.State.ally_unit_ids.Add(ally.unit_id);
        }
        var entry = f.Entry("equipment_natures_whisper_rite_10");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, entry, "equipment_natures_whisper_rite_10");
        using (f.Runtime.IssueCommand(command)) { }
        if (f.Actor.EquipmentTemporalState.HealingAreas.Count == 0)
        {
            _test.Fail("rite must create an area before the stasis test");
            return;
        }
        var area = f.Actor.EquipmentTemporalState.HealingAreas.Values.Single();
        frozen.SetStatusEffect(new BattleStatusEffectState {
            status_id = BattleStatusSemanticTable.STATUS_TIME_STASIS, stacks = 1, duration = 60 });
        f.State.timeline.current_tu = area.NextTu;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(frozen.GetCurrentHp(), 100, "area tick skips the frozen ally");
        _test.Eq(free.GetCurrentHp(), 112, "the same area tick heals a non-frozen ally");
        frozen.EraseStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS);
        f.State.timeline.current_tu = area.NextTu + area.IntervalTu;
        using (var batch = new BattleEventBatch()) f.Runtime.ProcessTimedEquipmentEffects(batch);
        _test.Eq(frozen.GetCurrentHp(), 112, "the thawed ally receives the next area tick");
        _test.Eq(free.GetCurrentHp(), 124, "the battlefield area clock continues while an ally is frozen");
    }

    private void TestSharedDailyAndNoSpace(ContentSnapshot content)
    {
        using (var f = new CombatFixture(content))
        {
            f.Actor.SetCurrentHp(100);
            var heal = f.Entry("equipment_natures_whisper_heal");
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, heal, "equipment_natures_whisper_heal");
            _test.True(f.Runtime.PreviewCommand(command)?.allowed == true, "bottle heal is initially available");
            using (f.Runtime.IssueCommand(command)) { }
            f.Actor.SetCurrentAp(6);
            foreach (string id in new[] { "equipment_natures_whisper_bind", "equipment_natures_whisper_storm", "equipment_natures_whisper_bloom", "equipment_natures_whisper_rite_10" })
            {
                var other = f.Entry(id);
                _test.False(other.IsSelectable, $"{id} shares the consumed daily use");
                _test.Eq(other.DisabledReason, new StringName("equipment_skill_usage_exhausted"), $"{id} is blocked by the usage ledger");
            }
            f.CycleEquipment();
            f.Actor.SetCurrentAp(6);
            var retry = f.Entry("equipment_natures_whisper_heal");
            _test.False(f.Runtime.PreviewCommand(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, retry, "equipment_natures_whisper_heal"))?.allowed == true,
                "unequip and re-equip must not restore the daily use");
            var equipment = f.Actor.GetEquipmentView().DuplicateState();
            equipment.ClearSlot("badge");
            f.Actor.SetEquipmentView(equipment);
            f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
            f.Runtime.ReconcileEquipmentTemporalState();
            var eight = f.Entry("equipment_natures_whisper_rite_8");
            _test.False(eight.IsSelectable, "eight-piece rite shares the bottle daily use");
            _test.Eq(eight.DisabledReason, new StringName("equipment_skill_usage_exhausted"), "eight-piece rite uses the same daily ledger");
        }
        using (var f = new CombatFixture(content))
        {
            var origin = f.Actor.GetAnchorCoord();
            for (int x = 0; x < 12; x++) for (int y = 0; y < 10; y++)
            {
                var cell = new Vector2I(x, y);
                if (cell != origin && f.Runtime.GetGridService().GetDistance(origin, cell) <= 2)
                    f.State.GetCell(cell)?.SetBaseTerrain("deep_water");
            }
            var active = f.Runtime.GetEquipmentAbilityRuntimeService().CollectActiveBindings(f.Actor)
                .Single(value => value.Binding.BindingId == "binding.gear_set.natures_whisper.10.bonus");
            var summon = BattleEquipmentSummonAvailabilityRules.FindSummonPayload(active.Binding, "equipment_natures_whisper_rite_10");
            _test.True(summon != null, "production rite exposes a typed summon profile");
            if (summon == null) return;
            for (int x = origin.X - summon.SpawnRadius; x <= origin.X + summon.SpawnRadius; x++)
                for (int y = origin.Y - summon.SpawnRadius; y <= origin.Y + summon.SpawnRadius; y++)
                {
                    var cell = new Vector2I(x, y);
                    if (f.Runtime.GetGridService().GetDistance(origin, cell) > summon.SpawnRadius) continue;
                    _test.False(BattleEquipmentSummonAvailabilityRules.CanPlaceSummon(f.State, f.Runtime.GetGridService(), summon, cell),
                        $"summon placement candidate {cell} must be blocked");
                }
            var rite = f.Entry("equipment_natures_whisper_rite_10");
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, rite, "equipment_natures_whisper_rite_10");
            _test.Eq(rite.DisabledReason, new StringName("summon_no_legal_space"), "no-space rejection is caused by the summon gate");
            int ap = f.Actor.GetCurrentAp();
            _test.False(f.Runtime.PreviewCommand(command)?.allowed == true, "rite rejects when no spawn cell is legal");
            using (f.Runtime.IssueCommand(command)) { }
            _test.Eq(f.Actor.GetCurrentAp(), ap, "failed spawn gate spends no AP");
            f.State.GetCell(new Vector2I(1, 3)).SetBaseTerrain("land");
            _test.True(BattleEquipmentSummonAvailabilityRules.CanPlaceSummon(f.State, f.Runtime.GetGridService(), summon, new Vector2I(1, 3)),
                "restored land is a legal summon placement");
            _test.True(f.Runtime.PreviewCommand(command)?.allowed == true, "failed spawn gate spends no daily use");
        }
    }

    private void TestSummonGrowth(ContentSnapshot content)
    {
        foreach (int rank in new[] { 1, 5, 11, 17, 20 })
        {
            using var f = new CombatFixture(content);
            // Explicit diagnostic projection: character_level alone is not the rank input.
            f.Actor.HighestProfessionRank = rank;
            var entry = f.Entry("equipment_natures_whisper_rite_10");
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, entry, "equipment_natures_whisper_rite_10");
            using (f.Runtime.IssueCommand(command)) { }
            var summon = f.State.GetUnitsTyped().SingleOrDefault(unit => unit?.SummonState.IsSummoned == true && unit.IsAlive());
            _test.True(summon != null, $"rank {rank} creates one root guardian");
            if (summon == null) continue;
            _test.Eq(summon.attribute_snapshot.GetValue("hp_max"), 30 + 4 * rank, $"rank {rank} summon HP");
            _test.Eq(summon.attribute_snapshot.GetValue("armor_class"), 12 + rank / 5, $"rank {rank} summon AC");
            _test.Eq(summon.attribute_snapshot.GetValue("attack_bonus"), 3 + rank / 4, $"rank {rank} summon attack");
            var dice = summon.GetWeaponProjectionReadViewTyped().Values.OneHandedDice;
            _test.Eq(dice.DiceCount, 1, $"rank {rank} guardian weapon die count");
            _test.Eq(dice.DiceSides, 6, $"rank {rank} guardian weapon die sides");
            _test.Eq(dice.FlatBonus, rank / 4, $"rank {rank} guardian weapon scaling");
            _test.Eq(summon.GetActionProgressTyped(), 0, $"rank {rank} summon gets no immediate progress");
        }
    }

    private void TestDelayedHealingAiScore()
    {
        using var score = new BattleAiScoreService();
        var preview = new BattlePreview { allowed = true };
        preview.SetEquipmentAbilityPreview(new BattleEquipmentAbilityCommandPreviewResult {
            Triggered = true, Actions = new[] { new BattleEquipmentAbilityActionPreviewResult {
                Applied = true, Supported = true,
                HealingArea = new BattleEquipmentHealingAreaPreview(new Vector2I(1, 1), 2, 180, 60,
                    new[] { new BattleEquipmentHealingGrantPreview("wounded", 12, 12),
                        new BattleEquipmentHealingGrantPreview("full", 0, 0) }) } } });
        var input = new BattleAiScoreInput { preview = preview };
        score.PopulateEquipmentHealingAreaMetrics(input);
        _test.Eq(input.estimated_ally_healing, 0, "future area healing is not immediate healing");
        _test.Eq(input.effective_target_count, 1, "full-health ally does not contribute an effective target");
        _test.True(input.hit_payoff_score > 0, "one discounted potential tick has positive tactical value");
    }

    private sealed class CombatFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly ContentSnapshot _content;
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState Other;

        internal CombatFixture(ContentSnapshot content)
        {
            _content = content;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "nature_actor", display_name = "Nature",
                progression = new UnitProgress { unit_id = "nature_actor", character_level = 20 }, equipment_state = new() };
            foreach (StringName id in content.GearSets[SetId].MemberItemIds)
            {
                var item = content.Items[id];
                var slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                    EquipmentInstanceState.CreateInstance(id, "nature:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, new ProgressionIdentityCatalogData(), content.GearSets);
            Runtime.setup(_characters, content.Skills, enemy_ai_brains: content.EnemyBrains, item_defs: content.Items, trait_defs: content.Traits,
                equipment_ability_bindings: content.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(15));
            Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Actor.SetAnchorCoord(new(1, 2)); Actor.faction_id = "player"; Actor.control_mode = "manual";
            Actor.attribute_snapshot.SetValue("hp_max", 300); Actor.attribute_snapshot.SetValue("armor_class", 10); Actor.SetCurrentHp(300);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Actor);
            Actor.SetNaturalWeaponProjectionTyped("panther_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("panther_enemy", "enemy", new(4, 2), currentHp: 1000);
            Other = BattleTestFixture.BuildUnit("panther_other", "enemy", new(4, 3), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Enemy); BonusStepRuntimeFixture.EnsureCombatAttributes(Other);
            Enemy.attribute_snapshot.SetValue("armor_class", 10); Other.attribute_snapshot.SetValue("armor_class", 10);
            State = BattleTestFixture.BuildFlatState("panther_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Enemy, Other });
            Runtime.SetupStateForTests(State);
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges(); Actor.SetCurrentAp(6);
            Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(5);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
        }
        internal void CycleEquipment()
        {
            EquipmentState original = Actor.GetEquipmentView().DuplicateState();
            Actor.SetEquipmentView(new EquipmentState());
            Runtime._unit_factory.RefreshEquipmentProjection(Actor);
            Runtime.ReconcileEquipmentTemporalState();
            Actor.SetEquipmentView(original);
            Runtime._unit_factory.RefreshEquipmentProjection(Actor);
            Runtime.ReconcileEquipmentTemporalState();
        }
        internal void AdvanceTimeline(int elapsed)
        {
            using var batch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(Runtime, batch, BattleEffectOrigin.Timeline("timeline_tick"),
                () => Runtime._timeline_driver.ApplyTimelineStep(batch, elapsed));
        }
        internal void Move(Vector2I target)
        {
            using var batch = Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Move,
                unit_id = Actor.unit_id, target_coord = target });
        }
        internal BattleAvailableSkillEntry Entry(StringName skill)
        {
            var entries = new BattleSkillAvailabilityService(_content.Skills, _content.EquipmentAbilityBindings, _content.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries;
            var matches = entries.Where(value => value.EntryRef.SkillId == skill).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException($"Expected one entry for {skill}, got {matches.Length}; available: "
                    + string.Join(", ", entries.Select(value => value.EntryRef.SkillId.ToString()))
                    + $"; actor={Actor.unit_id}, phase={State.PhaseKind}, active={State.active_unit_id}, "
                    + $"steps={Actor.MovementAttackState.Steps}, action={Actor.MovementAttackState.NormalActionSerial}");
            return matches[0];
        }
        internal BattleCommand Ground(BattleAvailableSkillEntry entry, Vector2I destination) => new()
        {
            CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id, skill_entry_id = entry.EntryRef.SkillEntryId,
            skill_id = entry.EntryRef.SkillId, target_coord = destination,
        };
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }

}
