using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal sealed partial class BattleAiScoreContextAdapter : IBattleAiScoreContext
{
    private static readonly IReadOnlyDictionary<StringName, SkillDefinition> EmptySkillDefinitions =
        new ReadOnlyDictionary<StringName, SkillDefinition>(
            new Dictionary<StringName, SkillDefinition>()
        );
    private static readonly IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        EmptyEquipmentAbilityBindings =
            new ReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>(
                new Dictionary<StringName, EquipmentAbilityBindingDefinition>()
            );
    private static readonly IReadOnlyDictionary<StringName, ItemDefinition> EmptyItemDefinitions =
        new ReadOnlyDictionary<StringName, ItemDefinition>(
            new Dictionary<StringName, ItemDefinition>()
        );
    private static readonly IReadOnlyDictionary<StringName, BarrierProfileDefinition>
        EmptyBarrierProfileDefinitions =
            new ReadOnlyDictionary<StringName, BarrierProfileDefinition>(
                new Dictionary<StringName, BarrierProfileDefinition>()
            );

    private SanitizedBattleView _sanitizedView;
    private BattleUnitState _unitState;
    private BattleGridService _gridService;
    private StringName _basicAttackSkillId = "";
    private BattleAiScoreService _scoreService;
    private IReadOnlyDictionary<StringName, SkillDefinition> _skillDefinitions =
        EmptySkillDefinitions;
    private IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        _equipmentAbilityBindings = EmptyEquipmentAbilityBindings;
    private IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions = EmptyItemDefinitions;
    private IReadOnlyDictionary<StringName, BarrierProfileDefinition> _barrierProfileDefinitions =
        EmptyBarrierProfileDefinitions;
    private ISkillCatalog _skillCatalog;
    private Func<
        BattleUnitState,
        SkillDefinition,
        BattleSkillCastBlockReasonKind
    > _skillCastBlockReasonCallback;
    private Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> _projectedSkillTargetAllowedCallback;
    private readonly BattleAiSkillAvailabilityCache _availabilityViewCache = new();
    internal BattleMovementQueryService MovementQueryService { get; private set; }
    internal BattleAiContext.IBattleAiDecisionCache GroundFieldDecisionCache { get; set; }

    SanitizedBattleView IBattleAiScoreContext.SanitizedView => ResolveEffectiveSanitizedView();

    BattleUnitState IBattleAiScoreContext.unit_state => _unitState;

    BattleGridService IBattleAiScoreContext.grid_service => _gridService;

    StringName IBattleAiScoreContext.basic_attack_skill_id => _basicAttackSkillId;

    IReadOnlyDictionary<StringName, SkillDefinition> IBattleAiScoreContext.skill_definitions =>
        _skillDefinitions;

    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IBattleAiScoreContext.equipment_ability_bindings => _equipmentAbilityBindings;

    IReadOnlyDictionary<StringName, ItemDefinition> IBattleAiScoreContext.item_definitions =>
        _itemDefinitions;

    IReadOnlyDictionary<StringName, BarrierProfileDefinition> IBattleAiScoreContext.barrier_profile_definitions =>
        _barrierProfileDefinitions;

    ISkillCatalog IBattleAiScoreContext.skill_catalog => _skillCatalog;

    BattleEquipmentSpellCast IBattleAiScoreContext.equipment_spell_cast => null;

    Func<
        BattleUnitState,
        SkillDefinition,
        BattleSkillCastBlockReasonKind
    > IBattleAiScoreContext.skill_cast_block_reason_callback =>
        _skillCastBlockReasonCallback;
    Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> IBattleAiScoreContext.projected_skill_target_allowed_callback =>
        _projectedSkillTargetAllowedCallback;

    BattleSkillAvailabilityView IBattleAiScoreContext.GetSkillAvailabilityView(
        BattleSkillAvailabilityQuery query
    )
    {
        if (query == null)
        {
            return new BattleSkillAvailabilityView(Array.Empty<BattleAvailableSkillEntry>());
        }
        var key = new BattleAiSkillAvailabilityCacheKey(query);
        return _availabilityViewCache.GetOrBuild(
            key,
            query,
            _skillCatalog,
            _skillDefinitions,
            _equipmentAbilityBindings,
            _itemDefinitions
        );
    }

    internal int AvailabilityViewBuildCount => _availabilityViewCache.BuildCount;

    internal int CachedAvailabilityViewCount => _availabilityViewCache.Count;

    internal SanitizedBattleView SanitizedView => _sanitizedView;

    internal bool HasRuntimeBindings =>
        _sanitizedView.IsValid
        || HasRawStateBinding()
        || _unitState != null
        || _gridService != null
        || _scoreService != null
        || MovementQueryService != null
        || GroundFieldDecisionCache != null;

    internal void Setup(
        BattleAiScoreService scoreService,
        SanitizedBattleView sanitizedView,
        BattleGridService battleGridService,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = null,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions = null,
        Func<
            BattleUnitState,
            SkillDefinition,
            BattleSkillCastBlockReasonKind
        > skillCastBlockReasonCallback = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        StringName basicAttackSkillId = default,
        Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> projectedSkillTargetAllowedCallback = null,
        BattleMovementQueryService movementQueryService = null
    )
    {
        ClearRuntimeBindings();

        if (!sanitizedView.IsValid)
        {
            Fail("BattleAiScoreContextAdapter requires valid sanitized_view.");
            return;
        }
        if (scoreService == null)
        {
            Fail("BattleAiScoreContextAdapter requires BattleAiScoreService.");
            return;
        }

        BattleUnitState actorUnitState = BattleAiSanitizedBridge.GetActorUnit(sanitizedView);
        if (actorUnitState == null)
        {
            Fail("BattleAiScoreContextAdapter requires non-null actor_unit_state.");
            return;
        }
        if (battleGridService == null)
        {
            Fail("BattleAiScoreContextAdapter requires non-null battle_grid_service.");
            return;
        }

        StringName actorId = ProgressionDataUtils.to_string_name(actorUnitState.unit_id);
        if (IsEmpty(actorId) || !sanitizedView.ContainsUnit(actorId))
        {
            Fail(
                $"BattleAiScoreContextAdapter actor_unit_state.unit_id {actorId} not present in battle state."
            );
            return;
        }

        SyncRawStateFromSanitizedView(sanitizedView);
        ApplySetupBindings(
            scoreService,
            sanitizedView,
            actorUnitState,
            battleGridService,
            skillCatalog,
            skillDefinitions,
            barrierProfileDefinitions,
            skillCastBlockReasonCallback,
            equipmentAbilityBindings,
            itemDefinitions,
            basicAttackSkillId,
            projectedSkillTargetAllowedCallback,
            movementQueryService
        );
    }

    private void ApplySetupBindings(
        BattleAiScoreService scoreService,
        SanitizedBattleView sanitizedView,
        BattleUnitState actorUnitState,
        BattleGridService battleGridService,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        Func<
            BattleUnitState,
            SkillDefinition,
            BattleSkillCastBlockReasonKind
        > skillCastBlockReasonCallback,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        StringName basicAttackSkillId,
        Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> projectedSkillTargetAllowedCallback,
        BattleMovementQueryService movementQueryService
    )
    {
        _sanitizedView = sanitizedView;
        _scoreService = scoreService;
        _unitState = actorUnitState;
        _gridService = battleGridService;
        _basicAttackSkillId = basicAttackSkillId ?? "";
        _skillDefinitions =
            skillDefinitions
            ?? skillCatalog?.GetSkillDefinitionsTyped()
            ?? EmptySkillDefinitions;
        _skillCatalog = skillCatalog;
        _equipmentAbilityBindings =
            equipmentAbilityBindings ?? EmptyEquipmentAbilityBindings;
        _itemDefinitions = itemDefinitions ?? EmptyItemDefinitions;
        _barrierProfileDefinitions =
            barrierProfileDefinitions
            ?? EmptyBarrierProfileDefinitions;
        _skillCastBlockReasonCallback =
            skillCastBlockReasonCallback;
        _projectedSkillTargetAllowedCallback = projectedSkillTargetAllowedCallback;
        MovementQueryService = movementQueryService;
    }

    internal void ClearRuntimeBindings()
    {
        _sanitizedView = default;
        _scoreService = null;
        ClearRawStateBinding();
        _unitState = null;
        _gridService = null;
        _basicAttackSkillId = "";
        _skillDefinitions = EmptySkillDefinitions;
        _equipmentAbilityBindings = EmptyEquipmentAbilityBindings;
        _itemDefinitions = EmptyItemDefinitions;
        _barrierProfileDefinitions = EmptyBarrierProfileDefinitions;
        _skillCatalog = null;
        _skillCastBlockReasonCallback = null;
        _projectedSkillTargetAllowedCallback = null;
        MovementQueryService = null;
        GroundFieldDecisionCache?.Clear();
        GroundFieldDecisionCache = null;
        _availabilityViewCache.Clear();
    }

    internal BattleAiScoreInput BuildActionScoreInput(
        BattleAiQueryService _query,
        StringName actionKind,
        string actionLabel,
        StringName scoreBucketId,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyDictionary<string, object> metadata
    )
    {
        if (_scoreService == null)
        {
            Fail("BattleAiScoreContextAdapter missing score service.");
            return null;
        }
        if (!ValidateCommandActorMatch(command))
        {
            return null;
        }
        if (!ValidateCommandPreviewMetadata(command, preview, metadata))
        {
            return null;
        }

        BattleAiScoreInput scoreInput = _scoreService.BuildActionScoreInput(
            this,
            actionKind,
            actionLabel,
            scoreBucketId,
            command,
            preview,
            metadata
        );
        return ValidateScoreInput(scoreInput);
    }

    internal BattleAiScoreInput BuildSkillScoreInput(
        BattleAiQueryService _query,
        StringName skillId,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyDictionary<string, object> metadata
    )
    {
        if (_scoreService == null)
        {
            Fail("BattleAiScoreContextAdapter missing score service.");
            return null;
        }

        SkillDefinition skillDefinition = ResolveSkillDefinition(skillId);
        if (skillDefinition == null || skillDefinition.CombatProfile == null)
        {
            Fail($"BattleAiScoreContextAdapter missing SkillDefinition for {skillId}.");
            return null;
        }
        if (!ValidateCommandActorMatch(command))
        {
            return null;
        }
        if (!ValidateCommandSkillMatch(command, skillId))
        {
            return null;
        }
        if (!ValidateCommandPreviewMetadata(command, preview, metadata))
        {
            return null;
        }

        BattleAiScoreInput scoreInput = _scoreService.BuildSkillScoreInput(
            this,
            skillDefinition,
            command,
            preview,
            effectDefinitions ?? System.Array.Empty<CombatEffectDefinition>(),
            metadata
        );
        if (scoreInput != null)
        {
            StripRuntimeSkillResource(scoreInput, skillDefinition.SkillId);
        }
        return ValidateScoreInput(scoreInput);
    }

    private bool ValidateCommandActorMatch(BattleCommand command)
    {
        if (command == null || _unitState == null)
        {
            return true;
        }
        StringName commandUnitId = ProgressionDataUtils.to_string_name(command.unit_id);
        if (IsEmpty(commandUnitId))
        {
            return true;
        }
        if (commandUnitId != ProgressionDataUtils.to_string_name(_unitState.unit_id))
        {
            Fail(
                $"BattleAiScoreContextAdapter command.unit_id {commandUnitId} does not match actor unit_id {_unitState.unit_id}."
            );
            return false;
        }
        return true;
    }

    private static bool ValidateCommandSkillMatch(BattleCommand command, StringName expectedSkillId)
    {
        if (command == null)
        {
            return true;
        }
        StringName commandSkillId = ProgressionDataUtils.to_string_name(command.skill_id);
        if (IsEmpty(commandSkillId))
        {
            return true;
        }
        if (commandSkillId != ProgressionDataUtils.to_string_name(expectedSkillId))
        {
            Fail(
                $"BattleAiScoreContextAdapter command.skill_id {commandSkillId} does not match expected skill_id {expectedSkillId}."
            );
            return false;
        }
        return true;
    }

    private static bool ValidateCommandPreviewMetadata(
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyDictionary<string, object> metadata
    )
    {
        if (!BattleAiPayloadGuard.CommandIsValueObject(command))
        {
            return false;
        }
        if (!BattleAiPayloadGuard.PreviewHasNoLiveState(preview))
        {
            return false;
        }
        return BattleAiPayloadGuard.ValidateNoForbiddenObject(
            metadata,
            "score_adapter.metadata"
        );
    }

    private static BattleAiScoreInput ValidateScoreInput(BattleAiScoreInput scoreInput)
    {
        if (scoreInput == null)
        {
            Fail("BattleAiScoreContextAdapter score service returned invalid score input.");
            return null;
        }
        return BattleAiPayloadGuard.ScoreInputHasNoLiveState(scoreInput) ? scoreInput : null;
    }

    private static void StripRuntimeSkillResource(BattleAiScoreInput scoreInput, StringName skillId)
    {
        if (scoreInput == null)
        {
            return;
        }
        BattleAiScoreRuntimeMetadata metadata =
            scoreInput.runtime_action_metadata?.Clone() ?? new BattleAiScoreRuntimeMetadata();
        metadata.skill_id = ProgressionDataUtils.to_string_name(skillId);
        scoreInput.runtime_action_metadata = metadata;
        scoreInput.skill_id = metadata.skill_id;
    }

    private SkillDefinition ResolveSkillDefinition(StringName skillId)
    {
        StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
        if (IsEmpty(normalizedSkillId))
        {
            return null;
        }
        return _skillDefinitions.TryGetValue(
            normalizedSkillId,
            out SkillDefinition skillDefinition
        )
            ? skillDefinition
            : null;
    }

    private static bool Fail(string message)
    {
        return BattleAiPayloadGuard.FailLoud(
            message,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["source"] = "BattleAiScoreContextAdapter",
            }
        );
    }

    private static bool IsEmpty(StringName value)
    {
        return value == null || string.IsNullOrEmpty(value.ToString());
    }
}
