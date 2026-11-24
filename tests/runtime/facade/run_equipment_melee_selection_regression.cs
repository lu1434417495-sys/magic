using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_melee_selection_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        BattleTestFixture fixture = null;
        GameRuntimeBattleSelection selection = null;
        try
        {
            CombatEffectDefinition weaponDamage = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                damageTag: "physical_slash",
                addWeaponDice: true,
                resolveAsWeaponAttack: true
            );
            SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
                "test_melee_option",
                "测试近战",
                TestSkillDefinitionProjection.BuildCombatProfile(
                    "test_melee_option",
                    effects: new[] { weaponDamage },
                    targetMode: "unit",
                    targetTeamFilter: "enemy"
                )
            );
            BattleUnitState actor = BattleTestFixture.BuildUnit(
                "melee_option_actor", "player", new Vector2I(1, 1), currentAp: 2
            );
            actor.ControlModeKind = BattleUnitControlMode.Manual;
            actor.SetUnarmedWeaponProjectionTyped();
            actor.AddKnownActiveSkill(skill.SkillId);
            actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
            BattleUnitState target = BattleTestFixture.BuildUnit(
                "melee_option_target", "enemy", new Vector2I(2, 1)
            );
            fixture = BattleTestFixture.CreateFlatBattle(
                "equipment_melee_selection",
                new Vector2I(5, 4),
                new[] { actor },
                new[] { target }
            );
            fixture.State.active_unit_id = actor.unit_id;
            fixture.State.phase = "unit_acting";
            var port = new TestPort(fixture.State, actor, target, new TestCatalog(skill));
            selection = new GameRuntimeBattleSelection();
            selection.Setup(port);
            port.RefreshSelection = selection.SyncSelectedBattleSkillState;
            port.RefreshBattleSelectionState();

            _test.True(
                selection.SelectBattleSkillSlotTyped(0).Ok,
                "近战武器技能应可进入玩家选择。"
            );
            BattleEquipmentMeleeSelectionSnapshot initial =
                selection.GetSelectedEquipmentMeleeSelection();
            _test.True(
                initial.IsVisible && initial.AvailableCharges == 2
                    && initial.PendingCharges == 1 && initial.BurstRemaining == 3,
                "选项快照应公开已成熟/待成熟蓄电与追击剩余次数。"
            );

            selection.SetSelectedEquipmentDischargeEnabled(true);
            selection.SetSelectedEquipmentMeleeBurstSegments(5);
            BattlePreview preview = selection.PreviewSelectedBattleSkillAtCoord(
                target.GetAnchorCoord()
            );
            _test.True(preview?.allowed == true, "选中装备选项后应仍走正式预览。 ");
            _test.True(
                port.LastPreviewCommand?.GetEquipmentDischargePoolId() == "test_pool"
                    && port.LastPreviewCommand?.GetEquipmentMeleeBurstModifierId()
                        == "test_burst"
                    && port.LastPreviewCommand?.GetEquipmentMeleeBurstSegments() == 3,
                "预览命令应携带放电池与按剩余次数截断到3段的追击选择。"
            );
            BattleTestFixture.DisposeBattlePreview(preview);

            selection.AttemptBattleMoveTo(target.GetAnchorCoord());
            _test.True(
                port.LastIssuedCommand?.GetEquipmentDischargePoolId() == "test_pool"
                    && port.LastIssuedCommand?.GetEquipmentMeleeBurstModifierId()
                        == "test_burst"
                    && port.LastIssuedCommand?.GetEquipmentMeleeBurstSegments() == 3,
                "最终玩家命令应保留与预览相同的装备选项。"
            );

            selection.ClearBattleSkillSelection();
            _test.True(
                port.State.selected_equipment_discharge_pool_id == ""
                    && port.State.selected_equipment_melee_burst_modifier_id == ""
                    && port.State.selected_equipment_melee_burst_segments == 0,
                "清除或切换技能时应清除全部近战装备选择。"
            );

            _test.True(
                selection.SelectBattleSkillSlotTyped(0).Ok,
                "清除后应可重新选择近战技能。"
            );
            selection.SetSelectedEquipmentDischargeEnabled(true);
            selection.SetSelectedEquipmentMeleeBurstSegments(2);
            actor.ApplyWeaponProjectionTyped(
                new WeaponProjection
                {
                    weapon_profile_kind = "equipped",
                    weapon_profile_type_id = "test_bow",
                    weapon_range_type = "ranged",
                    weapon_family = "bow",
                    weapon_current_grip = "two_handed",
                    weapon_attack_range = 5,
                    weapon_one_handed_dice = new WeaponDice
                    {
                        dice_count = 1,
                        dice_sides = 6,
                    },
                    weapon_uses_two_hands = true,
                    weapon_physical_damage_tag = "physical_pierce",
                }
            );
            _test.True(
                !selection.GetSelectedEquipmentMeleeSelection().IsVisible
                    && port.State.selected_equipment_discharge_pool_id == ""
                    && port.State.selected_equipment_melee_burst_modifier_id == ""
                    && port.State.selected_equipment_melee_burst_segments == 0,
                "远程武器攻击不得提供近战装备选项，并应清除陈旧选择。"
            );
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            selection?.Dispose();
            fixture?.Dispose();
        }
        RequestTestExit(_test.Finish("Equipment melee selection regression"));
    }

    private sealed class TestCatalog : ISkillCatalog
    {
        private readonly IReadOnlyDictionary<StringName, SkillDefinition> _definitions;

        internal TestCatalog(SkillDefinition skill) =>
            _definitions = new Dictionary<StringName, SkillDefinition>
            {
                [skill.SkillId] = skill,
            };

        public long GetRevision() => 1;
        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionsTyped() =>
            _definitions;
        public bool HasSkill(StringName skillId) => _definitions.ContainsKey(skillId);
        public bool TryGetSkillDefinition(StringName skillId, out SkillDefinition definition) =>
            _definitions.TryGetValue(skillId, out definition);
        public SkillEffectiveCombatDefinition GetEffectiveCombatDefinition(
            StringName skillId,
            int level
        ) => TryGetSkillDefinition(skillId, out SkillDefinition definition)
            ? SkillEffectiveCombatDefinition.BuildUncached(definition, level)
            : SkillEffectiveCombatDefinition.BuildMissing(level);
        public CombatSkillResourceCosts GetEffectiveResourceCostValues(StringName id, int level) =>
            GetEffectiveCombatDefinition(id, level).ResourceCosts;
        public int GetEffectiveAttackRollBonus(StringName id, int level) =>
            GetEffectiveCombatDefinition(id, level).AttackRollBonus;
        public StringName GetEffectiveAreaPattern(StringName id, int level) =>
            GetEffectiveCombatDefinition(id, level).AreaPattern;
        public int GetEffectiveAreaValue(StringName id, int level) =>
            GetEffectiveCombatDefinition(id, level).AreaValue;
        public int GetEffectiveRangeValue(StringName id, int level) =>
            GetEffectiveCombatDefinition(id, level).RangeValue;
        public int GetEffectiveMaxTargetCount(StringName id, int level) =>
            GetEffectiveCombatDefinition(id, level).MaxTargetCount;
        public IReadOnlyList<CombatCastVariantDefinition> GetUnlockedCastVariantDefinitions(
            StringName id,
            int level
        ) => GetEffectiveCombatDefinition(id, level).UnlockedCastVariants;
    }

    private sealed class TestPort : IGameRuntimeBattleSelectionPort
    {
        private readonly BattleState _battle;
        private readonly BattleUnitState _actor;
        private readonly BattleUnitState _target;
        private readonly ISkillCatalog _catalog;

        internal TestPort(
            BattleState battle,
            BattleUnitState actor,
            BattleUnitState target,
            ISkillCatalog catalog
        )
        {
            _battle = battle;
            _actor = actor;
            _target = target;
            _catalog = catalog;
        }

        internal GameRuntimeBattleSelectionState State { get; } = new();
        internal Action RefreshSelection { get; set; }
        internal BattleCommand LastPreviewCommand { get; private set; }
        internal BattleCommand LastIssuedCommand { get; private set; }

        public Vector2I GetBattleSelectedCoord() => State.battle_selected_coord;
        public BattleUnitState GetManualBattleUnit() => _actor;
        public BattleUnitState GetRuntimeBattleActiveUnit() => _actor;
        public BattleUnitState GetRuntimeBattleUnitAtCoord(Vector2I coord) =>
            _target.OccupiesCoord(coord) ? _target : _actor.OccupiesCoord(coord) ? _actor : null;
        public BattleUnitState GetRuntimeBattleUnitById(StringName unitId) =>
            _battle.GetUnit(unitId);
        public BattleState GetBattleState() => _battle;
        public BattleGridService GetBattleGridService() => new();
        public ISkillCatalog GetSkillCatalog() => _catalog;
        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() =>
            new Dictionary<StringName, EquipmentAbilityBindingDefinition>();
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            new Dictionary<StringName, ItemDefinition>();
        public int GetBattleWorldStep() => 0;
        public BattleEquipmentSpellOptionSnapshot QueryEquipmentSpellOption(
            BattleUnitState unit,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects
        ) => BattleEquipmentSpellOptionSnapshot.None;
        public IReadOnlyList<BattleEquipmentMeleeOptionSnapshot> QueryEquipmentMeleeOptions(
            BattleUnitState unit
        ) => new[]
        {
            new BattleEquipmentMeleeOptionSnapshot("test_pool", 2, 1, "", 0),
            new BattleEquipmentMeleeOptionSnapshot("", 0, 0, "test_burst", 3),
        };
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
        public BattlePreview PreviewBattleCommand(BattleCommand command)
        {
            LastPreviewCommand = command?.Clone();
            var preview = new BattlePreview { allowed = true };
            preview.AddTargetUnitId(_target.unit_id);
            return preview;
        }
        public string GetBattleSkillCastBlockMessage(BattleUnitState unit, StringName id) => "";
        public BattleRefreshMode IssueBattleCommand(BattleCommand command)
        {
            LastIssuedCommand = command?.Clone();
            return BattleRefreshMode.Full;
        }
        public void RefreshBattleSelectionState() => RefreshSelection?.Invoke();
        public void UpdateStatus(string message) { }
        public string FormatCoord(Vector2I coord) => coord.ToString();
        public bool IsBattleActive() => true;
        public StringName GetSelectedSkillId() => State.selected_skill_id;
        public StringName GetSelectedSkillEntryId() => State.selected_skill_entry_id;
        public void SetSelectedSkillEntryId(StringName value) => State.selected_skill_entry_id = value;
        public void SetSelectedSkillId(StringName value) => State.selected_skill_id = value;
        public StringName GetSelectedSkillVariantId() => State.selected_skill_variant_id;
        public void SetSelectedSkillVariantId(StringName value) => State.selected_skill_variant_id = value;
        public StringName GetSelectedEquipmentSpellModifierId() => State.selected_equipment_spell_modifier_id;
        public void SetSelectedEquipmentSpellModifierId(StringName value) => State.selected_equipment_spell_modifier_id = value;
        public StringName GetSelectedEquipmentDischargePoolId() => State.selected_equipment_discharge_pool_id;
        public void SetSelectedEquipmentDischargePoolId(StringName value) => State.selected_equipment_discharge_pool_id = value;
        public StringName GetSelectedEquipmentMeleeBurstModifierId() => State.selected_equipment_melee_burst_modifier_id;
        public void SetSelectedEquipmentMeleeBurstModifierId(StringName value) => State.selected_equipment_melee_burst_modifier_id = value;
        public int GetSelectedEquipmentMeleeBurstSegments() => State.selected_equipment_melee_burst_segments;
        public void SetSelectedEquipmentMeleeBurstSegments(int value) => State.selected_equipment_melee_burst_segments = value;
        public StringName GetSelectedEquipmentRangedAugmentModifierId() => State.selected_equipment_ranged_augment_modifier_id;
        public void SetSelectedEquipmentRangedAugmentModifierId(StringName value) => State.selected_equipment_ranged_augment_modifier_id = value;
        public BattleEquipmentRangedAugmentMode GetSelectedEquipmentRangedAugmentMode() => State.selected_equipment_ranged_augment_mode;
        public void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode value) => State.selected_equipment_ranged_augment_mode = value;
        public StringName GetSelectedEquipmentRangedAugmentAnchorUnitId() => State.selected_equipment_ranged_augment_anchor_unit_id;
        public void SetSelectedEquipmentRangedAugmentAnchorUnitId(StringName value) => State.selected_equipment_ranged_augment_anchor_unit_id = value;
        public IReadOnlyList<StringName> GetSelectedEquipmentRangedAugmentTargetUnitIds() => State.selected_equipment_ranged_augment_target_unit_ids;
        public void SetSelectedEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> values) => State.SetEquipmentRangedAugmentTargetUnitIds(values);
        public Vector2I GetQueuedSourceRetreatDirection() => State.queued_source_retreat_direction;
        public void SetQueuedSourceRetreatDirection(Vector2I value) => State.queued_source_retreat_direction = value;
        public Vector2I GetQueuedForcedMoveDestinationCoord() => State.queued_forced_move_destination_coord;
        public void SetQueuedForcedMoveDestinationCoord(Vector2I value) => State.queued_forced_move_destination_coord = value;
        public int GetSelectedWindupTier() => State.selected_windup_tier;
        public void SetSelectedWindupTier(int value) => State.selected_windup_tier = value;
        public GameRuntimeBattleSelectionStage GetSelectionStage() => State.selection_stage;
        public void SetSelectionStage(GameRuntimeBattleSelectionStage value) => State.selection_stage = value;
        public StringName GetLastManualUnitId() => State.last_manual_unit_id;
        public void SetLastManualUnitId(StringName value) => State.last_manual_unit_id = value;
        public IReadOnlyList<Vector2I> GetTargetCoords() => State.queued_target_coords;
        public void SetTargetCoords(IEnumerable<Vector2I> values) => State.SetTargetCoords(values);
        public IReadOnlyList<StringName> GetTargetUnitIds() => State.queued_target_unit_ids;
        public void SetTargetUnitIds(IEnumerable<StringName> values) => State.SetTargetUnitIds(values);
        public void SetBattleSelectedCoord(Vector2I value) => State.battle_selected_coord = value;
    }
}
