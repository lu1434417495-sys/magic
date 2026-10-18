using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_dawn_paladin_set_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionFearImmunity();
            TestProductionRingTransferAndDetachedUsage();
            TestProductionRescueFormulaAndSourceRemoval();
            TestProductionRescuePriorityAndChestFallback();
            TestProductionRescueRejectsFatalFriendlyAndAlreadyLowDamage();
            TestProductionHelmetAndTrinketCheckAuras();
            TestProductionSetCheckAurasUseHighestCandidate();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Dawn Paladin production battle regression"));
    }

    private void TestProductionFearImmunity()
    {
        using var fixture = new Fixture();
        BattleUnitState wearer = fixture.Equip(7, 9); // actual ring and badge through the ally factory
        BattleUnitState enemy = Unit("enemy", "enemy", new(2, 1), 300);
        BattleState state = fixture.Start(wearer, enemy);
        _test.True(BattleSaveResolver.IsImmune(wearer, "frightened"), "The actual badge projects wearer fear immunity.");
        foreach (string tag in new[] { "", "frightened", "dragon_frightful_presence" })
        {
            foreach (int dc in new[] { 0, 30 })
            {
                var fear = TestSkillDefinitionProjection.BuildEffect("status", statusId: "frightened",
                    durationTu: 60, power: 1, saveDc: dc, saveAbility: "willpower", saveTag: tag);
                AttackEffectResolutionResult result = fixture.Runtime.GetDamageResolver().ResolveEffects(
                    enemy, wearer, new[] { fear }, DamageResolutionContext.Empty().WithBattleState(state)
                        .WithSaveRollOverrides(new[] { 1, 1 }));
                _test.False(wearer.HasStatusEffect("frightened"), $"Fear immunity blocks status tag='{tag}', DC={dc}.");
                _test.False(result.SaveResults.Any(x => x.WasRerolled), "Immune fear does not spend the ring reroll.");
            }
        }
        int before = wearer.GetCurrentHp();
        fixture.Runtime.GetDamageResolver().ResolveEffects(enemy, wearer,
            new[] { Damage(12), TestSkillDefinitionProjection.BuildEffect("status", statusId: "frightened", durationTu: 60) },
            DamageResolutionContext.Empty().WithBattleState(state));
        _test.Eq(wearer.GetCurrentHp(), before - 12, "Fear immunity must not cancel the same skill's independent damage.");
        _test.True(Save(fixture, state, enemy, wearer, 1, 2).WasRerolled,
            "The first later non-immune failed save still owns the battle reroll.");
    }

    private void TestProductionRingTransferAndDetachedUsage()
    {
        using var fixture = new Fixture();
        BattleUnitState first = fixture.Equip(7);
        BattleUnitState enemy = Unit("enemy", "enemy", new(2, 1), 300);
        BattleState state = fixture.Start(first, enemy);
        _test.False(Save(fixture, state, enemy, first, 20).WasRerolled, "Initial success does not consume the actual ring.");
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(state);
        _test.True(Save(fixture, detached.State, detached.GetUnit(enemy.unit_id), detached.GetUnit(first.unit_id), 1, 2).WasRerolled,
            "An independent detached execution can consume its own copied allowance.");
        _test.Eq(state.CaptureEquipmentPeriodUses().Count, 0, "Detached ring usage cannot mutate the live battle ledger.");
        _test.True(Save(fixture, state, enemy, first, 1, 2).WasRerolled, "The real first failure consumes exactly one actual ring use.");
        _test.Eq(state.CaptureEquipmentPeriodUses().Single().UsedCount, 1, "Battle ledger records one use by physical instance.");

        BattleUnitState recipient = Unit("recipient", "player", new(1, 2), 300);
        first.CaptureEquipmentAbilityProjectionSeedTyped().ApplyTo(recipient);
        recipient.SetEquipmentView(first.GetEquipmentView().DuplicateState());
        first.ClearEquipmentAbilityProjectionTyped();
        first.SetEquipmentView(new EquipmentState());
        state.SetUnit(recipient);
        first.MarkDead();
        _test.False(Save(fixture, state, enemy, recipient, 1, 20).WasRerolled,
            "Transferring the same ring after use and killing its previous owner cannot refresh it.");
        BattleDetachedPreviewState spentPreview = BattleDetachedPreviewState.Create(state);
        _test.False(Save(fixture, spentPreview.State, spentPreview.GetUnit(enemy.unit_id), spentPreview.GetUnit(recipient.unit_id), 1, 20).WasRerolled,
            "Preview clones carry the exhausted instance allowance.");
        BattleState next = fixture.Start(recipient, enemy);
        _test.True(Save(fixture, next, enemy, recipient, 1, 2).WasRerolled,
            "A new battle restores the instance allowance without persistent per-battle save data.");
    }

    private void TestProductionRescueFormulaAndSourceRemoval()
    {
        using var fixture = new Fixture();
        BattleUnitState wearer = fixture.Equip(Enumerable.Range(0, 8).ToArray());
        wearer.attribute_snapshot.SetValue("willpower_modifier", 4);
        BattleUnitState hurt = Unit("hurt", "player", new(1, 2), 300);
        BattleUnitState low = Unit("low", "player", new(2, 1), 50);
        BattleUnitState high = Unit("high", "player", new(2, 2), 1000);
        BattleUnitState enemy = Unit("enemy", "enemy", new(3, 2), 300);
        BattleState state = fixture.Start(new[] { wearer, hurt, low, high }, new[] { enemy });
        hurt.SetCurrentHp(120);
        fixture.Runtime.GetDamageResolver().ResolveEffects(enemy, hurt, new[] { Damage(1) },
            DamageResolutionContext.Empty().WithBattleState(state));
        _test.Eq(hurt.GetCurrentHp(), 119, "The production eight-piece trigger uses the exact 40% crossing.");
        _test.Eq(BattleTemporaryHitPointService.Read(hurt, 0).Remaining, 72, "Eight-piece pool uses target H=300 and holder W=4: 60+12.");
        _test.Eq(BattleTemporaryHitPointService.Read(low, 0).Remaining, 40, "Low-HP ally receives the configured minimum of 40.");
        _test.Eq(BattleTemporaryHitPointService.Read(high, 0).Remaining, 120, "High-HP ally receives the configured maximum of 120.");
        wearer.ClearEquipmentAbilityProjectionTyped();
        wearer.MarkDead();
        _test.Eq(BattleTemporaryHitPointService.Read(hurt, 0).Remaining, 72, "Already granted protection survives source unequip and death.");
        _test.Eq(BattleTemporaryHitPointService.Read(hurt, 179).Remaining, 72, "The actual rescue pool lasts through TU179.");
        _test.Eq(BattleTemporaryHitPointService.Read(hurt, 180).Remaining, 0, "The actual rescue pool expires exactly at TU180.");
    }

    private void TestProductionRescuePriorityAndChestFallback()
    {
        using var fixture = new Fixture();
        BattleUnitState wearer = fixture.Equip(Enumerable.Range(0, 8).ToArray());
        wearer.attribute_snapshot.SetValue("willpower_modifier", 4);
        BattleUnitState enemy = Unit("priority_enemy", "enemy", new(2, 1), 300);
        BattleState state = fixture.Start(wearer, enemy);

        wearer.SetCurrentHp(120);
        fixture.Runtime.GetDamageResolver().ResolveEffects(
            enemy,
            wearer,
            new[] { Damage(46) },
            DamageResolutionContext.Empty().WithBattleState(state)
        );
        _test.Eq(wearer.GetCurrentHp(), 74,
            "One production hit should cross both the eight-piece 40% and chest 25% thresholds.");
        _test.Eq(BattleTemporaryHitPointService.Read(wearer, 0).Remaining, 72,
            "The priority-200 eight-piece pool must win over the priority-100 chest pool.");
        _test.Eq(EightPieceUsesRemaining(wearer), 0,
            "The winning eight-piece rescue consumes its stable battle allowance.");
        _test.Eq(ChestUsageCount(wearer, state), 0,
            "A losing chest candidate must not consume its persistent daily allowance.");

        BattleTemporaryHitPointService.Clear(wearer);
        wearer.SetCurrentHp(75);
        fixture.Runtime.GetDamageResolver().ResolveEffects(
            enemy,
            wearer,
            new[] { Damage(1) },
            DamageResolutionContext.Empty().WithBattleState(state)
        );
        _test.Eq(wearer.GetCurrentHp(), 74,
            "The later hit should be a fresh exact 25% chest crossing in the same battle.");
        _test.Eq(BattleTemporaryHitPointService.Read(wearer, 0).Remaining, 44,
            "After the eight-piece use is exhausted, the production chest must fall back to its H300/W4 pool of 44.");
        _test.Eq(ChestUsageCount(wearer, state), 1,
            "The successful fallback consumes exactly one chest daily use.");
    }

    private void TestProductionRescueRejectsFatalFriendlyAndAlreadyLowDamage()
    {
        using var fatalFixture = new Fixture();
        BattleUnitState fatalWearer = fatalFixture.Equip(Enumerable.Range(0, 8).ToArray());
        BattleUnitState fatalVictim = Unit("fatal_victim", "player", new(1, 2), 300);
        BattleUnitState fatalEnemy = Unit("fatal_enemy", "enemy", new(2, 2), 300);
        BattleState fatalState = fatalFixture.Start(
            new[] { fatalWearer, fatalVictim },
            new[] { fatalEnemy }
        );
        fatalVictim.SetCurrentHp(120);
        fatalFixture.Runtime.GetDamageResolver().ResolveEffects(
            fatalEnemy,
            fatalVictim,
            new[] { Damage(200) },
            DamageResolutionContext.Empty().WithBattleState(fatalState)
        );
        _test.False(fatalVictim.IsAlive(), "The fatal production probe must actually defeat the nearby ally.");
        _test.Eq(BattleTemporaryHitPointService.Read(fatalVictim, 0).Remaining, 0,
            "A defeated threshold-crossing ally must not receive a rescue pool.");
        AssertNoProductionRescueUsage(
            fatalWearer,
            fatalState,
            "Fatal damage must not grant or consume either production rescue."
        );

        using var friendlyFixture = new Fixture();
        BattleUnitState friendlyWearer = friendlyFixture.Equip(Enumerable.Range(0, 8).ToArray());
        BattleUnitState friendlySource = Unit("friendly_source", "player", new(2, 1), 300);
        BattleState friendlyState = friendlyFixture.Start(
            new[] { friendlyWearer, friendlySource },
            Array.Empty<BattleUnitState>()
        );
        friendlyWearer.SetCurrentHp(120);
        friendlyFixture.Runtime.GetDamageResolver().ResolveEffects(
            friendlySource,
            friendlyWearer,
            new[] { Damage(1) },
            DamageResolutionContext.Empty().WithBattleState(friendlyState)
        );
        _test.Eq(friendlyWearer.GetCurrentHp(), 119,
            "The friendly-fire probe must cross the eight-piece threshold with real HP damage.");
        AssertNoProductionRescueUsage(
            friendlyWearer,
            friendlyState,
            "Friendly damage must not grant or consume either production rescue."
        );

        using var lowFixture = new Fixture();
        BattleUnitState lowWearer = lowFixture.Equip(Enumerable.Range(0, 8).ToArray());
        BattleUnitState lowEnemy = Unit("already_low_enemy", "enemy", new(2, 1), 300);
        BattleState lowState = lowFixture.Start(lowWearer, lowEnemy);
        lowWearer.SetCurrentHp(74);
        lowFixture.Runtime.GetDamageResolver().ResolveEffects(
            lowEnemy,
            lowWearer,
            new[] { Damage(1) },
            DamageResolutionContext.Empty().WithBattleState(lowState)
        );
        _test.Eq(lowWearer.GetCurrentHp(), 73,
            "The already-low probe must apply real enemy HP damage while staying below both thresholds.");
        AssertNoProductionRescueUsage(
            lowWearer,
            lowState,
            "Damage that starts below both thresholds must not grant or consume either rescue."
        );
    }

    private void AssertNoProductionRescueUsage(
        BattleUnitState wearer,
        BattleState state,
        string message
    )
    {
        _test.Eq(BattleTemporaryHitPointService.Read(wearer, state.timeline.current_tu).Remaining, 0, message);
        _test.Eq(EightPieceUsesRemaining(wearer), 1, message);
        _test.Eq(ChestUsageCount(wearer, state), 0, message);
    }

    private static int EightPieceUsesRemaining(BattleUnitState wearer) =>
        wearer.GetPerBattleChargeTyped(
            "equipment_scope::dawn_paladin_set::dawn.eight.rescue",
            1
        );

    private static int ChestUsageCount(BattleUnitState wearer, BattleState state)
    {
        EquipmentInstanceState chest = wearer
            ?.GetEquipmentView()
            ?.GetEquippedInstance("body");
        int worldStep = state?.GetEnvironmentSnapshot()?.WorldStep ?? -1;
        return EquipmentAbilityUsageRuntime.GetUsedCount(
            chest,
            "dawn.body.rescue",
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                worldStep
            )
        );
    }

    private void TestProductionHelmetAndTrinketCheckAuras()
    {
        using var helmetFixture = new Fixture();
        BattleUnitState helmet = helmetFixture.Equip(0);
        BattleUnitState fiend = Unit("helmet_fiend", "enemy", new(3, 1), 300);
        fiend.ReplaceCreatureTypeTagsTyped(new StringName[] { "fiend" });
        BattleState helmetState = helmetFixture.Start(helmet, fiend);
        _test.Eq(DynamicAttackAura(helmetFixture, helmetState, helmet, fiend), 1,
            "The production helmet grants its wearer +1 against fiends outside dawn.");
        SetWorldStep(helmetState, 2);
        _test.Eq(DynamicAttackAura(helmetFixture, helmetState, helmet, fiend), 2,
            "At dawn the production helmet's +2 candidate replaces, rather than stacks with, +1.");

        using var trinketFixture = new Fixture();
        BattleUnitState trinket = trinketFixture.Equip(8);
        BattleUnitState ally = Unit("trinket_ally", "player", new(4, 1), 300);
        BattleUnitState opponent = Unit("trinket_enemy", "enemy", new(6, 1), 300);
        BattleState trinketState = trinketFixture.Start(
            new[] { trinket, ally },
            new[] { opponent }
        );
        _test.Eq(DynamicAttackAura(trinketFixture, trinketState, ally, opponent), 0,
            "The production trinket has no attack aura outside dawn.");
        _test.Eq(DynamicSaveAura(trinketFixture, trinketState, ally, opponent, "magic"), 0,
            "The production trinket has no save aura outside dawn.");
        SetWorldStep(trinketState, 2);
        _test.Eq(DynamicAttackAura(trinketFixture, trinketState, ally, opponent), 1,
            "At dawn the production trinket reaches an ally exactly three cells away with +1 attack.");
        _test.Eq(DynamicSaveAura(trinketFixture, trinketState, ally, opponent, "magic"), 1,
            "At dawn the production trinket reaches the same ally with +1 to an ordinary save.");
    }

    private void TestProductionSetCheckAurasUseHighestCandidate()
    {
        using var fixture = new Fixture();
        BattleUnitState wearer = fixture.Equip(Enumerable.Range(0, 10).ToArray());
        BattleUnitState ally = Unit("aura_ally", "player", new(3, 1), 300);
        BattleUnitState fiend = Unit("aura_fiend", "enemy", new(5, 1), 300);
        BattleUnitState humanoid = Unit("aura_humanoid", "enemy", new(5, 2), 300);
        fiend.ReplaceCreatureTypeTagsTyped(new StringName[] { "fiend" });
        humanoid.ReplaceCreatureTypeTagsTyped(new StringName[] { "humanoid" });
        BattleState state = fixture.Start(
            new[] { wearer, ally },
            new[] { fiend, humanoid }
        );

        _test.Eq(DynamicAttackAura(fixture, state, ally, humanoid), 1,
            "The ten-piece production aura grants its nearby ally +1 attack outside dawn against any target.");
        _test.Eq(DynamicSaveAura(fixture, state, ally, humanoid, "magic"), 1,
            "The ten-piece production aura grants +1 to an ordinary save outside dawn.");
        _test.Eq(DynamicSaveAura(fixture, state, ally, humanoid, "frightened"), 2,
            "The five-piece fear aura takes the higher +2 over the ten-piece +1 instead of stacking.");
        _test.Eq(DynamicSaveAura(fixture, state, ally, humanoid, "charm"), 2,
            "The five-piece charm aura uses the same production +2 contract.");
        _test.Eq(DynamicAttackAura(fixture, state, wearer, fiend), 1,
            "Outside dawn, helmet, five-piece, and ten-piece +1 candidates remain one grouped +1.");

        SetWorldStep(state, 2);
        _test.Eq(DynamicAttackAura(fixture, state, wearer, fiend), 2,
            "At dawn the helmet +2 wins over all +1 attack candidates without stacking.");
        _test.Eq(DynamicAttackAura(fixture, state, ally, humanoid), 1,
            "At dawn the trinket and ten-piece all-target attack candidates remain a grouped +1.");
        _test.Eq(DynamicSaveAura(fixture, state, ally, humanoid, "frightened"), 2,
            "At dawn the five-piece +2 fear candidate remains higher than trinket and ten-piece +1 candidates.");
        _test.Eq(DynamicSaveAura(fixture, state, ally, humanoid, "magic"), 1,
            "At dawn ordinary-save +1 candidates take the group maximum rather than stacking to +2.");
    }

    private static int DynamicAttackAura(
        Fixture fixture,
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target
    )
    {
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill("dawn_aura_probe");
        BattleAttackCheckPolicyContext context = fixture.Runtime.GetAttackCheckPolicyService()
            .BuildSkillDefinitionAttackContext(
                state,
                attacker,
                target,
                skill,
                "dawn_aura_probe",
                "dawn_aura_probe",
                false
            );
        return fixture.Runtime.GetAttackCheckPolicyService()
            .BuildModifierBundle(context)
            .Breakdown
            .Where(spec => spec.source_domain == "equipment_ability_aura")
            .Sum(spec => spec.modifier_delta);
    }

    private static int DynamicSaveAura(
        Fixture fixture,
        BattleState state,
        BattleUnitState target,
        BattleUnitState source,
        StringName saveTag
    )
    {
        IBattleEquipmentCheckAuraQuery query = fixture.Runtime
            .GetEquipmentAbilityRuntimeService()
            .SaveModifierQuery as IBattleEquipmentCheckAuraQuery;
        return BattleEquipmentCheckAuraRules.SelectHighestPerGroup(
                query?.CollectSaveAuras(new BattleEquipmentSaveModifierContext
                {
                    SourceUnit = source,
                    TargetUnit = target,
                    BattleState = state,
                    SaveAbility = "agility",
                    SaveTag = saveTag,
                }) ?? Array.Empty<BattleEquipmentCheckAuraBonus>()
            )
            .Sum(candidate => candidate.Bonus);
    }

    private static void SetWorldStep(BattleState state, int worldStep) =>
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
            new Godot.Collections.Dictionary { ["world_step"] = worldStep }
        ));

    private static BattleSaveResult Save(Fixture fixture, BattleState state, BattleUnitState source,
        BattleUnitState target, params int[] rolls)
    {
        var runtime = fixture.Runtime.GetEquipmentAbilityRuntimeService();
        return BattleSaveResolver.ResolveSaveResult(source, target,
            TestSkillDefinitionProjection.BuildEffect("status", statusId: "pinned", durationTu: 30,
                saveDc: 19, saveAbility: "agility", saveTag: "magic"),
            BattleSaveContext.WithSaveRollOverrides(rolls).WithEquipmentSaveModifierPorts(
                state, runtime.SaveModifierQuery, runtime.SaveModifierSink, false));
    }

    private static CombatEffectDefinition Damage(int amount) =>
        TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_blunt", power: amount);

    private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: hp);
        unit.attribute_snapshot.SetValue("hp_max", hp);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ContentSnapshot _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        private readonly PartyState _party = new();
        private readonly CharacterManagementModule _characters = new();
        internal BattleRuntimeModule Runtime { get; } = new();

        internal Fixture()
        {
            _party.SetMemberState(new PartyMemberState { member_id = "hero", display_name = "Hero",
                progression = new UnitProgress { unit_id = "hero", display_name = "Hero" }, equipment_state = new() });
            _party.active_member_ids.Add("hero");
            _party.leader_member_id = "hero";
            _characters.setup(_party, _snapshot.Skills, _snapshot.Professions, _snapshot.Achievements,
                _snapshot.Items, _snapshot.Quests, _snapshot.Traits, null, new ProgressionIdentityCatalogData(), _snapshot.GearSets);
            Runtime.setup(_characters, _snapshot.Skills, item_defs: _snapshot.Items, trait_defs: _snapshot.Traits,
                equipment_ability_bindings: _snapshot.EquipmentAbilityBindings);
        }

        internal BattleUnitState Equip(params int[] indexes)
        {
            var equipment = new EquipmentState();
            var ids = _snapshot.GearSets["dawn_paladin_set"].MemberItemIds;
            foreach (int index in indexes)
            {
                ItemDefinition item = _snapshot.Items[ids[index]];
                EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(item.ItemId, "dawn:" + item.ItemId);
                instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
                instance.current_durability = 200;
                equipment.SetEquippedEntry(item.EquipmentSlotIds[0], item.ItemId, item.GetEquipmentSlotIdsTyped(), instance);
            }
            _party.GetMemberState("hero").equipment_state = equipment;
            BattleUnitState unit = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
            unit.faction_id = "player";
            unit.SetAnchorCoord(new(1, 1));
            unit.attribute_snapshot.SetValue("hp_max", 300);
            unit.SetCurrentHp(300);
            return unit;
        }

        internal BattleState Start(BattleUnitState wearer, BattleUnitState enemy) => Start(new[] { wearer }, new[] { enemy });
        internal BattleState Start(IReadOnlyList<BattleUnitState> allies, IReadOnlyList<BattleUnitState> enemies)
        {
            BattleState state = BattleTestFixture.BuildFlatState("dawn_production", new(8, 8));
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 3 }));
            BattleTestFixture.InstallUnits(state, allies, enemies);
            Runtime.SetupStateForTests(state);
            return state;
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime.GetState());
            _characters.Dispose();
        }
    }
}
