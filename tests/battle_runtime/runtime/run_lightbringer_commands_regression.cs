using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_lightbringer_commands_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ProductionEntryGatesAndDailyUsageGroups();
            FullSetPassiveAndActiveAura();
            BurstFreezesMixedTeamRecipients();
            SinglePieceGroupStatusesUseFourRecipients();
            ShieldProtectsTheChosenAlly();
            SingleTargetHealCleanseAndRevive();
            SinglePieceOffenseAndWard();
            MixedBurstStopsOnSynchronousSourceDeathButPreservesSettledResults();
        }
        catch (Exception ex) { _test.Fail($"Lightbringer command regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Lightbringer production commands regression"));
    }

    private void ProductionEntryGatesAndDailyUsageGroups()
    {
        using var fixture = new Fixture();
        string[] allSkills = { "touch", "mass_heal", "purification", "cleanse", "candle_heal", "rescue", "burst", "burst_exalted", "domain" };
        _test.True(allSkills.All(id => fixture.Snapshot.Skills.ContainsKey("equipment_lightbringer_" + id)), "The nine v2 definitions load from production JSON.");
        _test.True(fixture.EntryOrNull("burst_exalted") != null && fixture.EntryOrNull("burst") == null,
            "Ten pieces replace the eight-piece entry with the upgraded battle burst.");
        fixture.Ally.SetCurrentHp(10);
        using (fixture.Cast("candle_heal", fixture.Ally)) { }
        _test.False(fixture.Entry("domain").IsSelectable, "Candle healing consumes the domain's shared daily prayer use.");
        _test.True(fixture.Entry("burst_exalted").IsSelectable, "Daily prayer leaves the independent battle burst available.");
        using (fixture.Cast("burst_exalted", fixture.Source.GetAnchorCoord())) { }
        fixture.RemoveSlot("badge");
        _test.True(fixture.EntryOrNull("burst_exalted") == null, "Dropping ten pieces removes the upgrade.");
        _test.False(fixture.Entry("burst").IsSelectable, "Dropping to eight pieces cannot refresh the shared battle burst.");
        fixture.RemoveSlot("special_trinket");
        _test.True(fixture.EntryOrNull("burst") == null, "Eight pieces without the mandatory candle grant no burst.");
    }

    private void FullSetPassiveAndActiveAura()
    {
        using var fixture = new Fixture();
        _test.Eq(DamageAuraReduction(fixture, fixture.Ally), 3, "Ten pieces grant permanent main-direct DR3.");
        _test.Eq(AttackBonus(fixture, fixture.Ally, fixture.SecondEnemy), 0, "V2 does not grant ordinary ally attack bonuses.");
        int enemyHp = fixture.Enemy.GetCurrentHp();
        int allyHp = fixture.Ally.GetCurrentHp();
        using (fixture.Cast("domain", fixture.Source.GetAnchorCoord())) { }
        _test.True(fixture.Source.HasStatusEffect("lightbringer_domain"), "Independent domain activates after root settlement.");
        _test.Eq(fixture.Enemy.GetCurrentHp(), enemyHp, "Starting the domain deals no burst damage.");
        _test.Eq(fixture.Ally.GetCurrentHp(), allyHp, "Starting the domain heals nobody.");
        _test.Eq(DamageAuraReduction(fixture, fixture.Ally), 6, "Daily DR6 replaces permanent DR3 instead of summing to nine.");
        _test.True(fixture.Entry("burst_exalted").IsSelectable, "Domain does not consume the battle burst.");
        fixture.State.timeline.current_tu += 300;
        _test.Eq(DamageAuraReduction(fixture, fixture.Ally), 3, "At absolute expiry protection falls back to permanent DR3.");
    }

    private void BurstFreezesMixedTeamRecipients()
    {
        using var fixture = new Fixture();
        fixture.PrepareRecipientOrder();
        foreach (var ally in fixture.Allies) ally.SetStatusEffect(new BattleStatusEffectState { status_id = "poisoned", stacks = 1, duration = 180 });
        using (fixture.Cast("burst_exalted", fixture.Source.GetAnchorCoord())) { }
        for (int index = 0; index < 4; index++)
        {
            _test.Eq(fixture.Allies[index].GetCurrentHp(), (index + 1) * 20 + 60, "Upgraded burst heals the frozen four recipients for 30 percent without Willpower or normal-spell amplification.");
            _test.True(fixture.Allies[index].HasStatusEffect("poisoned"), "Burst has no undeclared cleanse.");
        }
        _test.Eq(fixture.Allies[4].GetCurrentHp(), 100, "Fifth ally is outside the four-recipient cap.");
        _test.True(fixture.Enemy.GetCurrentHp() < 200 && fixture.SecondEnemy.GetCurrentHp() < 200, "Mixed burst damages both undead and ordinary enemies.");
        _test.False(fixture.Source.HasStatusEffect("lightbringer_domain"), "Even the upgraded burst does not create a daily domain.");
        _test.True(fixture.Entry("domain").IsSelectable, "Battle burst preserves daily prayer.");
    }

    private void SinglePieceGroupStatusesUseFourRecipients()
    {
        using var fixture = new Fixture();
        fixture.PrepareRecipientOrder();
        fixture.Allies[4].SetCurrentHp(200);
        fixture.Allies[4].SetStatusEffect(new BattleStatusEffectState { status_id = "frightened", stacks = 1, duration = 180, undispellable = true });
        using (fixture.Cast("mass_heal", fixture.Source.GetAnchorCoord())) { }
        _test.False(fixture.Allies[4].HasStatusEffect("frightened"), "Full-health frightened ally has first priority and exact removal bypasses general dispel protection.");
        _test.Eq(fixture.Allies[3].GetCurrentHp(), 80, "Fourth injured ally is displaced by the frightened ally.");
        for (int i = 0; i < 3; i++) _test.Eq(fixture.Allies[i].GetCurrentHp(), (i + 1) * 20 + 40, "Other recipients are selected by HP ratio and healed for 20 percent.");
    }

    private void ShieldProtectsTheChosenAlly()
    {
        using var fixture = new Fixture();
        foreach (string id in new[] { "frightened", "poisoned", "blind", "marked" })
            fixture.Ally.SetStatusEffect(new BattleStatusEffectState { status_id = id, stacks = 1, duration = 180, undispellable = true });
        fixture.Ally.SetStatusEffect(new BattleStatusEffectState { status_id = "healing_lock", stacks = 1, heal_multiplier_percent = 0 });
        using (fixture.Cast("cleanse", fixture.Ally)) { }
        _test.False(fixture.Ally.HasStatusEffect("frightened") || fixture.Ally.HasStatusEffect("poisoned") || fixture.Ally.HasStatusEffect("blind"), "Guardian ring clears every listed exact kind even at full HP and under healing lock.");
        _test.True(fixture.Ally.HasStatusEffect("marked"), "Exact cleanse preserves unlisted marked.");
        _test.Eq(fixture.Ally.GetCurrentHp(), 200, "Guardian ring is a pure cleanse without healing.");
    }

    private void SingleTargetHealCleanseAndRevive()
    {
        using var fixture = new Fixture();
        fixture.Ally.SetCurrentHp(10);
        using (fixture.Cast("touch", fixture.Ally)) { }
        _test.Eq(fixture.Ally.GetCurrentHp(), 40, "V2 touch heals exactly 15 percent with no Willpower or normal-spell bonus.");
        fixture.Ally.SetStatusEffect(new BattleStatusEffectState { status_id = "poisoned", stacks = 1, duration = 180 });
        fixture.Ally.SetStatusEffect(new BattleStatusEffectState { status_id = "frightened", stacks = 1, duration = 180 });
        using (fixture.Cast("rescue", fixture.Ally)) { }
        _test.Eq(fixture.Ally.GetCurrentHp(), 90, "Rescue heals exactly 25 percent.");
        _test.False(fixture.Ally.HasStatusEffect("poisoned") || fixture.Ally.HasStatusEffect("frightened"), "Rescue removes both declared states.");
        using var candle = new Fixture();
        candle.Ally.SetCurrentHp(10);
        using (candle.Cast("candle_heal", candle.Ally)) { }
        _test.Eq(candle.Ally.GetCurrentHp(), 80, "Candle heals exactly 35 percent.");
    }

    private void SinglePieceOffenseAndWard()
    {
        using var fixture = new Fixture();
        using (fixture.Cast("purification", fixture.Enemy.GetAnchorCoord())) { }
        _test.True(fixture.Enemy.GetCurrentHp() < 200 && fixture.Enemy.HasStatusEffect("blind"), "Purification damages and blinds failed-save undead.");
        _test.Eq(fixture.SecondEnemy.GetCurrentHp(), 200, "Purification excludes ordinary humanoids in its cone.");
    }

    private void MixedBurstStopsOnSynchronousSourceDeathButPreservesSettledResults()
    {
        using (var fixture = new Fixture())
        {
            fixture.PrepareRecipientOrder();
            fixture.DamageResolver.AfterResolution = (source, target) => { if (target.faction_id == "enemy") source.MarkDead(); };
            using (fixture.Cast("burst_exalted", fixture.Source.GetAnchorCoord())) { }
            _test.False(fixture.Source.IsAlive(), "Synchronous first-target hook kills the source.");
            _test.True(fixture.Enemy.GetCurrentHp() < 200, "First target damage remains committed.");
            _test.Eq(fixture.SecondEnemy.GetCurrentHp(), 200, "Later enemy resolution stops after synchronous source death.");
            _test.Eq(fixture.Ally.GetCurrentHp(), 20, "Frozen friendly healing stops after synchronous source death.");
        }
        using (var fixture = new Fixture())
        {
            fixture.PrepareRecipientOrder();
            Action pending = null;
            var coordinator = fixture.Runtime._attackActionCoordinator;
            var originalComplete = coordinator.RootCompleted;
            coordinator.RootCompleted = (root, batch) =>
            {
                originalComplete?.Invoke(root, batch);
                var reaction = pending; pending = null; reaction?.Invoke();
            };
            fixture.DamageResolver.AfterResolution = (source, target) => { if (target.faction_id == "enemy") pending = source.MarkDead; };
            using (fixture.Cast("burst_exalted", fixture.Source.GetAnchorCoord())) { }
            _test.False(fixture.Source.IsAlive(), "Queued root-end reaction eventually kills the source.");
            _test.True(fixture.Enemy.GetCurrentHp() < 200 && fixture.SecondEnemy.GetCurrentHp() < 200, "Both enemy targets finish before queued reactions drain.");
            _test.Eq(fixture.Ally.GetCurrentHp(), 80, "Already completed friendly healing survives root-end source death.");
        }
    }

    private static BattleAttackCheckPolicyContext AttackContext(Fixture fixture, BattleUnitState attacker,
        BattleUnitState target) => fixture.Runtime.GetAttackCheckPolicyService().BuildSkillDefinitionAttackContext(
            fixture.State, attacker, target, fixture.Snapshot.Skills["basic_attack"], "lightbringer", "lightbringer", false);
    private static int AttackBonus(Fixture fixture, BattleUnitState attacker, BattleUnitState target) =>
        fixture.Runtime.GetAttackCheckPolicyService().BuildModifierBundle(AttackContext(fixture, attacker, target)).TotalBonus;
    private static int ArmorClassBonus(Fixture fixture, BattleUnitState target) =>
        fixture.Runtime.GetEquipmentAbilityRuntimeService().AttackCheckQuery.CollectAttackDefenseAdjustment(
            AttackContext(fixture, fixture.SecondEnemy, target)).ArmorClassBonus;
    private static int SaveAuraBonus(Fixture fixture, BattleUnitState target) => BattleEquipmentCheckAuraRules.CollectSaveBonus(
        new BattleEquipmentSaveModifierContext { BattleState = fixture.State, TargetUnit = target,
            SourceUnit = fixture.SecondEnemy, SaveTag = "magic" },
        fixture.Runtime.GetEquipmentAbilityRuntimeService().SaveModifierQuery);
    private static int DamageAuraReduction(Fixture fixture, BattleUnitState target) =>
        fixture.Runtime.GetEquipmentAbilityRuntimeService().DamageQuery.CollectDamageReductions(new()
        {
            BattleState = fixture.State, SourceUnit = fixture.SecondEnemy, TargetUnit = target,
            DamageTag = "fire", DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
        }).Sum(value => value.Amount);

    private sealed class InspectDamageResolver : FixedRollDamageResolver
    {
        internal Action<BattleUnitState, BattleUnitState> AfterResolution;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
        {
            var result = base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { 1 }));
            AfterResolution?.Invoke(source, target);
            return result;
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly ContentSnapshot Snapshot;
        internal readonly InspectDamageResolver DamageResolver = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Source;
        internal readonly BattleUnitState[] Allies;
        internal BattleUnitState Ally => Allies[0];
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState SecondEnemy;

        internal Fixture()
        {
            Snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "lightbringer", display_name = "Lightbringer",
                progression = new UnitProgress { unit_id = "lightbringer", display_name = "Lightbringer" },
                equipment_state = new EquipmentState() };
            GearSetDefinition set = Snapshot.GearSets["lightbringer_set"];
            foreach (StringName itemId in set.MemberItemIds)
            {
                ItemDefinition item = Snapshot.Items[itemId];
                StringName slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, itemId, item.GetEquipmentSlotIdsTyped(),
                    EquipmentInstanceState.CreateInstance(itemId, "lightbringer-test:" + itemId));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements, Snapshot.Items,
                Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
            Runtime.setup(_characters, Snapshot.Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
                equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, DamageResolver);
            Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Source.SetAnchorCoord(new(3, 3)); Source.faction_id = "player"; Source.control_mode = "manual";
            Source.attribute_snapshot.SetValue("willpower", 18);
            Source.attribute_snapshot.SetValue("willpower_modifier", 4);
            Source.attribute_snapshot.SetValue("hp_max", 200); Source.SetCurrentHp(200);
            Vector2I[] coords = { new(4, 3), new(3, 4), new(2, 3), new(3, 2), new(4, 4) };
            Allies = coords.Select((coord, index) => Unit($"ally_{index}", "player", coord)).ToArray();
            Enemy = Unit("enemy_undead", "enemy", new(5, 3));
            Enemy.ReplaceCreatureTypeTagsTyped(new StringName[] { "undead" });
            SecondEnemy = Unit("enemy_humanoid", "enemy", new(5, 4));
            SecondEnemy.ReplaceCreatureTypeTagsTyped(new StringName[] { "humanoid" });
            State = BattleTestFixture.BuildFlatState("lightbringer_commands", new(12, 9));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Source }.Concat(Allies).ToArray(), new[] { Enemy, SecondEnemy });
            Runtime.SetupStateForTests(State); Prime();
        }

        internal void PrepareRecipientOrder()
        {
            for (int index = 0; index < Allies.Length; index++) Allies[index].SetCurrentHp((index + 1) * 20);
        }
        internal void RemoveSlot(StringName slot)
        {
            Source.GetEquipmentView().ClearSlot(slot);
            Runtime._unit_factory.RefreshEquipmentProjection(Source);
            Source.attribute_snapshot.SetValue("hp_max", 200); Source.SetCurrentHp(200);
            Source.attribute_snapshot.SetValue("willpower", 18); Source.attribute_snapshot.SetValue("willpower_modifier", 4);
            Prime();
        }
        internal void Prime()
        {
            Source.SetCurrentAp(3); Source.ResetPerTurnCharges();
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Source.unit_id;
            Runtime.OnEquipmentActivationAccepted(Source);
        }
        internal BattleAvailableSkillEntry EntryOrNull(string shortId) =>
            new BattleSkillAvailabilityService(Snapshot.Skills, Snapshot.EquipmentAbilityBindings, Snapshot.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = false,
                    IncludeEquipmentSkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                    WorldStep = 0, BattleState = State }).SkillEntries
                .SingleOrDefault(entry => entry.EntryRef.SkillId == "equipment_lightbringer_" + shortId);
        internal BattleAvailableSkillEntry Entry(string shortId) => EntryOrNull(shortId)
            ?? throw new InvalidOperationException("Missing production equipment entry: " + shortId);
        internal BattleEventBatch Cast(string shortId, BattleUnitState target)
        {
            Prime(); var entry = Entry(shortId);
            return Execute(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, entry.EntryRef.SkillId));
        }
        internal BattleEventBatch Cast(string shortId, Vector2I coord)
        {
            Prime(); var entry = Entry(shortId);
            var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = Source.unit_id,
                skill_entry_id = entry.EntryRef.SkillEntryId, skill_id = entry.EntryRef.SkillId, target_coord = coord };
            command.AddTargetCoord(coord);
            return Execute(command);
        }
        private BattleEventBatch Execute(BattleCommand command)
        {
            BattlePreview preview = Runtime.PreviewCommand(command);
            if (!preview.allowed) throw new InvalidOperationException($"{command.skill_id}: {string.Join(" | ", preview.LogLinesTyped)}");
            return Runtime.IssueCommand(command) ?? throw new InvalidOperationException("Production command returned no event batch.");
        }
        private static BattleUnitState Unit(string id, string faction, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 200);
            unit.attribute_snapshot.SetValue("hp_max", 200); unit.SetCurrentHp(200);
            unit.attribute_snapshot.SetValue("agility", 10); unit.attribute_snapshot.SetValue("strength", 10);
            unit.attribute_snapshot.SetValue("willpower", 10); unit.attribute_snapshot.SetValue("constitution", 10);
            unit.attribute_snapshot.SetValue("armor_class", 10);
            return unit;
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
