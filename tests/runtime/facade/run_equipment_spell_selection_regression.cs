using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_spell_selection_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestSelectionDefaultsOffAndCarriesOneCommandModifier();
            TestUnavailableAndSkillChangeClearSelection();
            TestAiSpendsOnlyForSafeLethalGain();
            TestAiScoreUsesSelectedModifierCast();
            TestSelectedOptionReachesRealPlayerCommand();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Equipment spell selection regression"));
    }

    private void TestSelectionDefaultsOffAndCarriesOneCommandModifier()
    {
        using Fixture fixture = CreateFixture();
        _test.True(
            fixture.Selection.SelectBattleSkillSlotTyped(0).Ok,
            "fire spell slot should be selectable"
        );
        _test.True(
            !fixture.Selection.GetSelectedEquipmentSpellOption().Selected,
            "optional modifier must default to unchecked"
        );

        fixture.Selection.SetSelectedEquipmentSpellOptionEnabled(true);
        fixture.Port.RefreshBattleSelectionState();
        BattleCommand command = fixture.Selection.BuildSelectedSkillPreviewCommand(
            fixture.Actor,
            new Vector2I(4, 1)
        );
        _test.Eq(
            command?.GetEquipmentSpellModifierId() ?? new StringName(""),
            new StringName("burning_ring_optional"),
            "preview and eventual execution command should carry the selected modifier id"
        );
        _test.True(
            fixture.Selection.GetSelectedEquipmentSpellOption().Selected,
            "refreshing a spell without cast variants must preserve its selected equipment modifier"
        );
    }

    private void TestUnavailableAndSkillChangeClearSelection()
    {
        using Fixture fixture = CreateFixture();
        fixture.Selection.SelectBattleSkillSlotTyped(0);
        fixture.Selection.SetSelectedEquipmentSpellOptionEnabled(true);
        fixture.Port.OptionAvailable = false;
        _test.True(
            !fixture.Selection.GetSelectedEquipmentSpellOption().Selected,
            "spent or unequipped option should clear selected state"
        );

        fixture.Port.OptionAvailable = true;
        fixture.Selection.SetSelectedEquipmentSpellOptionEnabled(true);
        fixture.Selection.SelectBattleSkillSlotTyped(1);
        _test.Eq(
            fixture.Port.SelectedModifierId,
            new StringName(""),
            "switching skills should clear the prior spell modifier"
        );
    }

    private void TestSelectedOptionReachesRealPlayerCommand()
    {
        foreach (string skillId in new[] { FlameMageSpellCommandFixture.GroundId, FlameMageSpellCommandFixture.UnitId, FlameMageSpellCommandFixture.MultiId })
        foreach (bool enabled in new[] { false, true })
        {
            using var fixture = new FlameMageSpellCommandFixture(100);
            fixture.Actor.SetKnownActiveSkillIds(new StringName[] { skillId });
            var port = new TestPort(fixture.State, fixture.Actor, new TestCatalog(fixture.Skills[skillId]), fixture.Runtime);
            using var selection = new GameRuntimeBattleSelection();
            selection.Setup(port);
            port.RefreshSelection = selection.SyncSelectedBattleSkillState;
            port.RefreshBattleSelectionState();
            _test.True(selection.SelectBattleSkillSlotTyped(0).Ok, "Production-backed spell slot should be selectable.");
            selection.SetSelectedEquipmentSpellOptionEnabled(enabled);
            BattlePreview preview = selection.PreviewSelectedBattleSkillAtCoord(fixture.Target.GetAnchorCoord());
            try { _test.True(preview?.allowed == true, "Selected command must pass actual runtime preview."); }
            finally { BattleTestFixture.DisposeBattlePreview(preview); }
            _test.Eq(fixture.Option(skillId).RemainingUses, 3, "Player preview never consumes the ring.");
            selection.AttemptBattleMoveTo(fixture.Target.GetAnchorCoord());
            if (skillId == FlameMageSpellCommandFixture.MultiId && port.LastIssuedCommand == null)
                selection.AttemptBattleMoveTo(new Vector2I(7, 3)); // Confirm the selected legal one-target group.
            _test.True(port.LastIssuedCommand != null, "Target selection must dispatch a real command.");
            _test.Eq(port.IssuedCommandCount, 1, $"{skillId}: target selection must submit exactly one command.");
            _test.Eq(port.LastIssuedCommand?.GetEquipmentSpellModifierId() ?? new StringName(""),
                enabled ? fixture.Option(skillId).ModifierId : new StringName(""),
                "Executed player command must retain the selected modifier, independently of preview construction.");
            _test.Eq(fixture.Option(skillId).RemainingUses, enabled ? 2 : 3, "Only selected execution consumes one daily use.");
            _test.Eq(fixture.Target.GetCurrentHp(), enabled ? 81 : 87, "Player command applies real ring damage through the runtime.");
            _test.Eq(fixture.Actor.GetCurrentMp(), 95, "The optional damage adds no MP cost.");
        }
    }

    private void TestAiSpendsOnlyForSafeLethalGain()
    {
        var baseline = new BattleAiScoreInput
        {
            estimated_lethal_target_count = 0,
            estimated_friendly_fire_damage = 0,
            estimated_friendly_lethal_target_count = 0,
        };
        var damageOnly = new BattleAiScoreInput
        {
            estimated_lethal_target_count = 0,
            estimated_friendly_fire_damage = 0,
            estimated_friendly_lethal_target_count = 0,
        };
        var lethalGain = new BattleAiScoreInput
        {
            estimated_lethal_target_count = 1,
            estimated_friendly_fire_damage = 0,
            estimated_friendly_lethal_target_count = 0,
        };
        var unsafeLethalGain = new BattleAiScoreInput
        {
            estimated_lethal_target_count = 1,
            estimated_friendly_fire_damage = 1,
            estimated_friendly_lethal_target_count = 0,
        };
        _test.True(
            !BattleAiEquipmentSpellModifierPolicy.ShouldSpendRareUse(baseline, damageOnly),
            "AI should preserve a rare use when it only increases damage"
        );
        _test.True(
            BattleAiEquipmentSpellModifierPolicy.ShouldSpendRareUse(baseline, lethalGain),
            "AI may spend when the boosted preview gains a safe lethal target"
        );
        _test.True(
            !BattleAiEquipmentSpellModifierPolicy.ShouldSpendRareUse(
                baseline,
                unsafeLethalGain
            ),
            "AI should reject a lethal gain that worsens friendly fire"
        );
    }

    private void TestAiScoreUsesSelectedModifierCast()
    {
        BattleUnitState actor = BattleTestFixture.BuildUnit(
            "equipment_spell_ai_actor",
            "enemy",
            new Vector2I(1, 1),
            currentHp: 20
        );
        BattleUnitState target = BattleTestFixture.BuildUnit(
            "equipment_spell_ai_target",
            "player",
            new Vector2I(3, 1),
            currentHp: 12
        );
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "equipment_spell_ai_score",
            new Vector2I(6, 3),
            new[] { target },
            new[] { actor }
        );
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "fire",
            power: 10
        );
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
            "equipment_spell_ai_fire",
            "AI Fire",
            TestSkillDefinitionProjection.BuildCombatProfile(
                "equipment_spell_ai_fire",
                effects: new[] { effect }
            )
        );
        var modifier = new EquipmentSpellModifierDefinition
        {
            ModifierId = "burning_ring_optional",
            DamageTag = "fire",
            OptionalDamageDiceCount = 1,
            OptionalDamageDiceSides = 6,
            OptionalUsesPerDay = 3,
            OptionalUsageKey = "burning_ring_daily",
        };
        var source = new BattleEquipmentSpellSource(
            modifier,
            "burning_ring_binding",
            "burning_ring_instance",
            "burning_ring_instance"
        );
        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = actor,
            grid_service = new BattleGridService(),
        };
        using var damageResolver = new BattleDamageResolver();
        using var scoreService = new BattleAiScoreService();
        scoreService.Setup(damageResolver);
        scoreService.BeginDecisionScope(fixture.State, actor);
        context.skill_score_input_callback = (
            aiContext,
            definition,
            command,
            preview,
            effects,
            metadata,
            facts
        ) => scoreService.BuildSkillScoreInput(
            aiContext,
            definition,
            command,
            preview,
            effects,
            metadata,
            facts
        );
        context.equipment_spell_cast_callback = (
            _,
            candidateCommand
        ) => new BattleEquipmentSpellCast
        {
            SkillId = skill.SkillId,
            IsSpell = true,
            IsDirectSpell = true,
            Tags = new HashSet<StringName> { "fire" },
            DirectTags = new HashSet<StringName> { "fire" },
            HostilePrimaryEffects = new[] { effect },
            Sources = new[] { source },
            OptionalModifierId = candidateCommand?.GetEquipmentSpellModifierId() ?? "",
        };
        var preview = new BattlePreview { allowed = true };
        preview.AddTargetUnitId(target.unit_id);
        BattleCommand command = new()
        {
            command_type = BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            unit_id = actor.unit_id,
            skill_id = skill.SkillId,
            target_unit_id = target.unit_id,
        };

        BattleAiScoreInput baseline = context.BuildSkillScoreInputTyped(
            skill,
            command,
            preview,
            new[] { effect }
        );
        command.SetEquipmentSpellModifierId(modifier.ModifierId);
        BattleAiScoreInput boosted = context.BuildSkillScoreInputTyped(
            skill,
            command,
            preview,
            new[] { effect }
        );

        _test.True(
            boosted.estimated_damage > baseline.estimated_damage,
            $"selected modifier should increase typed AI damage: baseline={baseline.estimated_damage}, boosted={boosted.estimated_damage}"
        );
        _test.Eq(
            baseline.estimated_lethal_target_count,
            0,
            "baseline score should keep the 12 HP target alive at 10 damage"
        );
        _test.Eq(
            boosted.estimated_lethal_target_count,
            1,
            "selected 1D6 modifier should enter canonical AI damage scoring and gain a lethal target"
        );
        _test.True(
            BattleAiEquipmentSpellModifierPolicy.ShouldSpendRareUse(baseline, boosted),
            "AI rare-use policy should see the lethal gain produced by the selected cast"
        );
        _test.True(
            actor.EquipmentSpellCast == null,
            "AI scoring must not leave command-local spell state on the canonical actor"
        );
        context.ClearRuntimeBindings();
        scoreService.EndDecisionScope();
    }

    private static Fixture CreateFixture()
    {
        SkillDefinition fireball = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_fireball"
        );
        SkillDefinition other = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_arcane_missile"
        );
        var catalog = new TestCatalog(fireball, other);
        BattleUnitState actor = BattleTestFixture.BuildUnit(
            "equipment_spell_actor",
            "player",
            new Vector2I(1, 1),
            currentAp: 2,
            currentHp: 20
        );
        actor.ControlModeKind = BattleUnitControlMode.Manual;
        actor.AddKnownActiveSkill(fireball.SkillId);
        actor.AddKnownActiveSkill(other.SkillId);
        actor.SetKnownSkillLevelTyped(fireball.SkillId, 1);
        actor.SetKnownSkillLevelTyped(other.SkillId, 1);
        BattleState state = new()
        {
            battle_id = "equipment_spell_selection",
            phase = "unit_acting",
            map_size = new Vector2I(6, 3),
            timeline = new BattleTimelineState(),
            active_unit_id = actor.unit_id,
        };
        state.SetUnit(actor);
        var port = new TestPort(state, actor, catalog);
        var selection = new GameRuntimeBattleSelection();
        selection.Setup(port);
        port.RefreshSelection = selection.SyncSelectedBattleSkillState;
        port.RefreshBattleSelectionState();
        return new Fixture(selection, port, actor, state);
    }

    private sealed record Fixture(
        GameRuntimeBattleSelection Selection,
        TestPort Port,
        BattleUnitState Actor,
        BattleState State
    ) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Selection.Dispose();
            BattleTestFixture.DisposeBattleFixture(null, State);
        }
    }

    private sealed class TestCatalog : ISkillCatalog
    {
        private readonly IReadOnlyDictionary<StringName, SkillDefinition> _definitions;

        internal TestCatalog(params SkillDefinition[] definitions)
        {
            var result = new Dictionary<StringName, SkillDefinition>();
            foreach (SkillDefinition definition in definitions)
                result[definition.SkillId] = definition;
            _definitions = result;
        }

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
        private readonly BattleState _state;
        private readonly BattleUnitState _actor;
        private readonly ISkillCatalog _catalog;
        private readonly BattleRuntimeModule _runtime;
        private StringName _skillId = "";
        private StringName _entryId = "";
        private StringName _variantId = "";
        private StringName _lastManualUnitId = "";
        private readonly List<Vector2I> _coords = new();
        private readonly List<StringName> _units = new();

        internal TestPort(BattleState state, BattleUnitState actor, ISkillCatalog catalog, BattleRuntimeModule runtime = null)
        {
            _state = state;
            _actor = actor;
            _catalog = catalog;
            _runtime = runtime;
        }

        internal bool OptionAvailable { get; set; } = true;
        internal Action RefreshSelection { get; set; }
        internal BattleCommand LastIssuedCommand { get; private set; }
        internal int IssuedCommandCount { get; private set; }
        internal StringName SelectedModifierId { get; private set; } = "";
        public Vector2I GetBattleSelectedCoord() => new(-1, -1);
        public BattleUnitState GetManualBattleUnit() => _actor;
        public BattleUnitState GetRuntimeBattleActiveUnit() => _actor;
        public BattleUnitState GetRuntimeBattleUnitAtCoord(Vector2I coord)
        {
            foreach (var unit in _state.GetUnitsTyped())
                if (unit.GetAnchorCoord() == coord) return unit;
            return null;
        }
        public BattleUnitState GetRuntimeBattleUnitById(StringName id) => _state.GetUnit(id);
        public BattleState GetBattleState() => _state;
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
        ) => _runtime != null
            ? BattleEquipmentSpellOptionRules.Query(_runtime._equipment_ability_runtime_service, unit, skill,
                effects, _runtime.GetBattleWorldStep(), _state.timeline.current_tu)
            : skill?.SkillId == "mage_fireball"
                ? new("burning_ring_optional", 1, 6, OptionAvailable ? 3 : 0, OptionAvailable)
                : BattleEquipmentSpellOptionSnapshot.None;
        public BattlePreview PreviewBattleCommand(BattleCommand command) => _runtime?.PreviewCommand(command);
        public string GetBattleSkillCastBlockMessage(BattleUnitState unit, StringName id) => "";
        public BattleRefreshMode IssueBattleCommand(BattleCommand command)
        {
            LastIssuedCommand = command;
            IssuedCommandCount++;
            _runtime?.IssueCommand(command);
            return _runtime == null ? BattleRefreshMode.None : BattleRefreshMode.Full;
        }
        public void RefreshBattleSelectionState() => RefreshSelection?.Invoke();
        public void UpdateStatus(string message) { }
        public string FormatCoord(Vector2I coord) => coord.ToString();
        public bool IsBattleActive() => true;
        public StringName GetSelectedSkillId() => _skillId;
        public StringName GetSelectedSkillEntryId() => _entryId;
        public void SetSelectedSkillEntryId(StringName value) => _entryId = value;
        public void SetSelectedSkillId(StringName value) => _skillId = value;
        public StringName GetSelectedSkillVariantId() => _variantId;
        public void SetSelectedSkillVariantId(StringName value) => _variantId = value;
        public StringName GetSelectedEquipmentSpellModifierId() => SelectedModifierId;
        public void SetSelectedEquipmentSpellModifierId(StringName value) =>
            SelectedModifierId = value;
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
        public StringName GetSelectedEquipmentRangedAugmentModifierId() => "";
        public void SetSelectedEquipmentRangedAugmentModifierId(StringName value) { }
        public BattleEquipmentRangedAugmentMode GetSelectedEquipmentRangedAugmentMode() =>
            BattleEquipmentRangedAugmentMode.None;
        public void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode value) { }
        public StringName GetSelectedEquipmentRangedAugmentAnchorUnitId() => "";
        public void SetSelectedEquipmentRangedAugmentAnchorUnitId(StringName value) { }
        public IReadOnlyList<StringName> GetSelectedEquipmentRangedAugmentTargetUnitIds() =>
            Array.Empty<StringName>();
        public void SetSelectedEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> values) { }
        public Vector2I GetQueuedSourceRetreatDirection() => Vector2I.Zero;
        public void SetQueuedSourceRetreatDirection(Vector2I value) { }
        public Vector2I GetQueuedForcedMoveDestinationCoord() => new(-1, -1);
        public void SetQueuedForcedMoveDestinationCoord(Vector2I value) { }
        public int GetSelectedWindupTier() => 1;
        public void SetSelectedWindupTier(int tier) { }
        public GameRuntimeBattleSelectionStage GetSelectionStage() =>
            GameRuntimeBattleSelectionStage.Target;
        public void SetSelectionStage(GameRuntimeBattleSelectionStage stage) { }
        public StringName GetLastManualUnitId() => _lastManualUnitId;
        public void SetLastManualUnitId(StringName value) => _lastManualUnitId = value;
        public IReadOnlyList<Vector2I> GetTargetCoords() => _coords;
        public void SetTargetCoords(IEnumerable<Vector2I> values)
        {
            _coords.Clear();
            _coords.AddRange(values ?? Array.Empty<Vector2I>());
        }
        public IReadOnlyList<StringName> GetTargetUnitIds() => _units;
        public void SetTargetUnitIds(IEnumerable<StringName> values)
        {
            _units.Clear();
            _units.AddRange(values ?? Array.Empty<StringName>());
        }
        public void SetBattleSelectedCoord(Vector2I value) { }
    }
}
