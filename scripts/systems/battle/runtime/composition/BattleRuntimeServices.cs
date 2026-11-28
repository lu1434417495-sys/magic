using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using Godot;

internal readonly struct BattleAiDecisionContextSetup
{
    internal readonly BattleState State;
    internal readonly BattleUnitState UnitState;
    internal readonly BattleGridService GridService;
    internal readonly BattleAiRuntimeActionPlan ActionPlan;
    internal readonly IReadOnlyDictionary<StringName, SkillDefinition> SkillDefinitions;
    internal readonly IReadOnlyDictionary<StringName, BarrierProfileDefinition> BarrierProfileDefinitions;
    internal readonly IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        EquipmentAbilityBindings;
    internal readonly IReadOnlyDictionary<StringName, ItemDefinition> ItemDefinitions;
    internal readonly StringName BasicAttackSkillId;
    internal readonly bool TraceEnabled;
    internal readonly ISkillCatalog SkillCatalog;
    internal readonly Func<BattleUnitState, Vector2I, int> MoveCostCallback;
    internal readonly Func<BattleUnitState, Vector2I, Vector2I, int> MoveEdgeCostCallback;
    internal readonly Func<BattleCommand, BattlePreview> PreviewCommandCallback;
    internal readonly Func<
        BattleAiContext,
        SkillDefinition,
        BattleCommand,
        BattlePreview,
        IReadOnlyList<CombatEffectDefinition>,
        IReadOnlyDictionary<string, object>,
        BattleAiSkillCandidateScoreFacts?,
        BattleAiScoreInput
    > SkillScoreInputCallback;
    internal readonly Func<
        BattleAiContext,
        StringName,
        string,
        StringName,
        BattleCommand,
        BattlePreview,
        IReadOnlyDictionary<string, object>,
        BattleAiScoreInput
    > ActionScoreInputCallback;
    internal readonly Func<BattleUnitState, SkillDefinition, BattleSkillCastBlockReasonKind>
        SkillCastBlockReasonCallback;

    internal SanitizedBattleView SanitizedView { get; init; }
    internal IBattleAiPreviewPort PreviewPort { get; init; }
    internal Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> ProjectedSkillTargetAllowedCallback { get; init; }
    internal Func<
        BattleUnitState,
        SkillDefinition,
        IReadOnlyList<CombatEffectDefinition>,
        BattleEquipmentSpellOptionSnapshot
    > EquipmentSpellOptionCallback { get; init; }
    internal Func<
        BattleUnitState,
        BattleCommand,
        BattleEquipmentSpellCast
    > EquipmentSpellCastCallback { get; init; }
    internal Func<
        BattleUnitState,
        SkillDefinition,
        IReadOnlyList<CombatEffectDefinition>,
        BattleUnitState,
        IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
    > EquipmentRangedAugmentOptionsCallback { get; init; }
    internal Func<
        BattleUnitState,
        BattleUnitState,
        BattleUnitState,
        IReadOnlyCollection<StringName>,
        int,
        bool
    > EquipmentRangedScatterTargetAllowedCallback { get; init; }
    internal Func<BattleState, BattleCommand, BattlePreview> DetachedPreviewCommandCallback { get; init; }
    internal Func<IReadOnlyList<BattlePredeterminedRollOption>>
        PredeterminedRollOptionsCallback { get; init; }

    internal BattleAiDecisionContextSetup(
        BattleState state,
        BattleUnitState unitState,
        BattleGridService gridService,
        BattleAiRuntimeActionPlan actionPlan,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        StringName basicAttackSkillId,
        bool traceEnabled,
        ISkillCatalog skillCatalog,
        Func<BattleUnitState, Vector2I, int> moveCostCallback,
        Func<BattleUnitState, Vector2I, Vector2I, int> moveEdgeCostCallback,
        Func<BattleCommand, BattlePreview> previewCommandCallback,
        Func<
            BattleAiContext,
            SkillDefinition,
            BattleCommand,
            BattlePreview,
            IReadOnlyList<CombatEffectDefinition>,
            IReadOnlyDictionary<string, object>,
            BattleAiSkillCandidateScoreFacts?,
            BattleAiScoreInput
        > skillScoreInputCallback,
        Func<
            BattleAiContext,
            StringName,
            string,
            StringName,
            BattleCommand,
            BattlePreview,
            IReadOnlyDictionary<string, object>,
            BattleAiScoreInput
        > actionScoreInputCallback,
        Func<BattleUnitState, SkillDefinition, BattleSkillCastBlockReasonKind>
            skillCastBlockReasonCallback
    )
    {
        State = state;
        UnitState = unitState;
        GridService = gridService;
        ActionPlan = actionPlan;
        SkillDefinitions = skillDefinitions;
        BarrierProfileDefinitions = barrierProfileDefinitions;
        EquipmentAbilityBindings = equipmentAbilityBindings;
        ItemDefinitions = itemDefinitions;
        BasicAttackSkillId = basicAttackSkillId;
        TraceEnabled = traceEnabled;
        SkillCatalog = skillCatalog;
        MoveCostCallback = moveCostCallback;
        MoveEdgeCostCallback = moveEdgeCostCallback;
        PreviewCommandCallback = previewCommandCallback;
        SkillScoreInputCallback = skillScoreInputCallback;
        ActionScoreInputCallback = actionScoreInputCallback;
        SkillCastBlockReasonCallback = skillCastBlockReasonCallback;
    }
}

internal readonly struct BattleAiHelperBindingContext
{
    internal readonly BattleState State;
    internal readonly BattleGridService GridService;
    internal readonly BattleUnitState UnitState;
    internal readonly IReadOnlyDictionary<StringName, SkillDefinition> SkillDefinitions;
    internal readonly IReadOnlyDictionary<StringName, BarrierProfileDefinition> BarrierProfileDefinitions;
    internal readonly IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        EquipmentAbilityBindings;
    internal readonly IReadOnlyDictionary<StringName, ItemDefinition> ItemDefinitions;
    internal readonly StringName BasicAttackSkillId;
    internal readonly ISkillCatalog SkillCatalog;
    internal readonly BattleAiScoreService ScoreService;
    internal readonly Func<StringName, Vector2I, Vector2I, int> MoveQueryCostCallback;
    internal readonly Func<
        BattleAiQueryService,
        StringName,
        string,
        StringName,
        BattleCommand,
        BattlePreview,
        IReadOnlyDictionary<string, object>,
        BattleAiScoreInput
    > QueryActionScoreInputCallback;
    internal readonly Func<StringName, bool> MovementBlockedCallback;
    internal readonly Func<BattleUnitState, Vector2I, int> MoveCostCallback;
    internal readonly Func<BattleCommand, BattlePreview> PreviewCommandCallback;
    internal readonly Func<
        BattleAiContext,
        SkillDefinition,
        BattleCommand,
        BattlePreview,
        IReadOnlyList<CombatEffectDefinition>,
        IReadOnlyDictionary<string, object>,
        BattleAiSkillCandidateScoreFacts?,
        BattleAiScoreInput
    > SkillScoreInputCallback;
    internal readonly Func<
        BattleAiContext,
        StringName,
        string,
        StringName,
        BattleCommand,
        BattlePreview,
        IReadOnlyDictionary<string, object>,
        BattleAiScoreInput
    > ActionScoreInputCallback;
    internal readonly Func<BattleUnitState, SkillDefinition, BattleSkillCastBlockReasonKind>
        SkillCastBlockReasonCallback;

    internal SanitizedBattleView SanitizedView { get; init; }
    internal IBattleAiPreviewPort PreviewPort { get; init; }
    internal Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> ProjectedSkillTargetAllowedCallback { get; init; }
    internal Func<
        BattleUnitState,
        SkillDefinition,
        IReadOnlyList<CombatEffectDefinition>,
        BattleEquipmentSpellOptionSnapshot
    > EquipmentSpellOptionCallback { get; init; }
    internal Func<
        BattleUnitState,
        BattleCommand,
        BattleEquipmentSpellCast
    > EquipmentSpellCastCallback { get; init; }
    internal Func<
        BattleUnitState,
        SkillDefinition,
        IReadOnlyList<CombatEffectDefinition>,
        BattleUnitState,
        IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
    > EquipmentRangedAugmentOptionsCallback { get; init; }
    internal Func<
        BattleUnitState,
        BattleUnitState,
        BattleUnitState,
        IReadOnlyCollection<StringName>,
        int,
        bool
    > EquipmentRangedScatterTargetAllowedCallback { get; init; }
    internal Func<BattleState, BattleCommand, BattlePreview> DetachedPreviewCommandCallback { get; init; }
    internal Func<IReadOnlyList<BattlePredeterminedRollOption>>
        PredeterminedRollOptionsCallback { get; init; }

    internal BattleAiHelperBindingContext(
        BattleState state,
        BattleGridService gridService,
        BattleUnitState unitState,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        StringName basicAttackSkillId,
        ISkillCatalog skillCatalog,
        BattleAiScoreService scoreService,
        Func<StringName, Vector2I, Vector2I, int> moveQueryCostCallback,
        Func<
            BattleAiQueryService,
            StringName,
            string,
            StringName,
            BattleCommand,
            BattlePreview,
            IReadOnlyDictionary<string, object>,
            BattleAiScoreInput
        > queryActionScoreInputCallback,
        Func<StringName, bool> movementBlockedCallback,
        Func<BattleUnitState, Vector2I, int> moveCostCallback,
        Func<BattleCommand, BattlePreview> previewCommandCallback,
        Func<
            BattleAiContext,
            SkillDefinition,
            BattleCommand,
            BattlePreview,
            IReadOnlyList<CombatEffectDefinition>,
            IReadOnlyDictionary<string, object>,
            BattleAiSkillCandidateScoreFacts?,
            BattleAiScoreInput
        > skillScoreInputCallback,
        Func<
            BattleAiContext,
            StringName,
            string,
            StringName,
            BattleCommand,
            BattlePreview,
            IReadOnlyDictionary<string, object>,
            BattleAiScoreInput
        > actionScoreInputCallback,
        Func<BattleUnitState, SkillDefinition, BattleSkillCastBlockReasonKind>
            skillCastBlockReasonCallback
    )
    {
        State = state;
        GridService = gridService;
        UnitState = unitState;
        SkillDefinitions = skillDefinitions;
        BarrierProfileDefinitions = barrierProfileDefinitions;
        EquipmentAbilityBindings = equipmentAbilityBindings;
        ItemDefinitions = itemDefinitions;
        BasicAttackSkillId = basicAttackSkillId;
        SkillCatalog = skillCatalog;
        ScoreService = scoreService;
        MoveQueryCostCallback = moveQueryCostCallback;
        QueryActionScoreInputCallback = queryActionScoreInputCallback;
        MovementBlockedCallback = movementBlockedCallback;
        MoveCostCallback = moveCostCallback;
        PreviewCommandCallback = previewCommandCallback;
        SkillScoreInputCallback = skillScoreInputCallback;
        ActionScoreInputCallback = actionScoreInputCallback;
        SkillCastBlockReasonCallback = skillCastBlockReasonCallback;
    }
}

internal sealed class BattleRuntimeServices : IDisposable
{
    internal BattleMovementService Movement { get; } = new();
    internal BattleGroundEffectService GroundEffects { get; } = new();
    internal BattleSpecialSkillResolver SpecialSkills { get; } = new();
    internal BattleMovementQueryService AiMovementQuery { get; } = new();
    internal BattleAiScoreContextAdapter AiScoreContextAdapter { get; } = new();
    internal BattleAiQueryService AiQuery { get; } = new();
    internal BattleAiCandidateEvaluationService AiCandidateEvaluation { get; } = new();
    internal BattleAiContext AiDecisionContext { get; } = new();
    internal BattleContingencySystem Contingencies { get; } = new();

    private bool _disposed;
    private bool _runtimeSidecarsBound;
    private bool _aiHelperBindingsActive;
    private long _battleEpoch = long.MinValue;
    private BattleAiPreviewPortBridgeService _boundPreviewPortBridge;

    internal bool HasAiRuntimeBindings =>
        _aiHelperBindingsActive
        || AiDecisionContext.HasRuntimeBindings
        || AiQuery.HasRuntimeBindings
        || AiScoreContextAdapter.HasRuntimeBindings
        || (_boundPreviewPortBridge?.HasDecisionScope == true);

    internal bool HasRuntimeSidecarBindings => _runtimeSidecarsBound;

    internal void BeginBattle(long battleEpoch)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_battleEpoch == battleEpoch)
        {
            return;
        }

        ClearRuntimeBindings();
        AiMovementQuery.BeginBattle(battleEpoch);
        _battleEpoch = battleEpoch;
    }

    internal void EndBattle()
    {
        Exception accumulatedFailure = null;
        RunTeardownStep(ref accumulatedFailure, ClearRuntimeBindings);
        RunTeardownStep(ref accumulatedFailure, AiDecisionContext.DisposeRuntime);
        RunTeardownStep(ref accumulatedFailure, AiQuery.DisposeRuntime);
        RunTeardownStep(ref accumulatedFailure, AiMovementQuery.EndBattle);
        _battleEpoch = long.MinValue;
        Rethrow(accumulatedFailure);
    }

    internal void ClearCatalogBindings()
    {
        Exception accumulatedFailure = null;
        RunTeardownStep(ref accumulatedFailure, AiDecisionContext.ClearCatalogBindings);
        RunTeardownStep(ref accumulatedFailure, AiQuery.ClearCatalogBindings);
        RunTeardownStep(ref accumulatedFailure, () => AiMovementQuery.SetEquipmentAbilityBindings(null));
        Rethrow(accumulatedFailure);
    }

    internal void SetupRuntimeSidecars(
        BattleRuntimeModule runtime,
        IBattleContingencyRuntimePort contingencyRuntimePort,
        IBattleGroundEffectRuntimePort groundEffectRuntimePort,
        IBattleMovementRuntimePort movementRuntimePort,
        IBattleSpecialSkillRuntimePort specialSkillRuntimePort
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(groundEffectRuntimePort);
        ArgumentNullException.ThrowIfNull(movementRuntimePort);
        ArgumentNullException.ThrowIfNull(specialSkillRuntimePort);
        GroundEffects.Setup(groundEffectRuntimePort);
        SpecialSkills.Setup(specialSkillRuntimePort);
        Movement.Setup(movementRuntimePort);
        Movement.VoluntaryStepPaymentSink = runtime.OnVoluntaryTerrainStepPaid;
        Contingencies.Setup(contingencyRuntimePort);
        _runtimeSidecarsBound = runtime != null;
    }

    internal BattleAiContext PrepareAiContextForDecision(BattleAiDecisionContextSetup context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (context.PreviewPort is BattleAiPreviewPortBridgeService previewPortBridge)
        {
            _boundPreviewPortBridge = previewPortBridge;
        }
        if (context.SanitizedView.IsValid)
        {
            AiDecisionContext.ResetForDecision(
                context.SanitizedView,
                context.GridService,
                context.ActionPlan,
                context.SkillDefinitions,
                context.TraceEnabled,
                context.SkillCatalog,
                context.BarrierProfileDefinitions,
                context.EquipmentAbilityBindings,
                context.ItemDefinitions,
                context.BasicAttackSkillId,
                context.PreviewPort
            );
        }
        else
        {
            AiDecisionContext.ResetForDecision(
                context.State,
                context.UnitState,
                context.GridService,
                context.ActionPlan,
                context.SkillDefinitions,
                context.TraceEnabled,
                context.SkillCatalog,
                context.BarrierProfileDefinitions,
                context.EquipmentAbilityBindings,
                context.ItemDefinitions,
                context.BasicAttackSkillId
            );
            AiDecisionContext.PreviewPort = context.PreviewPort;
        }
        BindContextCallbacks(AiDecisionContext, context);
        return AiDecisionContext;
    }

    internal void BindAiHelperServicesForDecision(
        BattleAiHelperBindingContext context,
        BattleAiContext aiContext
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (
            context.UnitState == null
            || aiContext == null
            || (context.State == null && !context.SanitizedView.IsValid)
            || context.GridService == null
        )
        {
            return;
        }
        if (_battleEpoch == long.MinValue)
        {
            throw new InvalidOperationException(
                "AI helper services cannot bind before the battle cache epoch is initialized."
            );
        }

        if (context.PreviewPort is BattleAiPreviewPortBridgeService previewPortBridge)
        {
            _boundPreviewPortBridge = previewPortBridge;
        }
        if (context.SanitizedView.IsValid && !aiContext.SanitizedView.IsValid)
        {
            aiContext.BindSanitizedView(context.SanitizedView);
        }
        if (context.PreviewPort != null)
        {
            aiContext.PreviewPort = context.PreviewPort;
        }

        aiContext.SetBasicAttackSkillId(context.BasicAttackSkillId);
        BindContextCallbacks(aiContext, context);

        using (new BattleAiTraceSpan("bind_ai_helpers:movement_query_setup"))
        {
            AiMovementQuery.SetEquipmentAbilityBindings(context.EquipmentAbilityBindings);
            if (context.SanitizedView.IsValid)
            {
                BattleAiSanitizedGridBridge.SetupMovementQuery(
                    AiMovementQuery,
                    _battleEpoch,
                    context.SanitizedView,
                    context.GridService,
                    context.MoveQueryCostCallback
                );
            }
            else
            {
                AiMovementQuery.Setup(
                    _battleEpoch,
                    context.State,
                    context.GridService,
                    context.MoveQueryCostCallback
                );
            }
        }

        using (new BattleAiTraceSpan("bind_ai_helpers:score_adapter_setup"))
        {
            if (context.SanitizedView.IsValid)
            {
                AiScoreContextAdapter.Setup(
                    context.ScoreService,
                    context.SanitizedView,
                    context.GridService,
                    context.SkillCatalog,
                    context.SkillDefinitions,
                    context.BarrierProfileDefinitions,
                    context.SkillCastBlockReasonCallback,
                    context.EquipmentAbilityBindings,
                    context.ItemDefinitions,
                    context.BasicAttackSkillId,
                    context.ProjectedSkillTargetAllowedCallback,
                    AiMovementQuery
                );
            }
            else
            {
                AiScoreContextAdapter.Setup(
                    context.ScoreService,
                    context.State,
                    context.UnitState,
                    context.GridService,
                    context.SkillCatalog,
                    context.SkillDefinitions,
                    context.BarrierProfileDefinitions,
                    context.SkillCastBlockReasonCallback,
                    context.EquipmentAbilityBindings,
                    context.ItemDefinitions,
                    context.BasicAttackSkillId,
                    context.ProjectedSkillTargetAllowedCallback,
                    AiMovementQuery
                );
            }
        }

        using (new BattleAiTraceSpan("bind_ai_helpers:query_setup"))
        {
            if (context.SanitizedView.IsValid)
            {
                AiQuery.Setup(
                    context.SanitizedView,
                    context.GridService,
                    context.SkillDefinitions,
                    context.QueryActionScoreInputCallback,
                    AiMovementQuery,
                    context.MovementBlockedCallback,
                    context.SkillCatalog,
                    context.EquipmentAbilityBindings,
                    context.ItemDefinitions
                );
            }
            else
            {
                AiQuery.Setup(
                    context.State,
                    context.GridService,
                    context.UnitState.unit_id,
                    context.SkillDefinitions,
                    context.QueryActionScoreInputCallback,
                    AiMovementQuery,
                    context.MovementBlockedCallback,
                    context.SkillCatalog,
                    context.EquipmentAbilityBindings,
                    context.ItemDefinitions
                );
            }
        }

        using (new BattleAiTraceSpan("bind_ai_helpers:candidate_setup"))
        {
            AiCandidateEvaluation.Setup(context.ScoreService);
        }

        aiContext.ai_query_service = AiQuery;
        aiContext.candidate_evaluator = AiCandidateEvaluation;
        _aiHelperBindingsActive = true;
    }

    internal BattleAiScoreInput BuildActionScoreInput(
        BattleAiQueryService service,
        StringName actionKind,
        string actionLabel,
        StringName scoreBucketId,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyDictionary<string, object> metadata
    )
    {
        return AiScoreContextAdapter.BuildActionScoreInput(
            service,
            actionKind,
            actionLabel,
            scoreBucketId,
            command,
            preview,
            metadata
        );
    }

    internal void ClearRuntimeBindings()
    {
        // Clear in reverse borrower order. Movement query topology/path caches are plain
        // battle-lifetime values; only its decision-scoped state/grid/callback bindings end here.
        _aiHelperBindingsActive = false;
        BattleAiPreviewPortBridgeService previewPortBridge = _boundPreviewPortBridge;
        _boundPreviewPortBridge = null;
        Exception accumulatedFailure = null;
        RunTeardownStep(ref accumulatedFailure, AiDecisionContext.ClearRuntimeBindings);
        RunTeardownStep(ref accumulatedFailure, AiQuery.ClearRuntimeBindings);
        RunTeardownStep(ref accumulatedFailure, AiScoreContextAdapter.ClearRuntimeBindings);
        RunTeardownStep(ref accumulatedFailure, AiMovementQuery.ClearRuntimeBindings);
        RunTeardownStep(ref accumulatedFailure, () => previewPortBridge?.ClearDecisionScope());
        Rethrow(accumulatedFailure);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _runtimeSidecarsBound = false;
        Exception accumulatedFailure = null;
        RunTeardownStep(ref accumulatedFailure, EndBattle);
        RunTeardownStep(ref accumulatedFailure, Contingencies.Dispose);
        RunTeardownStep(ref accumulatedFailure, GroundEffects.Dispose);
        RunTeardownStep(ref accumulatedFailure, SpecialSkills.Dispose);
        RunTeardownStep(ref accumulatedFailure, Movement.Dispose);
        RunTeardownStep(ref accumulatedFailure, AiMovementQuery.Dispose);
        Rethrow(accumulatedFailure);
    }

    private static void RunTeardownStep(ref Exception accumulatedFailure, Action action)
    {
        try
        {
            action?.Invoke();
        }
        catch (Exception exception)
        {
            accumulatedFailure ??= exception;
        }
    }

    private static void Rethrow(Exception failure)
    {
        if (failure != null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static void BindContextCallbacks(
        BattleAiContext aiContext,
        BattleAiDecisionContextSetup context
    )
    {
        aiContext.move_cost_callback = context.MoveCostCallback;
        aiContext.move_edge_cost_callback = context.MoveEdgeCostCallback;
        aiContext.preview_command_callback = context.PreviewCommandCallback;
        aiContext.detached_preview_command_callback = context.DetachedPreviewCommandCallback;
        aiContext.predetermined_roll_options_callback =
            context.PredeterminedRollOptionsCallback;
        aiContext.skill_score_input_callback = context.SkillScoreInputCallback;
        aiContext.action_score_input_callback = context.ActionScoreInputCallback;
        aiContext.skill_cast_block_reason_callback = context.SkillCastBlockReasonCallback;
        aiContext.projected_skill_target_allowed_callback = context.ProjectedSkillTargetAllowedCallback;
        aiContext.equipment_spell_option_callback = context.EquipmentSpellOptionCallback;
        aiContext.equipment_spell_cast_callback = context.EquipmentSpellCastCallback;
        aiContext.equipment_ranged_augment_options_callback =
            context.EquipmentRangedAugmentOptionsCallback;
        aiContext.equipment_ranged_scatter_target_allowed_callback =
            context.EquipmentRangedScatterTargetAllowedCallback;
    }

    private static void BindContextCallbacks(
        BattleAiContext aiContext,
        BattleAiHelperBindingContext context
    )
    {
        aiContext.move_cost_callback = context.MoveCostCallback;
        aiContext.move_edge_cost_callback = context.MoveQueryCostCallback == null
            ? null
            : (unitState, fromCoord, toCoord) =>
                context.MoveQueryCostCallback(unitState?.unit_id ?? new StringName(""), fromCoord, toCoord);
        aiContext.preview_command_callback = context.PreviewCommandCallback;
        aiContext.detached_preview_command_callback = context.DetachedPreviewCommandCallback;
        aiContext.predetermined_roll_options_callback =
            context.PredeterminedRollOptionsCallback;
        aiContext.skill_score_input_callback = context.SkillScoreInputCallback;
        aiContext.action_score_input_callback = context.ActionScoreInputCallback;
        aiContext.skill_cast_block_reason_callback = context.SkillCastBlockReasonCallback;
        aiContext.projected_skill_target_allowed_callback = context.ProjectedSkillTargetAllowedCallback;
        aiContext.equipment_spell_option_callback = context.EquipmentSpellOptionCallback;
        aiContext.equipment_spell_cast_callback = context.EquipmentSpellCastCallback;
        aiContext.equipment_ranged_augment_options_callback =
            context.EquipmentRangedAugmentOptionsCallback;
        aiContext.equipment_ranged_scatter_target_allowed_callback =
            context.EquipmentRangedScatterTargetAllowedCallback;
    }
}
