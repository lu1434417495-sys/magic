using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

// Stage 0b of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md:
// manual selection and HUD skill slots must consume granted-skill availability with the
// same item definitions that preview, commit and AI use.
public partial class run_equipment_granted_skill_selection_regression : LifecycleTestSceneTree
{
    private static readonly StringName GauntletItemId = "armor_phoenix_rebirth_hands";
    private static readonly StringName GauntletStrikeSkillId =
        "equipment_phoenix_rebirth_gauntlet_fire_strike";
    private static readonly StringName LunareclipseItemId = "weapon_unique_battleaxe_lunareclipse";
    private static readonly StringName ShadowstepSkillId =
        "weapon_axe_lunareclipse_eclipse_shadowstep";
    private static readonly StringName HeavyBodyItemId = "armor_phoenix_rebirth_body";
    private static readonly StringName RebirthRingItemId = "acc_phoenix_rebirth_ring_1";
    private static readonly StringName RebirthRingSkillId =
        "equipment_phoenix_rebirth_rebirth_ring_life_rekindle";
    private static readonly StringName BronzeSwordItemId = "bronze_sword";
    private static readonly StringName MainHandSlot = "main_hand";
    private static readonly StringName BodySlot = "body";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestPhoenixSelectAndResyncRespectGrantAvailability();
            TestLunareclipseSelectAndResyncRespectHeavyArmor();
            TestConditionOnlyGrantFailsAcrossSelectionHudAndCommit();
            TestGenericCastBlockKeepsPriorityOverGrantAvailability();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled equipment granted skill selection exception: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment granted skill selection regression"));
    }

    private void TestPhoenixSelectAndResyncRespectGrantAvailability()
    {
        using SelectionFixture fixture = SelectionFixture.Build(
            "phoenix_grant_selection",
            hp: 50,
            hpMax: 50,
            (new StringName("hands"), GauntletItemId)
        );

        AssertSlotEnabled(fixture, GauntletStrikeSkillId, "空手时凤凰火焰打击");
        AssertSelected(fixture, GauntletStrikeSkillId, "空手时凤凰火焰打击应可选。");

        fixture.SetEquipped(MainHandSlot, BronzeSwordItemId);
        AssertSlotDisabledByGrant(fixture, GauntletStrikeSkillId, "主手持武器时凤凰火焰打击");
        fixture.Selection.SyncSelectedBattleSkillState();
        AssertSelectionCleared(fixture, "主手装备武器后同步");

        AssertSelectionRejected(fixture, GauntletStrikeSkillId, "主手持武器时凤凰火焰打击");
        AssertBlockedEntryCannotPreviewOrCommit(
            fixture,
            GauntletStrikeSkillId,
            fixture.Enemy,
            "主手持武器时凤凰火焰打击"
        );

        fixture.SetEquipped(MainHandSlot, "");
        AssertSlotEnabled(fixture, GauntletStrikeSkillId, "卸下主手后凤凰火焰打击");
        AssertSelected(fixture, GauntletStrikeSkillId, "卸下主手后凤凰火焰打击应恢复可选。");
    }

    private void TestLunareclipseSelectAndResyncRespectHeavyArmor()
    {
        using SelectionFixture fixture = SelectionFixture.Build(
            "lunareclipse_grant_selection",
            hp: 80,
            hpMax: 80,
            (MainHandSlot, LunareclipseItemId)
        );

        AssertSlotEnabled(fixture, ShadowstepSkillId, "未穿重甲时月蚀影步");
        AssertSelected(fixture, ShadowstepSkillId, "未穿重甲时月蚀影步应可选。");

        fixture.SetEquipped(BodySlot, HeavyBodyItemId);
        AssertSlotDisabledByGrant(fixture, ShadowstepSkillId, "穿重甲时月蚀影步");
        fixture.Selection.SyncSelectedBattleSkillState();
        AssertSelectionCleared(fixture, "换上重甲后同步");
        AssertSelectionRejected(fixture, ShadowstepSkillId, "穿重甲时月蚀影步");
    }

    private void TestConditionOnlyGrantFailsAcrossSelectionHudAndCommit()
    {
        using SelectionFixture fixture = SelectionFixture.Build(
            "rebirth_ring_grant_selection",
            hp: 40,
            hpMax: 100,
            (new StringName("ring_1"), RebirthRingItemId)
        );

        AssertSlotEnabled(fixture, RebirthRingSkillId, "生命40%时生命重燃");
        AssertSelected(fixture, RebirthRingSkillId, "生命40%时生命重燃应可选。");

        fixture.Holder.SetCurrentHp(60);
        AssertSlotDisabledByGrant(fixture, RebirthRingSkillId, "生命60%时生命重燃");
        fixture.Selection.SyncSelectedBattleSkillState();
        AssertSelectionCleared(fixture, "生命升至60%后同步");
        AssertSelectionRejected(fixture, RebirthRingSkillId, "生命60%时生命重燃");
        AssertBlockedEntryCannotPreviewOrCommit(
            fixture,
            RebirthRingSkillId,
            fixture.Holder,
            "生命60%时生命重燃"
        );

        fixture.Holder.SetCurrentHp(40);
        AssertSlotEnabled(fixture, RebirthRingSkillId, "生命回到40%时生命重燃");
    }

    private void TestGenericCastBlockKeepsPriorityOverGrantAvailability()
    {
        using SelectionFixture fixture = SelectionFixture.Build(
            "phoenix_generic_block_priority",
            hp: 50,
            hpMax: 50,
            (new StringName("hands"), GauntletItemId)
        );
        fixture.Holder.SetCurrentAp(0);
        string genericReason = fixture.Runtime.GetSkillCastBlockMessage(
            fixture.Holder,
            GauntletStrikeSkillId
        );
        _test.True(
            !string.IsNullOrEmpty(genericReason)
                && genericReason != BattleSkillAvailabilityService.SkillEntryDisabledMessage,
            "AP为0时凤凰火焰打击应有普通施法阻止原因。"
        );

        BattleHudSkillSlotSnapshot genericOnly = fixture.FindHudSlot(GauntletStrikeSkillId);
        _test.True(
            genericOnly?.IsDisabled == true && genericOnly.DisabledReason == genericReason,
            "仅普通施法规则阻止时，HUD应保持原有的禁用原因。"
        );

        fixture.SetEquipped(MainHandSlot, BronzeSwordItemId);
        fixture.Holder.SetCurrentAp(0);
        _test.False(
            fixture.FindEntry(GauntletStrikeSkillId)?.IsSelectable ?? true,
            "主手持武器时凤凰火焰打击的availability entry应同时禁用。"
        );
        BattleHudSkillSlotSnapshot both = fixture.FindHudSlot(GauntletStrikeSkillId);
        _test.True(
            both?.IsDisabled == true && both.DisabledReason == genericReason,
            "普通规则与装备可用性同时阻止时，HUD应优先显示普通施法原因。"
        );
        BattleSelectionCommandResult result = fixture.SelectSkill(GauntletStrikeSkillId);
        _test.True(
            !result.Ok && result.Message == genericReason,
            "普通规则与装备可用性同时阻止时，选择应返回普通施法原因。"
        );
    }

    private void AssertSelected(SelectionFixture fixture, StringName skillId, string message)
    {
        BattleSelectionCommandResult result = fixture.SelectSkill(skillId);
        BattleAvailableSkillEntry entry = fixture.FindEntry(skillId);
        _test.True(
            result.Ok
                && entry != null
                && fixture.Port.SelectionState.selected_skill_id == skillId
                && fixture.Port.SelectionState.selected_skill_entry_id
                    == entry.EntryRef.SkillEntryId,
            $"{message} result={result.Message}"
        );
        fixture.Selection.SyncSelectedBattleSkillState();
        _test.Eq(
            fixture.Port.SelectionState.selected_skill_id,
            skillId,
            $"{message} 可用时同步不得清除选择。"
        );
    }

    private void AssertSelectionRejected(
        SelectionFixture fixture,
        StringName skillId,
        string label
    )
    {
        BattleSelectionCommandResult result = fixture.SelectSkill(skillId);
        _test.True(
            !result.Ok
                && result.Message == BattleSkillAvailabilityService.SkillEntryDisabledMessage
                && fixture.Port.LastStatus
                    == BattleSkillAvailabilityService.SkillEntryDisabledMessage,
            $"{label}应拒绝新的手动选择。 result={result.Message}"
        );
        AssertSelectionCleared(fixture, $"{label}拒绝选择后");
    }

    private void AssertSelectionCleared(SelectionFixture fixture, string label)
    {
        _test.True(
            fixture.Port.SelectionState.selected_skill_id == ""
                && fixture.Port.SelectionState.selected_skill_entry_id == "",
            $"{label}不得保留已禁用的装备技能选择。"
        );
    }

    private void AssertSlotEnabled(SelectionFixture fixture, StringName skillId, string label)
    {
        BattleAvailableSkillEntry entry = fixture.FindEntry(skillId);
        BattleHudSkillSlotSnapshot slot = fixture.FindHudSlot(skillId);
        _test.True(entry?.IsSelectable == true, $"{label}的availability entry应可选。");
        _test.True(
            slot != null && !slot.IsDisabled && slot.DisabledReason == "",
            $"{label}的HUD技能槽应启用。 reason={slot?.DisabledReason}"
        );
    }

    private void AssertSlotDisabledByGrant(
        SelectionFixture fixture,
        StringName skillId,
        string label
    )
    {
        BattleAvailableSkillEntry entry = fixture.FindEntry(skillId);
        _test.True(
            entry != null
                && !entry.IsSelectable
                && entry.DisabledReason == "equipment_skill_availability_blocked",
            $"{label}的availability entry应因装备条件禁用。 reason={entry?.DisabledReason}"
        );
        _test.Eq(
            fixture.Runtime.GetSkillCastBlockMessage(fixture.Holder, skillId),
            "",
            $"{label}只能由装备可用性阻止，普通施法规则必须允许。"
        );
        BattleHudSkillSlotSnapshot slot = fixture.FindHudSlot(skillId);
        _test.True(
            slot != null
                && slot.IsDisabled
                && slot.DisabledReason == BattleSkillAvailabilityService.SkillEntryDisabledMessage,
            $"{label}的HUD技能槽应禁用并显示入口不可用。 reason={slot?.DisabledReason}"
        );
    }

    private void AssertBlockedEntryCannotPreviewOrCommit(
        SelectionFixture fixture,
        StringName skillId,
        BattleUnitState target,
        string label
    )
    {
        BattleAvailableSkillEntry entry = fixture.FindEntry(skillId);
        BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
            fixture.Holder,
            target,
            entry,
            skillId
        );
        int holderHp = fixture.Holder.GetCurrentHp();
        int holderAp = fixture.Holder.GetCurrentAp();
        int enemyHp = fixture.Enemy.GetCurrentHp();

        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(
            preview != null
                && !preview.allowed
                && preview.LogLinesTyped.Contains(
                    BattleSkillAvailabilityService.SkillEntryDisabledMessage
                ),
            $"{label}的正式预览应拒绝。"
        );
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.True(
            batch != null
                && batch.LogLinesTyped.Contains(
                    BattleSkillAvailabilityService.SkillEntryDisabledMessage
                ),
            $"{label}的正式提交应返回拒绝日志。"
        );
        _test.True(
            fixture.Holder.GetCurrentHp() == holderHp
                && fixture.Holder.GetCurrentAp() == holderAp
                && fixture.Enemy.GetCurrentHp() == enemyHp,
            $"{label}被拒绝后不得改变HP或AP。"
        );
    }

    private sealed class SelectionFixture : IDisposable
    {
        private readonly CharacterManagementModule _characterManagement;
        private readonly BattleHudAdapter _hud = new();
        private int _hpMax;
        private bool _disposed;

        private SelectionFixture(
            CharacterManagementModule characterManagement,
            BattleRuntimeModule runtime,
            ContentSnapshot snapshot
        )
        {
            _characterManagement = characterManagement;
            Runtime = runtime;
            Snapshot = snapshot;
            Catalog = new SnapshotSkillCatalog(snapshot.Skills);
        }

        internal BattleRuntimeModule Runtime { get; }
        internal ContentSnapshot Snapshot { get; }
        internal SnapshotSkillCatalog Catalog { get; }
        internal BattleUnitState Holder { get; private set; }
        internal BattleUnitState Enemy { get; private set; }
        internal BattleState State { get; private set; }
        internal RuntimeSelectionPort Port { get; private set; }
        internal GameRuntimeBattleSelection Selection { get; private set; }

        internal static SelectionFixture Build(
            string battleId,
            int hp,
            int hpMax,
            params (StringName Slot, StringName ItemId)[] equipment
        )
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            PartyState party = BuildPartyState();
            PartyMemberState member = party.GetMemberState("hero");
            foreach ((StringName slot, StringName itemId) in equipment)
            {
                member.equipment_state.SetEquippedEntry(
                    slot,
                    itemId,
                    new[] { slot },
                    EquipmentInstanceState.CreateInstance(itemId, $"eq_{battleId}_{slot}")
                );
            }
            CharacterManagementModule characterManagement = new();
            characterManagement.setup(
                party,
                snapshot.Skills,
                snapshot.Professions,
                snapshot.Achievements,
                snapshot.Items,
                snapshot.Quests,
                snapshot.Traits,
                null,
                new ProgressionIdentityCatalogData(),
                snapshot.GearSets
            );
            BattleRuntimeModule runtime = new();
            runtime.setup(
                characterManagement,
                snapshot.Skills,
                item_defs: snapshot.Items,
                trait_defs: snapshot.Traits,
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings
            );
            var fixture = new SelectionFixture(characterManagement, runtime, snapshot);
            fixture.Install(battleId, party, hp, hpMax);
            return fixture;
        }

        internal BattleSelectionCommandResult SelectSkill(StringName skillId)
        {
            int slot = FindSlotIndex(skillId);
            if (slot < 0)
                throw new InvalidOperationException($"Missing skill slot for {skillId}.");
            return Selection.SelectBattleSkillSlotTyped(slot);
        }

        internal BattleAvailableSkillEntry FindEntry(StringName skillId)
        {
            int slot = FindSlotIndex(skillId);
            return slot >= 0 ? BuildFullAvailabilityView().SkillEntries[slot] : null;
        }

        internal BattleHudSkillSlotSnapshot FindHudSlot(StringName skillId)
        {
            BattleAvailableSkillEntry entry = FindEntry(skillId);
            if (entry == null)
                return null;
            BattleHudSnapshot snapshot = _hud.BuildSnapshot(
                State,
                Holder.GetAnchorCoord(),
                Port.SelectionState.selected_skill_id,
                "",
                "",
                Array.Empty<Vector2I>(),
                1,
                Array.Empty<StringName>(),
                "",
                "granted skill selection",
                null,
                Port.SelectionState.selected_skill_entry_id
            );
            string entryId = entry.EntryRef.SkillEntryId.ToString();
            return snapshot.SkillSlots.FirstOrDefault(
                slot => !slot.IsEmpty && slot.SkillEntryId == entryId
            );
        }

        internal void SetEquipped(StringName slot, StringName itemId)
        {
            EquipmentState view = Holder.GetEquipmentView().DuplicateState();
            if (itemId == "")
            {
                view.ClearSlot(slot);
            }
            else
            {
                view.SetEquippedEntry(
                    slot,
                    itemId,
                    new[] { slot },
                    EquipmentInstanceState.CreateInstance(itemId, $"eq_swap_{slot}_{itemId}")
                );
            }
            Holder.SetEquipmentView(view);
            Runtime._unit_factory.RefreshEquipmentProjection(Holder);
            PrimeHolderResources(Holder.GetCurrentHp());
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Selection?.Dispose();
            _hud.Dispose();
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characterManagement?.Dispose();
        }

        private void Install(string battleId, PartyState party, int hp, int hpMax)
        {
            IReadOnlyList<BattleUnitState> allies = Runtime._unit_factory.BuildAllyUnits(
                party,
                null
            );
            if (allies.Count != 1)
                throw new InvalidOperationException($"{battleId} fixture must build one ally.");
            Holder = allies[0];
            Holder.faction_id = "ally";
            Holder.SetAnchorCoord(new Vector2I(1, 1));
            _hpMax = hpMax;
            PrimeHolderResources(hp);

            Enemy = new BattleUnitState
            {
                unit_id = $"{battleId}_enemy",
                display_name = "Enemy",
                faction_id = "enemy",
            };
            Enemy.SetAnchorCoord(new Vector2I(2, 1));
            Enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 40);
            Enemy.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
            Enemy.WithCombatResourcesForTest(hp: 40, ap: 2, movePoints: 2, isAlive: true);
            Enemy.SetEquipmentView(new EquipmentState());
            Enemy.SetUnarmedWeaponProjection();

            State = BattleTestFixture.BuildFlatState(battleId, new Vector2I(6, 4));
            State.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new GDictionary { ["world_step"] = 0 }
                )
            );
            BattleTestFixture.InstallUnits(State, new[] { Holder }, new[] { Enemy });
            Runtime.SetupStateForTests(State);
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = Holder.unit_id;

            Port = new RuntimeSelectionPort(this);
            Selection = new GameRuntimeBattleSelection();
            Selection.Setup(Port);
            // The runtime refresh syncs before any input; this records the manual unit.
            Selection.SyncSelectedBattleSkillState();
            _hud.SetupRuntimeContext(new RuntimeHudContext(this));
        }

        // Equipment refresh re-projects attributes, so the generic cast rules are
        // re-primed after every swap to keep only the grant condition under test.
        private void PrimeHolderResources(int hp)
        {
            Holder.attribute_snapshot.SetValue(AttributeService.HP_MAX, _hpMax);
            Holder.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
            Holder.WithCombatResourcesForTest(
                hp: hp,
                mp: 0,
                stamina: 100,
                ap: 2,
                movePoints: 2,
                isAlive: true
            );
        }

        private int FindSlotIndex(StringName skillId)
        {
            BattleSkillAvailabilityView view = BuildFullAvailabilityView();
            for (int index = 0; index < view.SkillEntries.Count; index++)
            {
                BattleAvailableSkillEntry entry = view.SkillEntries[index];
                if (
                    entry?.EntryRef.SkillId == skillId
                    && entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill
                )
                {
                    return index;
                }
            }
            return -1;
        }

        private BattleSkillAvailabilityView BuildFullAvailabilityView() =>
            new BattleSkillAvailabilityService(
                Catalog,
                Snapshot.Skills,
                Snapshot.EquipmentAbilityBindings,
                Snapshot.Items
            ).BuildView(
                new BattleSkillAvailabilityQuery
                {
                    User = Holder,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                    IncludeEquipmentSkills = true,
                    WorldStep = 0,
                    BattleState = State,
                }
            );

        private static PartyState BuildPartyState()
        {
            PartyState party = new();
            party.SetMemberState(
                new PartyMemberState
                {
                    member_id = "hero",
                    display_name = "Hero",
                    progression = new UnitProgress { unit_id = "hero", display_name = "Hero" },
                    equipment_state = new EquipmentState(),
                }
            );
            party.active_member_ids.Add("hero");
            party.leader_member_id = "hero";
            return party;
        }
    }

    // Forwards every selection dependency to the real runtime and process content so the
    // selector sees the same item definitions as preview and commit.
    private sealed class RuntimeSelectionPort : IGameRuntimeBattleSelectionPort
    {
        private readonly SelectionFixture _fixture;

        internal RuntimeSelectionPort(SelectionFixture fixture)
        {
            _fixture = fixture;
        }

        internal GameRuntimeBattleSelectionState SelectionState { get; } = new();
        internal string LastStatus { get; private set; } = "";

        public Vector2I GetBattleSelectedCoord() => SelectionState.battle_selected_coord;
        public BattleUnitState GetManualBattleUnit() => _fixture.Holder;
        public BattleUnitState GetRuntimeBattleActiveUnit() => _fixture.Holder;
        public BattleUnitState GetRuntimeBattleUnitAtCoord(Vector2I coord) =>
            _fixture.State.GetUnitsTyped().FirstOrDefault(unit => unit?.OccupiesCoord(coord) == true);
        public BattleUnitState GetRuntimeBattleUnitById(StringName unitId) =>
            _fixture.State.GetUnit(unitId);
        public BattleState GetBattleState() => _fixture.State;
        public BattleGridService GetBattleGridService() => _fixture.Runtime.GetGridService();
        public ISkillCatalog GetSkillCatalog() => _fixture.Catalog;
        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() => _fixture.Snapshot.EquipmentAbilityBindings;
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            _fixture.Runtime.GetItemDefIndexTyped();
        public int GetBattleWorldStep() => 0;
        public BattleEquipmentSpellOptionSnapshot QueryEquipmentSpellOption(
            BattleUnitState unit,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects
        ) => BattleEquipmentSpellOptionSnapshot.None;
        public IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
            QueryEquipmentRangedAugmentOptions(
                BattleUnitState unit,
                SkillDefinition skill,
                IReadOnlyList<CombatEffectDefinition> effects,
                BattleUnitState anchor
            ) => Array.Empty<BattleEquipmentRangedAugmentOptionSnapshot>();
        public bool CanSelectEquipmentRangedScatterAdditionalTarget(
            BattleUnitState source,
            BattleUnitState anchor,
            BattleUnitState candidate,
            IReadOnlyCollection<StringName> selectedIds,
            int radius
        ) => false;
        public BattlePreview PreviewBattleCommand(BattleCommand command) =>
            _fixture.Runtime.PreviewCommand(command);
        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => _fixture.Runtime.GetSkillCastBlockMessage(activeUnit, skillId);
        public BattleRefreshMode IssueBattleCommand(BattleCommand command)
        {
            using BattleEventBatch batch = _fixture.Runtime.IssueCommand(command);
            return BattleRefreshMode.Full;
        }
        public void RefreshBattleSelectionState() { }
        public void UpdateStatus(string message) => LastStatus = message ?? "";
        public string FormatCoord(Vector2I coord) => coord.ToString();
        public bool IsBattleActive() =>
            _fixture.State.PhaseKind != BattlePhaseKind.BattleEnded;

        public StringName GetSelectedSkillId() => SelectionState.selected_skill_id;
        public StringName GetSelectedSkillEntryId() => SelectionState.selected_skill_entry_id;
        public void SetSelectedSkillEntryId(StringName value) =>
            SelectionState.selected_skill_entry_id = value;
        public void SetSelectedSkillId(StringName value) =>
            SelectionState.selected_skill_id = value;
        public StringName GetSelectedSkillVariantId() => SelectionState.selected_skill_variant_id;
        public void SetSelectedSkillVariantId(StringName value) =>
            SelectionState.selected_skill_variant_id = value;
        public StringName GetSelectedEquipmentSpellModifierId() =>
            SelectionState.selected_equipment_spell_modifier_id;
        public void SetSelectedEquipmentSpellModifierId(StringName value) =>
            SelectionState.selected_equipment_spell_modifier_id = value;
        public StringName GetSelectedEquipmentRangedAugmentModifierId() =>
            SelectionState.selected_equipment_ranged_augment_modifier_id;
        public void SetSelectedEquipmentRangedAugmentModifierId(StringName value) =>
            SelectionState.selected_equipment_ranged_augment_modifier_id = value;
        public BattleEquipmentRangedAugmentMode GetSelectedEquipmentRangedAugmentMode() =>
            SelectionState.selected_equipment_ranged_augment_mode;
        public void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode value) =>
            SelectionState.selected_equipment_ranged_augment_mode = value;
        public StringName GetSelectedEquipmentRangedAugmentAnchorUnitId() =>
            SelectionState.selected_equipment_ranged_augment_anchor_unit_id;
        public void SetSelectedEquipmentRangedAugmentAnchorUnitId(StringName value) =>
            SelectionState.selected_equipment_ranged_augment_anchor_unit_id = value;
        public IReadOnlyList<StringName> GetSelectedEquipmentRangedAugmentTargetUnitIds() =>
            SelectionState.selected_equipment_ranged_augment_target_unit_ids;
        public void SetSelectedEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> values) =>
            SelectionState.SetEquipmentRangedAugmentTargetUnitIds(values);
        public Vector2I GetQueuedSourceRetreatDirection() =>
            SelectionState.queued_source_retreat_direction;
        public void SetQueuedSourceRetreatDirection(Vector2I value) =>
            SelectionState.queued_source_retreat_direction = value;
        public Vector2I GetQueuedForcedMoveDestinationCoord() =>
            SelectionState.queued_forced_move_destination_coord;
        public void SetQueuedForcedMoveDestinationCoord(Vector2I value) =>
            SelectionState.queued_forced_move_destination_coord = value;
        public int GetSelectedWindupTier() => SelectionState.selected_windup_tier;
        public void SetSelectedWindupTier(int value) =>
            SelectionState.selected_windup_tier = value;
        public GameRuntimeBattleSelectionStage GetSelectionStage() =>
            SelectionState.selection_stage;
        public void SetSelectionStage(GameRuntimeBattleSelectionStage value) =>
            SelectionState.selection_stage = value;
        public StringName GetLastManualUnitId() => SelectionState.last_manual_unit_id;
        public void SetLastManualUnitId(StringName value) =>
            SelectionState.last_manual_unit_id = value;
        public IReadOnlyList<Vector2I> GetTargetCoords() => SelectionState.queued_target_coords;
        public void SetTargetCoords(IEnumerable<Vector2I> values) =>
            SelectionState.SetTargetCoords(values);
        public IReadOnlyList<StringName> GetTargetUnitIds() =>
            SelectionState.queued_target_unit_ids;
        public void SetTargetUnitIds(IEnumerable<StringName> values) =>
            SelectionState.SetTargetUnitIds(values);
        public void SetBattleSelectedCoord(Vector2I value) =>
            SelectionState.battle_selected_coord = value;
    }

    private sealed class RuntimeHudContext : IBattleHudContext
    {
        private readonly SelectionFixture _fixture;

        internal RuntimeHudContext(SelectionFixture fixture)
        {
            _fixture = fixture;
        }

        public BattleState GetBattleState() => _fixture.State;
        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() => _fixture.Snapshot.EquipmentAbilityBindings;
        public int GetBattleWorldStep() => 0;
        public BattlePreview PreviewBattleCommand(BattleCommand command) =>
            _fixture.Runtime.PreviewCommand(command);
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            _fixture.Runtime.GetItemDefIndexTyped();
        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
            _fixture.Snapshot.Skills;
        public ISkillCatalog GetSkillCatalog() => _fixture.Catalog;
        public PartyMemberState GetPartyMemberState(StringName memberId) => null;
        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
            StringName memberId,
            EquipmentState equipmentView
        ) => null;
        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => _fixture.Runtime.GetSkillCastBlockMessage(activeUnit, skillId);
    }

    private sealed class SnapshotSkillCatalog : ISkillCatalog
    {
        private readonly IReadOnlyDictionary<StringName, SkillDefinition> _definitions;

        internal SnapshotSkillCatalog(
            IReadOnlyDictionary<StringName, SkillDefinition> definitions
        )
        {
            _definitions = definitions;
        }

        public long GetRevision() => 1;
        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionsTyped() =>
            _definitions;
        public bool HasSkill(StringName skillId) => _definitions.ContainsKey(skillId);
        public bool TryGetSkillDefinition(
            StringName skillId,
            out SkillDefinition definition
        ) => _definitions.TryGetValue(skillId, out definition);
        public SkillEffectiveCombatDefinition GetEffectiveCombatDefinition(
            StringName skillId,
            int level
        ) => TryGetSkillDefinition(skillId, out SkillDefinition definition)
            ? SkillEffectiveCombatDefinition.BuildUncached(definition, level)
            : SkillEffectiveCombatDefinition.BuildMissing(level);
        public CombatSkillResourceCosts GetEffectiveResourceCostValues(
            StringName skillId,
            int level
        ) => GetEffectiveCombatDefinition(skillId, level).ResourceCosts;
        public int GetEffectiveAttackRollBonus(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).AttackRollBonus;
        public StringName GetEffectiveAreaPattern(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).AreaPattern;
        public int GetEffectiveAreaValue(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).AreaValue;
        public int GetEffectiveRangeValue(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).RangeValue;
        public int GetEffectiveMaxTargetCount(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).MaxTargetCount;
        public IReadOnlyList<CombatCastVariantDefinition> GetUnlockedCastVariantDefinitions(
            StringName skillId,
            int level
        ) => GetEffectiveCombatDefinition(skillId, level).UnlockedCastVariants;
    }
}
