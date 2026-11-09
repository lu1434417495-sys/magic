using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_abyss_gazer_commands_regression : LifecycleTestSceneTree
{
    private static readonly StringName RitualSkillId = "equipment_abyss_gazer_gaze_into_abyss";
    private static readonly StringName WhisperSkillId = "equipment_abyss_gazer_abyssal_whisper";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RitualPreviewAndOccupiedRejectionDoNotMutateLiveState();
            EquipmentWillActionConsumesOnlyTheSelectedInsight();
            NormalGroundSpellConsumesAnAreaTargetAndRefundsActualCost();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }

        RequestTestExit(_test.Finish("Abyss Gazer production command regression"));
    }

    private void RitualPreviewAndOccupiedRejectionDoNotMutateLiveState()
    {
        using var fixture = new AbyssGazerCommandFixture();
        Vector2I freeCoord = new(4, 4);
        int initialUnitCount = fixture.State.GetUnitsTyped().Count;
        int initialAp = fixture.Wearer.GetCurrentAp();

        BattleCommand previewCommand = fixture.GroundCommand(RitualSkillId, freeCoord);
        BattlePreview preview = fixture.Runtime.PreviewCommand(previewCommand);
        _test.True(preview.allowed,
            $"Production ten-piece ritual should preview a free cell as legal. logs={JoinLogs(preview)}");
        _test.Eq(fixture.State.GetUnitsTyped().Count, initialUnitCount,
            "Ritual preview must not add a summon to the live battle state.");
        _test.Eq(fixture.Wearer.GetCurrentAp(), initialAp,
            "Ritual preview must not spend live AP.");
        _test.Eq(fixture.Wearer.EquipmentRitualState.Phase, BattleEquipmentRitualPhase.Inactive,
            "Ritual preview must not begin the live ritual token.");

        BattleCommand occupiedCommand = fixture.GroundCommand(RitualSkillId, fixture.Enemy.GetAnchorCoord());
        BattlePreview occupiedPreview = fixture.Runtime.PreviewCommand(occupiedCommand);
        _test.False(occupiedPreview.allowed,
            "Production ritual should reject an occupied destination during preview.");
        using (BattleEventBatch rejected = fixture.Runtime.IssueCommand(occupiedCommand))
        {
            _test.Eq(fixture.Wearer.GetCurrentAp(), initialAp,
                $"An occupied ritual destination must not spend AP. logs={JoinLogs(rejected)}");
            _test.Eq(fixture.State.GetUnitsTyped().Count, initialUnitCount,
                "An occupied ritual destination must not create a summon.");
            _test.Eq(fixture.Wearer.EquipmentRitualState.Phase, BattleEquipmentRitualPhase.Inactive,
                "An occupied ritual destination must not begin ritual state.");
        }

        BattleCommand liveCommand = fixture.GroundCommand(RitualSkillId, freeCoord);
        using BattleEventBatch committed = fixture.Runtime.IssueCommand(liveCommand);
        BattleUnitState summon = fixture.State.GetUnitsTyped()
            .SingleOrDefault(unit => unit?.ai_blackboard?.summoned == true
                && unit.ai_blackboard.summon_source_unit_id == fixture.Wearer.unit_id);
        _test.True(summon != null,
            $"A legal production ritual command should create one owned summon. logs={JoinLogs(committed)}");
        _test.Eq(summon?.GetAnchorCoord() ?? new Vector2I(-1, -1), freeCoord,
            "The ritual summon should occupy the formally selected free cell.");
        _test.Eq(fixture.Wearer.GetCurrentAp(), initialAp - 3,
            "A committed ritual should pay its production 3 AP cost exactly once.");
        _test.Eq(fixture.Wearer.EquipmentRitualState.Phase, BattleEquipmentRitualPhase.Active,
            "A committed ritual should begin the live ritual state.");
        _test.Eq(fixture.Wearer.EquipmentRitualState.SummonUnitId, summon?.unit_id ?? new StringName(""),
            "The ritual token should own the summon created by the formal command.");
        BattleEquipmentRuntimeStatusSnapshot ritualStatus =
            fixture.Runtime.QueryEquipmentRuntimeStatus(fixture.Wearer);
        _test.True(ritualStatus.RitualRemainingTu > 0,
            "The formal HUD query should expose the active ritual's remaining TU.");
        _test.Eq(ritualStatus.ObservationRadius, 6,
            "The formal HUD query should expose the bounded six-cell observation sense.");
        _test.True(ritualStatus.ObservationOwnerOnlyAttackBenefit,
            "The observation snapshot must state that its attack benefit belongs to the wearer.");
    }

    private void EquipmentWillActionConsumesOnlyTheSelectedInsight()
    {
        using var fixture = new AbyssGazerCommandFixture();
        int now = fixture.State.timeline.current_tu;
        fixture.Wearer.EquipmentInsightState.Marks[fixture.Enemy.unit_id] = now + 120;
        fixture.Wearer.EquipmentInsightState.Marks[fixture.SecondEnemy.unit_id] = now + 120;

        BattleEquipmentRuntimeStatusSnapshot insightStatus =
            fixture.Runtime.QueryEquipmentRuntimeStatus(fixture.Wearer);
        _test.Eq(insightStatus.ObservableInsightCount, 2,
            "The formal HUD query should count currently observable insight marks.");
        _test.Eq(insightStatus.NearestInsightExpiryRemainingTu, 120,
            "The formal HUD query should expose the nearest observable expiry without target identity.");

        BattleCommand command = fixture.UnitCommand(WhisperSkillId, fixture.Enemy);
        command.equipment_insight_target_id = fixture.Enemy.unit_id;
        int initialAp = fixture.Wearer.GetCurrentAp();
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);

        _test.Eq(fixture.Wearer.GetCurrentAp(), initialAp - 2,
            $"The formal production whisper command should pay its 2 AP cost. logs={JoinLogs(batch)}");
        _test.False(fixture.Wearer.EquipmentInsightState.Marks.ContainsKey(fixture.Enemy.unit_id),
            "The selected enemy's active insight should be consumed by the equipment Will save.");
        _test.True(fixture.Wearer.EquipmentInsightState.Marks.TryGetValue(
                fixture.SecondEnemy.unit_id, out int untouchedExpiry) && untouchedExpiry == now + 120,
            "The equipment action should preserve an unselected insight mark.");
        _test.Eq(fixture.Wearer.EquipmentInsightState.Marks.Count, 1,
            "An equipment-triggered Will action must not create a replacement insight mark.");
    }

    private static string JoinLogs(BattlePreview preview) =>
        preview == null ? "<null>" : string.Join(" | ", preview.LogLinesTyped);

    private static string JoinLogs(BattleEventBatch batch) =>
        batch == null ? "<null>" : string.Join(" | ", batch.log_lines);

    private void NormalGroundSpellConsumesAnAreaTargetAndRefundsActualCost()
    {
        using var fixture = new AbyssGazerCommandFixture();
        fixture.Wearer.AddKnownActiveSkill("mage_sleep_dust");
        fixture.Wearer.SetKnownSkillLevelTyped("mage_sleep_dust", 0);
        int now = fixture.State.timeline.current_tu;
        fixture.Wearer.EquipmentInsightState.Marks[fixture.Enemy.unit_id] = now + 120;
        fixture.Wearer.EquipmentInsightState.Marks[fixture.SecondEnemy.unit_id] = now + 120;
        var command = fixture.GroundCommand("mage_sleep_dust", new Vector2I(5, 4));
        command.equipment_insight_target_id = fixture.Enemy.unit_id;
        var frozen = fixture.Runtime.CaptureEquipmentInsightCommandCast(fixture.Wearer, command);
        _test.Eq(frozen.InsightTargetId, fixture.Enemy.unit_id,
            "An AOE mark candidate comes from expanded effect cells, not only the submitted anchor.");
        var preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "The production sleep AOE should be legal: " + JoinLogs(preview));
        _test.True(fixture.Wearer.EquipmentInsightState.Marks.ContainsKey(fixture.Enemy.unit_id),
            "Normal AOE preview preserves the live insight.");
        using var batch = fixture.Runtime.IssueCommand(command);
        _test.Eq(fixture.Wearer.GetCurrentMp(), 64,
            "60 MP becomes 45 paid, then refunds 9 only after insight consumption: " + JoinLogs(batch));
        _test.False(fixture.Wearer.EquipmentInsightState.Marks.ContainsKey(fixture.Enemy.unit_id),
            "The formally executed AOE consumes its frozen non-anchor target.");
        _test.True(fixture.Wearer.EquipmentInsightState.Marks.TryGetValue(fixture.SecondEnemy.unit_id, out int expires)
            && expires == now + 120, "A consuming AOE does not refresh another target's mark.");
    }
}

internal sealed class AbyssGazerCommandFixture : IDisposable
{
    private readonly PartyState _party = new();
    private readonly CharacterManagementModule _characters = new();
    private readonly List<BattleCommand> _commands = new();

    internal ContentSnapshot Snapshot { get; } = GameSessionTestFactory.GetProcessSnapshot();
    internal BattleRuntimeModule Runtime { get; } = new();
    internal BattleState State => Runtime.GetState();
    internal BattleUnitState Wearer { get; }
    internal BattleUnitState Enemy { get; }
    internal BattleUnitState SecondEnemy { get; }

    internal AbyssGazerCommandFixture()
    {
        _party.SetMemberState(new PartyMemberState
        {
            member_id = "hero",
            display_name = "深渊凝视者",
            progression = new UnitProgress { unit_id = "hero", display_name = "深渊凝视者" },
            equipment_state = BuildProductionSet(),
        });
        _party.active_member_ids.Add("hero");
        _party.leader_member_id = "hero";
        _characters.setup(_party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements,
            Snapshot.Items, Snapshot.Quests, Snapshot.Traits, null,
            new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime.setup(_characters, Snapshot.Skills, item_defs: Snapshot.Items,
            trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);

        Wearer = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
        Wearer.faction_id = "player";
        Wearer.control_mode = "manual";
        Wearer.SetAnchorCoord(new(3, 3));
        Wearer.HighestProfessionRank = 15;
        Wearer.attribute_snapshot.SetValue("hp_max", 300);
        Wearer.attribute_snapshot.SetValue("mp_max", 100);
        Wearer.attribute_snapshot.SetValue("stamina_max", 100);
        Wearer.attribute_snapshot.SetValue("intelligence", 18);
        Wearer.SetCombatResources(300, 100, 100, 0, 3, 4);
        Wearer.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));

        Enemy = BuildEnemy("enemy", new(5, 3));
        SecondEnemy = BuildEnemy("enemy_two", new(6, 3));
        BattleState state = BattleTestFixture.BuildFlatState("abyss_gazer_commands", new(12, 12));
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
            new Godot.Collections.Dictionary { ["world_step"] = 3 }));
        BattleTestFixture.InstallUnits(state, new[] { Wearer }, new[] { Enemy, SecondEnemy });
        Runtime.SetupStateForTests(state);
        Wearer.ResetPerTurnCharges();
        Wearer.ResetTurnStateForTurnStartTyped();
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = Wearer.unit_id;
    }

    internal BattleCommand GroundCommand(StringName skillId, Vector2I coord)
    {
        BattleAvailableSkillEntry entry = EquipmentSkill(skillId);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = Wearer.unit_id,
            skill_id = entry.EntryRef.SkillId,
            skill_entry_id = entry.EntryRef.SkillEntryId,
            target_coord = coord,
        };
        command.AddTargetCoord(coord);
        _commands.Add(command);
        return command;
    }

    internal BattleCommand UnitCommand(StringName skillId, BattleUnitState target)
    {
        BattleAvailableSkillEntry entry = EquipmentSkill(skillId);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = Wearer.unit_id,
            skill_id = entry.EntryRef.SkillId,
            skill_entry_id = entry.EntryRef.SkillEntryId,
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        _commands.Add(command);
        return command;
    }

    private EquipmentState BuildProductionSet()
    {
        IReadOnlyList<StringName> itemIds = Snapshot.GearSets["abyss_gazer_set"].MemberItemIds;
        if (itemIds.Count != 10)
            throw new InvalidOperationException($"abyss_gazer_set expected 10 production items, found {itemIds.Count}.");
        var equipment = new EquipmentState();
        foreach (StringName itemId in itemIds)
        {
            ItemDefinition item = Snapshot.Items[itemId];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                item.ItemId, "abyss-gazer:" + item.ItemId);
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            equipment.SetEquippedEntry(item.EquipmentSlotIds[0], item.ItemId,
                item.GetEquipmentSlotIdsTyped(), instance);
        }
        return equipment;
    }

    private BattleAvailableSkillEntry EquipmentSkill(StringName skillId) =>
        new BattleSkillAvailabilityService(Snapshot.Skills, Snapshot.EquipmentAbilityBindings, Snapshot.Items)
            .BuildView(new BattleSkillAvailabilityQuery
            {
                User = Wearer,
                IncludeKnownSkills = true,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = State.GetEnvironmentSnapshot().WorldStep,
                BattleState = State,
            }).SkillEntries.Single(entry => entry.EntryRef.SkillId == skillId);

    private static BattleUnitState BuildEnemy(string id, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, "enemy", coord, currentHp: 300);
        unit.attribute_snapshot.SetValue("hp_max", 300);
        unit.attribute_snapshot.SetValue("willpower", 8);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    public void Dispose()
    {
        foreach (BattleCommand command in _commands)
            BattleTestFixture.DisposeBattleCommand(command);
        BattleTestFixture.DisposeBattleFixture(Runtime, Runtime.GetState());
        _characters.Dispose();
    }
}
