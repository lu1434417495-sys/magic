using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class BattleAiContext : IBattleAiScoreContext
{
    private static readonly StringName StatusTaunted = "taunted";
    private static readonly StringName AnonymousAction = "anonymous_action";

    private static readonly HashSet<string> RuntimeFixedMetadataKeys = new()
    {
        "generated",
        "state_id",
        "slot_id",
        "skill_id",
        "variant_id",
        "action_family",
        "source_action_id",
        "identity_key",
        "score_bucket_id",
        "action_id",
    };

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

    private IReadOnlyDictionary<StringName, SkillDefinition> _skillDefinitionsSource;
    private int _skillDefinitionsSourceCount = -1;
    private Dictionary<StringName, SkillDefinition> _skillDefinitionsById = new();
    private IReadOnlyDictionary<StringName, SkillDefinition> _skillDefinitionsReadOnlyView =
        EmptySkillDefinitions;
    private ISkillCatalog _cachedSkillCatalog;
    private long _cachedSkillCatalogRevision = long.MinValue;
    private IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        _equipmentAbilityBindings = EmptyEquipmentAbilityBindings;
    private IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions =
        EmptyItemDefinitions;
    private IReadOnlyDictionary<StringName, BarrierProfileDefinition>
        _barrierProfileDefinitionsSource;
    private int _barrierProfileDefinitionsSourceCount = -1;
    private Dictionary<StringName, BarrierProfileDefinition>
        _barrierProfileDefinitionsById = new();
    private IReadOnlyDictionary<StringName, BarrierProfileDefinition>
        _barrierProfileDefinitionsReadOnlyView = EmptyBarrierProfileDefinitions;
    private ISkillCatalog _cachedBarrierSkillCatalog;
    private long _cachedBarrierSkillCatalogRevision = long.MinValue;
    private int _skillDefinitionRebuildCount;
    private int _barrierProfileRebuildCount;

    internal SanitizedBattleView SanitizedView { get; private set; }
    SanitizedBattleView IBattleAiScoreContext.SanitizedView => ResolveEffectiveSanitizedView();
    internal IReadOnlyList<BattleObservationClue> ObservationClues { get; set; } = Array.Empty<BattleObservationClue>();
    public BattleUnitState unit_state { get; set; }
    public BattleGridService grid_service { get; set; }
    public StringName basic_attack_skill_id { get; private set; } = "";
    public BattleAiScoreProfileDefinition active_score_profile { get; set; }
    internal ISkillCatalog skill_catalog { get; private set; }
    IReadOnlyDictionary<StringName, SkillDefinition> IBattleAiScoreContext.skill_definitions =>
        BuildReadOnlySkillDefinitionView();
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IBattleAiScoreContext.equipment_ability_bindings => _equipmentAbilityBindings;
    IReadOnlyDictionary<StringName, ItemDefinition> IBattleAiScoreContext.item_definitions =>
        _itemDefinitions;
    IReadOnlyDictionary<StringName, BarrierProfileDefinition> IBattleAiScoreContext.barrier_profile_definitions =>
        BuildReadOnlyBarrierProfileDefinitionView();
    ISkillCatalog IBattleAiScoreContext.skill_catalog => skill_catalog;
    BattleEquipmentSpellCast IBattleAiScoreContext.equipment_spell_cast =>
        _scoringEquipmentSpellCast;
    BattleSkillAvailabilityView IBattleAiScoreContext.GetSkillAvailabilityView(
        BattleSkillAvailabilityQuery query
    ) => GetSkillAvailabilityView(query);
    private BattleEquipmentSpellCast _scoringEquipmentSpellCast;
    internal Func<
        BattleAiContext,
        SkillDefinition,
        BattleCommand,
        BattlePreview,
        IReadOnlyList<CombatEffectDefinition>,
        IReadOnlyDictionary<string, object>,
        BattleAiSkillCandidateScoreFacts?,
        BattleAiScoreInput
    > skill_score_input_callback { get; set; }
    public Func<
        BattleAiContext,
        StringName,
        string,
        StringName,
        BattleCommand,
        BattlePreview,
        IReadOnlyDictionary<string, object>,
        BattleAiScoreInput
    > action_score_input_callback { get; set; }
    public Func<BattleCommand, BattlePreview> preview_command_callback { get; set; }
    internal IBattleAiPreviewPort PreviewPort { get; set; }
    internal StringName RestrictedSkillEntryId { get; set; } = "";
    internal Func<IReadOnlyList<BattlePredeterminedRollOption>>
        predetermined_roll_options_callback { get; set; }
    public Func<BattleUnitState, Vector2I, int> move_cost_callback { get; set; }
    public Func<BattleUnitState, Vector2I, Vector2I, int> move_edge_cost_callback { get; set; }
    public Func<
        BattleUnitState,
        SkillDefinition,
        BattleSkillCastBlockReasonKind
    > skill_cast_block_reason_callback { get; set; }
    public Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> projected_skill_target_allowed_callback { get; set; }
    internal Func<
        BattleUnitState,
        SkillDefinition,
        IReadOnlyList<CombatEffectDefinition>,
        BattleEquipmentSpellOptionSnapshot
    > equipment_spell_option_callback { get; set; }
    internal Func<
        BattleUnitState,
        BattleCommand,
        BattleEquipmentSpellCast
    > equipment_spell_cast_callback { get; set; }
    internal Func<
        BattleUnitState,
        SkillDefinition,
        IReadOnlyList<CombatEffectDefinition>,
        BattleUnitState,
        IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
    > equipment_ranged_augment_options_callback { get; set; }
    internal Func<
        BattleUnitState,
        BattleUnitState,
        BattleUnitState,
        IReadOnlyCollection<StringName>,
        int,
        bool
    > equipment_ranged_scatter_target_allowed_callback { get; set; }
    internal BattleAiRuntimeActionPlan runtime_action_plan { get; set; }
    internal BattleAiQueryService ai_query_service;
    internal BattleAiCandidateEvaluationService candidate_evaluator { get; set; }
    public bool trace_enabled { get; set; }

    private int _action_trace_nonce;
    private readonly List<RuntimeActionMetadata> _action_metadata_stack = new();
    private readonly List<AiActionTrace> _action_trace_entries = new();
    private readonly List<string> _mutation_guard_violation_entries = new();
    private readonly BattleAiSkillAffordanceClassifier _skill_affordance_classifier = new();
    private readonly Dictionary<StringName, BattleAiSkillAffordanceRecord> _skill_affordance_records_by_skill_id =
        new();
    private readonly Dictionary<StringName, BattleAiSkillAffordanceRecord> _skill_affordance_records_by_skill_entry_id =
        new();
    private readonly Dictionary<TargetSortCacheKey, List<BattleUnitState>> _sorted_target_units_cache =
        new();
    internal interface IBattleAiDecisionCache
    {
        void Clear();
    }

    internal IBattleAiDecisionCache GroundFieldDecisionCache { get; set; }
    // The container is reused, but ClearDecisionState removes every entry and live-unit borrow.
    internal IBattleAiDecisionCache ScreeningDecisionCache { get; set; }

    private readonly BattleAiSkillAvailabilityCache _availabilityViewCache = new();

    private readonly record struct TargetSortCacheKey(StringName TargetFilter, StringName Selector);

    private sealed class RuntimeActionMetadata
    {
        public bool generated;
        public StringName state_id = "";
        public StringName slot_id = "";
        public StringName slot_role = "";
        public StringName skill_id = "";
        public StringName variant_id = "";
        public StringName action_family = "";
        public StringName source_action_id = "";
        public StringName score_bucket_id = "";
        public StringName action_id = "";
        public string identity_key = "";

        public RuntimeActionMetadata Clone()
        {
            return new RuntimeActionMetadata
            {
                generated = generated,
                state_id = state_id,
                slot_id = slot_id,
                slot_role = slot_role,
                skill_id = skill_id,
                variant_id = variant_id,
                action_family = action_family,
                source_action_id = source_action_id,
                score_bucket_id = score_bucket_id,
                action_id = action_id,
                identity_key = identity_key ?? "",
            };
        }

        public bool ContainsKey(string key)
        {
            return key switch
            {
                "generated" => generated,
                "state_id" => !BattleAiContext.IsEmpty(state_id),
                "slot_id" => !BattleAiContext.IsEmpty(slot_id),
                "slot_role" => !BattleAiContext.IsEmpty(slot_role),
                "skill_id" => !BattleAiContext.IsEmpty(skill_id),
                "variant_id" => !BattleAiContext.IsEmpty(variant_id),
                "action_family" => !BattleAiContext.IsEmpty(action_family),
                "source_action_id" => !BattleAiContext.IsEmpty(source_action_id),
                "score_bucket_id" => !BattleAiContext.IsEmpty(score_bucket_id),
                "action_id" => !BattleAiContext.IsEmpty(action_id),
                "identity_key" => !string.IsNullOrEmpty(identity_key),
                _ => false,
            };
        }

        public void MergeFrom(RuntimeActionMetadata incoming)
        {
            if (incoming == null)
                return;
            if (incoming.generated && ShouldMerge("generated"))
                generated = true;
            MergeStringName("state_id", incoming.state_id);
            MergeStringName("slot_id", incoming.slot_id);
            MergeStringName("slot_role", incoming.slot_role);
            MergeStringName("skill_id", incoming.skill_id);
            MergeStringName("variant_id", incoming.variant_id);
            MergeStringName("action_family", incoming.action_family);
            MergeStringName("source_action_id", incoming.source_action_id);
            MergeStringName("score_bucket_id", incoming.score_bucket_id);
            MergeStringName("action_id", incoming.action_id);
            if (!string.IsNullOrEmpty(incoming.identity_key) && ShouldMerge("identity_key"))
                identity_key = incoming.identity_key;
        }

        public RuntimeActionMetadata ExportMetadata()
        {
            return new RuntimeActionMetadata
            {
                generated = generated,
                state_id = state_id,
                slot_id = slot_id,
                skill_id = skill_id,
                variant_id = variant_id,
                action_family = action_family,
                source_action_id = source_action_id,
                identity_key = identity_key ?? "",
            };
        }

        public bool IsMetadataEmpty()
        {
            return !generated
                && BattleAiContext.IsEmpty(state_id)
                && BattleAiContext.IsEmpty(slot_id)
                && BattleAiContext.IsEmpty(slot_role)
                && BattleAiContext.IsEmpty(skill_id)
                && BattleAiContext.IsEmpty(variant_id)
                && BattleAiContext.IsEmpty(action_family)
                && BattleAiContext.IsEmpty(source_action_id)
                && BattleAiContext.IsEmpty(score_bucket_id)
                && BattleAiContext.IsEmpty(action_id)
                && string.IsNullOrEmpty(identity_key);
        }

        public Dictionary<string, object> ToTraceDictionary(bool includeRuntimeExport = false)
        {
            var result = new Dictionary<string, object>(StringComparer.Ordinal);
            if (generated)
                result["generated"] = true;
            AddTraceStringName(result, "state_id", state_id);
            AddTraceStringName(result, "slot_id", slot_id);
            AddTraceStringName(result, "slot_role", slot_role);
            AddTraceStringName(result, "skill_id", skill_id);
            AddTraceStringName(result, "variant_id", variant_id);
            AddTraceStringName(result, "action_family", action_family);
            AddTraceStringName(result, "source_action_id", source_action_id);
            AddTraceStringName(result, "score_bucket_id", score_bucket_id);
            AddTraceStringName(result, "action_id", action_id);
            if (!string.IsNullOrEmpty(identity_key))
                result["identity_key"] = identity_key;
            if (includeRuntimeExport)
            {
                RuntimeActionMetadata exportMetadata = ExportMetadata();
                if (!exportMetadata.IsMetadataEmpty())
                    result["runtime_action_metadata"] = exportMetadata.ToTraceDictionary();
            }
            return result;
        }

        public static RuntimeActionMetadata FromTraceDictionary(
            IReadOnlyDictionary<string, object> source
        )
        {
            if (source == null)
                return new RuntimeActionMetadata();

            var result = new RuntimeActionMetadata
            {
                generated = ReadTraceBoolValue(source, "generated"),
                state_id = ReadTraceStringNameValue(source, "state_id"),
                slot_id = ReadTraceStringNameValue(source, "slot_id"),
                slot_role = ReadTraceStringNameValue(source, "slot_role"),
                skill_id = ReadTraceStringNameValue(source, "skill_id"),
                variant_id = ReadTraceStringNameValue(source, "variant_id"),
                action_family = ReadTraceStringNameValue(source, "action_family"),
                source_action_id = ReadTraceStringNameValue(source, "source_action_id"),
                score_bucket_id = ReadTraceStringNameValue(source, "score_bucket_id"),
                action_id = ReadTraceStringNameValue(source, "action_id"),
                identity_key = ReadTraceTextValue(source, "identity_key"),
            };
            if (
                TryReadTraceDictionaryValue(
                    source,
                    "runtime_action_metadata",
                    out IReadOnlyDictionary<string, object> runtimeMetadata
                )
            )
            {
                result.MergeFrom(FromTraceDictionary(runtimeMetadata));
            }
            return result;
        }

        public static RuntimeActionMetadata FromPlanMetadata(
            BattleAiRuntimeActionPlan.RuntimeActionMetadata source
        )
        {
            if (source == null)
            {
                return new RuntimeActionMetadata();
            }
            var result = new RuntimeActionMetadata
            {
                generated = source.generated,
                state_id = source.state_id,
                slot_id = source.slot_id,
                slot_role = source.slot_role,
                skill_id = source.skill_id,
                variant_id = source.variant_id,
                action_family = source.action_family,
                source_action_id = source.source_action_id,
                score_bucket_id = source.score_bucket_id,
                action_id = source.action_id,
                identity_key = source.identity_key ?? "",
            };
            if (source.runtime_action_metadata != null)
            {
                result.MergeFrom(
                    new RuntimeActionMetadata
                    {
                        generated = source.runtime_action_metadata.generated,
                        state_id = source.runtime_action_metadata.state_id,
                        slot_id = source.runtime_action_metadata.slot_id,
                        slot_role = source.runtime_action_metadata.slot_role,
                        skill_id = source.runtime_action_metadata.skill_id,
                        variant_id = source.runtime_action_metadata.variant_id,
                        action_family = source.runtime_action_metadata.action_family,
                        source_action_id = source.runtime_action_metadata.source_action_id,
                        identity_key = source.runtime_action_metadata.identity_key ?? "",
                    }
                );
            }
            return result;
        }

        private bool ShouldMerge(string key) =>
            !_is_runtime_fixed_metadata_key(key) || !ContainsKey(key);

        private void MergeStringName(string key, StringName value)
        {
            if (BattleAiContext.IsEmpty(value) || !ShouldMerge(key))
                return;
            switch (key)
            {
                case "state_id":
                    state_id = value;
                    break;
                case "slot_id":
                    slot_id = value;
                    break;
                case "slot_role":
                    slot_role = value;
                    break;
                case "skill_id":
                    skill_id = value;
                    break;
                case "variant_id":
                    variant_id = value;
                    break;
                case "action_family":
                    action_family = value;
                    break;
                case "source_action_id":
                    source_action_id = value;
                    break;
                case "score_bucket_id":
                    score_bucket_id = value;
                    break;
                case "action_id":
                    action_id = value;
                    break;
            }
        }

        private static void AddTraceStringName(
            Dictionary<string, object> result,
            string key,
            StringName value
        )
        {
            if (!BattleAiContext.IsEmpty(value))
                result[key] = value;
        }

        private static bool ReadTraceBoolValue(
            IReadOnlyDictionary<string, object> source,
            string key
        )
        {
            if (
                source == null
                || string.IsNullOrEmpty(key)
                || !source.TryGetValue(key, out object value)
                || value == null
            )
            {
                return false;
            }
            return value switch
            {
                bool boolValue => boolValue,
                Variant variant when variant.VariantType == Variant.Type.Bool => variant.AsBool(),
                _ => false,
            };
        }

        private static StringName ReadTraceStringNameValue(
            IReadOnlyDictionary<string, object> source,
            string key
        )
        {
            if (
                source == null
                || string.IsNullOrEmpty(key)
                || !source.TryGetValue(key, out object value)
                || value == null
            )
            {
                return "";
            }
            return value switch
            {
                StringName stringName => stringName,
                string text when !string.IsNullOrEmpty(text) => new StringName(text),
                Variant variant when variant.VariantType == Variant.Type.StringName =>
                    variant.AsStringName(),
                Variant variant when variant.VariantType == Variant.Type.String =>
                    new StringName(variant.AsString()),
                _ => "",
            };
        }

        private static string ReadTraceTextValue(
            IReadOnlyDictionary<string, object> source,
            string key
        )
        {
            if (
                source == null
                || string.IsNullOrEmpty(key)
                || !source.TryGetValue(key, out object value)
                || value == null
            )
            {
                return "";
            }
            return value switch
            {
                string text => text,
                StringName stringName => stringName.ToString(),
                Variant variant when variant.VariantType == Variant.Type.String =>
                    variant.AsString(),
                Variant variant when variant.VariantType == Variant.Type.StringName =>
                    variant.AsStringName().ToString(),
                _ => value.ToString() ?? "",
            };
        }

        private static bool TryReadTraceDictionaryValue(
            IReadOnlyDictionary<string, object> source,
            string key,
            out IReadOnlyDictionary<string, object> dictionary
        )
        {
            dictionary = null;
            if (
                source == null
                || string.IsNullOrEmpty(key)
                || !source.TryGetValue(key, out object value)
                || value == null
            )
            {
                return false;
            }
            if (value is IReadOnlyDictionary<string, object> readOnlyDictionary)
            {
                dictionary = readOnlyDictionary;
                return true;
            }
            if (value is Dictionary<string, object> concreteDictionary)
            {
                dictionary = concreteDictionary;
                return true;
            }
            return false;
        }
    }

    internal BattleAiQueryService GetAiQueryService()
    {
        return ai_query_service;
    }

    internal void SetBasicAttackSkillId(StringName basicAttackSkillId)
    {
        basic_attack_skill_id = basicAttackSkillId ?? "";
    }

    internal void BindSanitizedView(SanitizedBattleView view)
    {
        SanitizedView = view;
        if (!view.IsValid)
        {
            ObservationClues = Array.Empty<BattleObservationClue>();
            return;
        }
        ObservationClues = view.ObservationClues;
        SyncRawStateFromSanitizedView(view);
    }

    internal void ResetForDecision(
        SanitizedBattleView sanitizedView,
        BattleGridService battleGridService,
        BattleAiRuntimeActionPlan actionPlan,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        bool traceEnabled,
        ISkillCatalog skillCatalog = null,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null,
        StringName basicAttackSkillId = default,
        IBattleAiPreviewPort previewPort = null
    )
    {
        ClearRawStateOnly();
        ResetForDecisionCore(
            BattleAiSanitizedBridge.GetActorUnit(sanitizedView),
            battleGridService,
            actionPlan,
            skillDefinitions,
            traceEnabled,
            skillCatalog,
            barrierProfileDefinitions,
            equipmentAbilityBindings,
            itemDefinitions,
            basicAttackSkillId
        );
        BindSanitizedView(sanitizedView);
        PreviewPort = previewPort;
    }

    private void ResetForDecisionCore(
        BattleUnitState actorUnitState,
        BattleGridService battleGridService,
        BattleAiRuntimeActionPlan actionPlan,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        bool traceEnabled,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        StringName basicAttackSkillId
    )
    {
        SanitizedView = default;
        PreviewPort = null;
        ObservationClues = Array.Empty<BattleObservationClue>();
        unit_state = actorUnitState;
        grid_service = battleGridService;
        basic_attack_skill_id = basicAttackSkillId ?? "";
        active_score_profile = null;
        skill_catalog = skillCatalog;
        runtime_action_plan = actionPlan;
        trace_enabled = traceEnabled;
        ai_query_service = null;
        candidate_evaluator = null;
        ClearDecisionState();
        SetSkillDefinitionsCached(
            skillDefinitions
                ?? skillCatalog?.GetSkillDefinitionsTyped()
                ?? EmptySkillDefinitions,
            skillCatalog
        );
        SetBarrierProfileDefinitionsCached(barrierProfileDefinitions, skillCatalog);
        _equipmentAbilityBindings = equipmentAbilityBindings ?? EmptyEquipmentAbilityBindings;
        _itemDefinitions = itemDefinitions ?? EmptyItemDefinitions;
    }

    internal void ClearRuntimeBindings()
    {
        SanitizedView = default;
        PreviewPort = null;
        ObservationClues = Array.Empty<BattleObservationClue>();
        ClearRawStateBindings();
        unit_state = null;
        grid_service = null;
        basic_attack_skill_id = "";
        active_score_profile = null;
        runtime_action_plan = null;
        ai_query_service = null;
        candidate_evaluator = null;
        trace_enabled = false;
        move_cost_callback = null;
        move_edge_cost_callback = null;
        preview_command_callback = null;
        RestrictedSkillEntryId = "";
        predetermined_roll_options_callback = null;
        skill_score_input_callback = null;
        action_score_input_callback = null;
        skill_cast_block_reason_callback = null;
        projected_skill_target_allowed_callback = null;
        equipment_spell_option_callback = null;
        equipment_spell_cast_callback = null;
        equipment_ranged_augment_options_callback = null;
        equipment_ranged_scatter_target_allowed_callback = null;
        _scoringEquipmentSpellCast = null;
        ClearDecisionState();
    }

    internal void ClearCatalogBindings()
    {
        _availabilityViewCache.Clear();
        _skillDefinitionsSource = null;
        _skillDefinitionsSourceCount = -1;
        _cachedSkillCatalog = null;
        _cachedSkillCatalogRevision = long.MinValue;
        skill_catalog = null;
        _equipmentAbilityBindings = EmptyEquipmentAbilityBindings;
        _itemDefinitions = EmptyItemDefinitions;
        _skillDefinitionsById.Clear();
        _skillDefinitionsReadOnlyView = EmptySkillDefinitions;
        _barrierProfileDefinitionsSource = null;
        _barrierProfileDefinitionsSourceCount = -1;
        _cachedBarrierSkillCatalog = null;
        _cachedBarrierSkillCatalogRevision = long.MinValue;
        _barrierProfileDefinitionsById.Clear();
        _barrierProfileDefinitionsReadOnlyView = EmptyBarrierProfileDefinitions;
    }

    internal void DisposeRuntime()
    {
        ClearRuntimeBindings();
        ScreeningDecisionCache = null;
        ClearCatalogBindings();
    }

    internal void ClearAvailabilityViewCache()
    {
        _availabilityViewCache.Clear();
    }

    internal bool HasRuntimeBindings =>
        SanitizedView.IsValid
        || PreviewPort != null
        || ObservationClues.Count != 0
        || HasRawStateBindings()
        || unit_state != null
        || grid_service != null
        || active_score_profile != null
        || runtime_action_plan != null
        || ai_query_service != null
        || candidate_evaluator != null
        || move_cost_callback != null
        || move_edge_cost_callback != null
        || preview_command_callback != null
        || predetermined_roll_options_callback != null
        || skill_score_input_callback != null
        || action_score_input_callback != null
        || skill_cast_block_reason_callback != null
        || projected_skill_target_allowed_callback != null
        || equipment_spell_option_callback != null
        || equipment_spell_cast_callback != null
        || equipment_ranged_augment_options_callback != null
        || equipment_ranged_scatter_target_allowed_callback != null
        || _scoringEquipmentSpellCast != null
        || GroundFieldDecisionCache != null
        || _availabilityViewCache.Count != 0
        || _sorted_target_units_cache.Count != 0;

    internal bool HasCatalogBindings =>
        skill_catalog != null
        || _cachedSkillCatalog != null
        || _skillDefinitionsSource != null
        || _skillDefinitionsById.Count != 0
        || _equipmentAbilityBindings.Count != 0
        || _itemDefinitions.Count != 0
        || _barrierProfileDefinitionsSource != null
        || _barrierProfileDefinitionsById.Count != 0;

    internal int SkillDefinitionRebuildCount => _skillDefinitionRebuildCount;

    internal int BarrierProfileRebuildCount => _barrierProfileRebuildCount;

    internal int AvailabilityViewBuildCount => _availabilityViewCache.BuildCount;

    internal int CachedAvailabilityViewCount => _availabilityViewCache.Count;

    private void ClearDecisionState()
    {
        _action_trace_nonce = 0;
        _action_metadata_stack.Clear();
        _action_trace_entries.Clear();
        _mutation_guard_violation_entries.Clear();
        _skill_affordance_records_by_skill_id.Clear();
        _skill_affordance_records_by_skill_entry_id.Clear();
        _sorted_target_units_cache.Clear();
        _availabilityViewCache.Clear();
        GroundFieldDecisionCache?.Clear();
        GroundFieldDecisionCache = null;
        ScreeningDecisionCache?.Clear();
    }

    internal bool TryGetSortedTargetUnits(
        StringName targetFilter,
        StringName selector,
        out List<BattleUnitState> units
    )
    {
        var key = new TargetSortCacheKey(
            ProgressionDataUtils.to_string_name(targetFilter),
            ProgressionDataUtils.to_string_name(selector)
        );
        if (_sorted_target_units_cache.TryGetValue(key, out List<BattleUnitState> cached))
        {
            units = new List<BattleUnitState>(cached);
            return true;
        }
        units = null;
        return false;
    }

    internal void CacheSortedTargetUnits(
        StringName targetFilter,
        StringName selector,
        List<BattleUnitState> units
    )
    {
        if (units == null)
        {
            return;
        }
        var key = new TargetSortCacheKey(
            ProgressionDataUtils.to_string_name(targetFilter),
            ProgressionDataUtils.to_string_name(selector)
        );
        _sorted_target_units_cache[key] = new List<BattleUnitState>(units);
    }

    internal BattleAiDecision EvaluateCandidateRequest(BattleAiCandidateRequest request)
    {
        using BattleAiTraceSpan trace = new("candidate:context.evaluate_request");
        return EvaluateCandidateRequestImpl(request);
    }

    private BattleAiDecision EvaluateCandidateRequestImpl(BattleAiCandidateRequest request)
    {
        if (request == null)
        {
            BattleAiPayloadGuard.FailLoud(
                "evaluate_candidate_request requires BattleAiCandidateRequest.",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["source"] = "BattleAiContext",
                }
            );
            return null;
        }
        if (candidate_evaluator == null)
        {
            BattleAiPayloadGuard.FailLoud(
                "evaluate_candidate_request requires candidate_evaluator.",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["source"] = "BattleAiContext",
                }
            );
            return null;
        }
        if (ai_query_service == null)
        {
            BattleAiPayloadGuard.FailLoud(
                "evaluate_candidate_request requires ai_query_service.",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["source"] = "BattleAiContext",
                }
            );
            return null;
        }
        return candidate_evaluator.Evaluate(request, ai_query_service);
    }

    internal int GetMoveCost(BattleUnitState target_unit_state, Vector2I target_coord)
    {
        if (move_cost_callback != null)
        {
            return move_cost_callback.Invoke(target_unit_state, target_coord);
        }
        if (TryGetMoveCostFromRawState(target_unit_state, target_coord, out int moveCost))
        {
            return moveCost;
        }
        return 1;
    }

    internal int GetMoveCost(
        BattleUnitState targetUnitState,
        Vector2I fromCoord,
        Vector2I targetCoord
    )
    {
        if (move_edge_cost_callback != null)
            return move_edge_cost_callback.Invoke(targetUnitState, fromCoord, targetCoord);
        return GetMoveCost(targetUnitState, targetCoord);
    }

    internal BattlePreview PreviewCommand(BattleCommand command)
    {
        if (command == null || (PreviewPort == null && preview_command_callback == null))
        {
            return null;
        }
        SelectPreparedSpellOption(command);
        FreezeEquipmentInsightTarget(command);
        return preview_command_callback != null
            ? preview_command_callback.Invoke(command)
            : PreviewPort.PreviewCommand(command);
    }

    internal BattlePreview PreviewDetachedCommand(
        SanitizedBattleView detachedBranch,
        BattleCommand command
    )
    {
        if (command == null || !detachedBranch.IsValid)
        {
            return null;
        }
        if (PreviewPort != null)
        {
            return PreviewPort.PreviewDetachedCommand(detachedBranch, command);
        }
        return TryInvokeDetachedPreviewCallback(detachedBranch, command);
    }

    // Only the detached candidate command is changed. Canonical preview remains the
    // authority on selected-entry level, target slots, resources and allowance legality.
    internal bool SelectPreparedSpellOption(BattleCommand command)
    {
        if (command?.IsSkill() != true || equipment_spell_cast_callback == null
            || equipment_spell_option_callback == null) return false;
        if (command.GetEquipmentPreparedSpellModifierId() != "") return true;
        var actor = new BattleAiSelectedSkillScoreContext(this, command.skill_entry_id).unit_state;
        var skill = GetSkillDefinitionTyped(command.skill_id);
        if (skill?.CombatProfile == null || equipment_spell_option_callback.Invoke(actor, skill,
            skill.CombatProfile.EffectDefinitions)?.Prepared.Available != true) return false;
        var cast = equipment_spell_cast_callback.Invoke(actor, command);
        if (cast == null) return false;
        var option = QueryPreparedSpellOption(actor, cast, cast.NormalMpCost(cast.PreparedBaseMpCost));
        if (!option.Available) return false;
        command.SetEquipmentPreparedSpellModifierId(option.ModifierId);
        return true;
    }

    private void FreezeEquipmentInsightTarget(BattleCommand command)
    {
        if (command?.IsSkill() != true || command.GetEquipmentInsightTargetId() != "")
        {
            return;
        }
        BattleUnitState commandActor = new BattleAiSelectedSkillScoreContext(this, command.skill_entry_id).unit_state;
        BattleEquipmentSpellCast cast = equipment_spell_cast_callback?.Invoke(commandActor, command);
        if (cast != null && cast.InsightTargetId != "")
        {
            command.SetEquipmentInsightTargetId(cast.InsightTargetId);
        }
    }

    internal IReadOnlyList<BattlePredeterminedRollOption> QueryPredeterminedRollOptions()
    {
        IReadOnlyList<BattlePredeterminedRollOption> source =
            predetermined_roll_options_callback?.Invoke()
            ?? System.Array.Empty<BattlePredeterminedRollOption>();
        if (source.Count == 0)
            return System.Array.Empty<BattlePredeterminedRollOption>();

        var detached = new List<BattlePredeterminedRollOption>(source.Count);
        foreach (BattlePredeterminedRollOption option in source)
        {
            if (option != null)
                detached.Add(option with { });
        }
        return detached.AsReadOnly();
    }

    internal BattleEquipmentSpellOptionSnapshot QueryEquipmentSpellOption(
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    ) => equipment_spell_option_callback?.Invoke(unit_state, skill, effects)
        ?? BattleEquipmentSpellOptionSnapshot.None;

    internal IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
        QueryEquipmentRangedAugmentOptions(
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects,
            BattleUnitState anchor
        ) => equipment_ranged_augment_options_callback?.Invoke(
            unit_state,
            skill,
            effects,
            anchor
        ) ?? System.Array.Empty<BattleEquipmentRangedAugmentOptionSnapshot>();

    internal bool CanSelectEquipmentRangedScatterAdditionalTarget(
        BattleUnitState anchor,
        BattleUnitState candidate,
        IReadOnlyCollection<StringName> selectedIds,
        int radius
    ) => equipment_ranged_scatter_target_allowed_callback?.Invoke(
        unit_state,
        anchor,
        candidate,
        selectedIds,
        radius
    ) == true;

    internal BattleAiScoreInput BuildSkillScoreInputTyped(
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattlePreview preview,
        IEnumerable<CombatEffectDefinition> effectDefinitions = null,
        IReadOnlyDictionary<string, object> metadata = null,
        BattleAiSkillCandidateScoreFacts? candidateScoreFacts = null
    )
    {
        if (skill_score_input_callback == null || skillDefinition == null || command == null)
        {
            return null;
        }
        FreezeEquipmentInsightTarget(command);
        IReadOnlyList<CombatEffectDefinition> copiedEffects =
            CopyCombatEffectDefinitionList(effectDefinitions);
        BattleEquipmentSpellCast previousCast = _scoringEquipmentSpellCast;
        _scoringEquipmentSpellCast = equipment_spell_cast_callback?.Invoke(
            new BattleAiSelectedSkillScoreContext(this, command.skill_entry_id).unit_state,
            command
        );
        try
        {
            return skill_score_input_callback.Invoke(
                this,
                skillDefinition,
                command,
                preview,
                copiedEffects,
                metadata,
                candidateScoreFacts
            );
        }
        finally
        {
            _scoringEquipmentSpellCast = previousCast;
        }
    }

    internal BattleAiScoreInput BuildActionScoreInputTyped(
        StringName actionKind,
        string actionLabel,
        StringName scoreBucketId,
        BattleCommand command,
        BattlePreview preview,
        IReadOnlyDictionary<string, object> metadata = null
    )
    {
        if (action_score_input_callback == null || command == null)
        {
            return null;
        }
        return action_score_input_callback.Invoke(
            this,
            actionKind,
            actionLabel,
            scoreBucketId,
            command,
            preview,
            metadata
        );
    }

    internal IReadOnlyList<EnemyAiActionDefinition> GetRuntimeActionsTyped(StringName state_id)
    {
        if (IsEmpty(state_id) || runtime_action_plan == null)
        {
            return System.Array.Empty<EnemyAiActionDefinition>();
        }
        return runtime_action_plan.GetActions(state_id);
    }

    internal IReadOnlyList<BattleAiRuntimeActionEntry> GetRuntimeActionEntriesTyped(
        StringName state_id
    )
    {
        if (IsEmpty(state_id) || runtime_action_plan == null)
        {
            return System.Array.Empty<BattleAiRuntimeActionEntry>();
        }
        return runtime_action_plan.GetActionEntries(state_id);
    }

    internal bool HasRuntimeActionState(StringName state_id)
    {
        return !IsEmpty(state_id)
            && runtime_action_plan != null
            && runtime_action_plan.HasState(state_id);
    }

    internal bool IsRuntimeActionPlanStale(EnemyAiBrainDefinition brain)
    {
        if (runtime_action_plan == null)
        {
            return false;
        }
        if (runtime_action_plan.CanUseSourceRevision(unit_state, brain))
        {
            return false;
        }
        SanitizedBattleView view = ResolveEffectiveSanitizedView();
        return runtime_action_plan.IsStaleFor(
            unit_state,
            brain,
            skill_catalog,
            _skillDefinitionsById,
            _equipmentAbilityBindings,
            _itemDefinitions,
            view,
            view.IsValid ? view.WorldStep : -1,
            GetActorSkillAvailabilityView(BattleSkillAvailabilityConsumer.AiPlanning),
            availabilityMatchesUnitState: true
        );
    }

    internal BattleAiRuntimeActionPlan.RuntimeActionMetadata GetRuntimeActionMetadataTyped(
        EnemyAiActionDefinition action
    )
    {
        return runtime_action_plan != null
            ? runtime_action_plan.GetActionMetadata(action)
            : new BattleAiRuntimeActionPlan.RuntimeActionMetadata();
    }

    private static List<CombatEffectDefinition> CopyCombatEffectDefinitionList(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        var result = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition != null)
                result.Add(effectDefinition);
        }
        return result;
    }

    internal BattleAiSkillAffordanceRecord GetSkillAffordanceRecordTyped(StringName skill_id)
    {
        StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skill_id);
        if (IsEmpty(normalizedSkillId))
        {
            return null;
        }
        if (runtime_action_plan != null)
        {
            if (
                runtime_action_plan.TryGetSkillAffordanceRecordTyped(
                    normalizedSkillId,
                    out BattleAiSkillAffordanceRecord typedPlanRecord
                )
            )
            {
                _skill_affordance_records_by_skill_id[normalizedSkillId] = typedPlanRecord;
                return typedPlanRecord;
            }
        }
        if (
            _skill_affordance_records_by_skill_id.TryGetValue(
                normalizedSkillId,
                out BattleAiSkillAffordanceRecord cachedRecord
            )
        )
        {
            return cachedRecord;
        }

        if (!TryGetSkillDefinitionTyped(normalizedSkillId, out SkillDefinition skillDefinition))
        {
            return null;
        }
        BattleAvailableSkillEntry availabilityEntry = ResolveAvailableSkillEntry(normalizedSkillId);
        if (availabilityEntry == null)
        {
            return null;
        }
        StringName skillEntryId = availabilityEntry.EntryRef.SkillEntryId;
        if (
            !IsEmpty(skillEntryId)
            && _skill_affordance_records_by_skill_entry_id.TryGetValue(
                skillEntryId,
                out BattleAiSkillAffordanceRecord cachedEntryRecord
            )
        )
        {
            _skill_affordance_records_by_skill_id[normalizedSkillId] = cachedEntryRecord;
            return cachedEntryRecord;
        }

        int skillLevel = availabilityEntry.SkillLevel;
        BattleAiSkillAffordanceRecord record = _skill_affordance_classifier.ClassifySkill(
            availabilityEntry.SkillDefinition ?? skillDefinition,
            skillLevel,
            skill_catalog,
            unit_state,
            _equipmentAbilityBindings
        );
        if (record.skill_id == "")
        {
            record.skill_id = normalizedSkillId;
        }
        _skill_affordance_records_by_skill_id[normalizedSkillId] = record;
        if (!IsEmpty(skillEntryId))
        {
            _skill_affordance_records_by_skill_entry_id[skillEntryId] = record;
        }
        return record;
    }

    internal bool HasSkillAffordanceValues(IEnumerable<StringName> affordances)
    {
        if (unit_state == null || affordances == null)
        {
            return false;
        }

        HashSet<StringName> desiredLookup = DecodeStringNameSet(affordances);
        if (desiredLookup.Count == 0)
        {
            return false;
        }

        foreach (BattleAvailableSkillEntry entry in ResolveAvailableSkillEntries(null))
        {
            StringName skillId = ProgressionDataUtils.to_string_name(entry.EntryRef.SkillId);
            if (IsEmpty(skillId))
            {
                continue;
            }
            foreach (StringName skillAffordance in GetSkillAffordanceValues(skillId))
            {
                if (!IsEmpty(skillAffordance) && desiredLookup.Contains(skillAffordance))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private IReadOnlyList<StringName> GetSkillAffordanceValues(StringName skillId)
    {
        StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
        if (IsEmpty(normalizedSkillId))
        {
            return System.Array.Empty<StringName>();
        }
        if (
            runtime_action_plan != null
            && runtime_action_plan.TryGetSkillAffordances(
                normalizedSkillId,
                out IReadOnlyList<StringName> planAffordances
            )
        )
        {
            return planAffordances;
        }
        if (
            _skill_affordance_records_by_skill_id.TryGetValue(
                normalizedSkillId,
                out BattleAiSkillAffordanceRecord cachedRecord
            )
        )
        {
            return cachedRecord.affordances;
        }
        BattleAiSkillAffordanceRecord resolvedRecord = GetSkillAffordanceRecordTyped(
            normalizedSkillId
        );
        return resolvedRecord != null
            ? resolvedRecord.affordances
            : (IReadOnlyList<StringName>)System.Array.Empty<StringName>();
    }

    internal BattleSkillAvailabilityView GetActorSkillAvailabilityView(
        BattleSkillAvailabilityConsumer consumer = BattleSkillAvailabilityConsumer.AiPlanning,
        bool includeKnownSkills = true,
        bool includeEquipmentSkills = true,
        bool includeScopedAutoCast = false,
        bool includeTemporarySkills = true
    ) =>
        GetSkillAvailabilityView(
            BuildActorSkillAvailabilityQuery(
                consumer,
                includeKnownSkills,
                includeEquipmentSkills,
                includeScopedAutoCast,
                includeTemporarySkills
            )
        );

    internal BattleSkillAvailabilityView GetSkillAvailabilityView(
        BattleSkillAvailabilityQuery query
    )
    {
        if (query == null)
        {
            return new BattleSkillAvailabilityView(Array.Empty<BattleAvailableSkillEntry>());
        }
        var key = new BattleAiSkillAvailabilityCacheKey(query);
        if (_availabilityViewCache.TryGet(key, out BattleSkillAvailabilityView cached))
        {
            return cached;
        }
        if (
            ai_query_service != null
            && ai_query_service.MatchesAvailabilityCatalog(
                skill_catalog,
                _skillDefinitionsSource,
                _equipmentAbilityBindings,
                _itemDefinitions
            )
            && ai_query_service.TryGetCachedSkillAvailabilityView(
                key,
                out BattleSkillAvailabilityView queryCached
            )
        )
        {
            _availabilityViewCache.Set(key, queryCached);
            return queryCached;
        }
        return _availabilityViewCache.GetOrBuild(
            key,
            query,
            skill_catalog,
            _skillDefinitionsById,
            _equipmentAbilityBindings,
            _itemDefinitions
        );
    }

    private List<BattleAvailableSkillEntry> ResolveAvailableSkillEntries(
        IEnumerable<StringName> preferredSkillIds
    )
    {
        var results = new List<BattleAvailableSkillEntry>();
        if (unit_state == null)
        {
            return results;
        }

        BattleSkillAvailabilityView availabilityView = GetActorSkillAvailabilityView(
            BattleSkillAvailabilityConsumer.AiPlanning
        );

        List<StringName> preferred = new();
        foreach (StringName value in preferredSkillIds ?? System.Array.Empty<StringName>())
        {
            StringName normalized = ProgressionDataUtils.to_string_name(value);
            if (!IsEmpty(normalized))
            {
                preferred.Add(normalized);
            }
        }
        if (preferred.Count == 0)
        {
            foreach (BattleAvailableSkillEntry entry in availabilityView.SkillEntries)
            {
                if (entry?.IsSelectable == true)
                    results.Add(entry);
            }
            return results;
        }

        var seen = new HashSet<StringName>();
        foreach (StringName skillId in preferred)
        {
            if (!seen.Add(skillId))
            {
                continue;
            }
            foreach (BattleAvailableSkillEntry entry in availabilityView.SkillEntries)
            {
                if (entry?.IsSelectable == true && entry.EntryRef.SkillId == skillId)
                {
                    results.Add(entry);
                }
            }
        }
        return results;
    }

    private BattleAvailableSkillEntry ResolveAvailableSkillEntry(StringName skillId)
    {
        List<BattleAvailableSkillEntry> entries = ResolveAvailableSkillEntries(
            new[] { skillId }
        );
        return entries.Count > 0 ? entries[0] : null;
    }

    internal IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndexTyped() =>
        BuildReadOnlySkillDefinitionView();

    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindingIndexTyped() => _equipmentAbilityBindings;

    internal IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitionIndexTyped() =>
        _itemDefinitions;

    private IReadOnlyDictionary<StringName, SkillDefinition>
        BuildReadOnlySkillDefinitionView() => _skillDefinitionsReadOnlyView;

    internal void SetSkillDefinitions(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        _skillDefinitionsSource = null;
        _skillDefinitionsSourceCount = -1;
        _cachedSkillCatalog = null;
        _cachedSkillCatalogRevision = long.MinValue;
        _availabilityViewCache.Clear();
        RebuildSkillDefinitions(skillDefinitions);
    }

    internal void SetBarrierProfileDefinitions(
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions
    )
    {
        _barrierProfileDefinitionsSource = null;
        _barrierProfileDefinitionsSourceCount = -1;
        _cachedBarrierSkillCatalog = null;
        _cachedBarrierSkillCatalogRevision = long.MinValue;
        RebuildBarrierProfileDefinitions(barrierProfileDefinitions);
    }

    internal IReadOnlyDictionary<StringName, BarrierProfileDefinition>
        GetBarrierProfileDefinitionIndexTyped() =>
        BuildReadOnlyBarrierProfileDefinitionView();

    private IReadOnlyDictionary<StringName, BarrierProfileDefinition>
        BuildReadOnlyBarrierProfileDefinitionView() => _barrierProfileDefinitionsReadOnlyView;

    private void SetSkillDefinitionsCached(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        ISkillCatalog skillCatalog
    )
    {
        IReadOnlyDictionary<StringName, SkillDefinition> resolved =
            skillDefinitions ?? EmptySkillDefinitions;
        long catalogRevision = skillCatalog?.GetRevision() ?? long.MinValue;
        int incomingCount = resolved.Count;
        if (
            ReferenceEquals(_skillDefinitionsSource, resolved)
            && _skillDefinitionsSourceCount == incomingCount
            && ReferenceEquals(_cachedSkillCatalog, skillCatalog)
            && _cachedSkillCatalogRevision == catalogRevision
        )
        {
            return;
        }
        RebuildSkillDefinitions(resolved);
        _skillDefinitionsSource = resolved;
        _skillDefinitionsSourceCount = incomingCount;
        _cachedSkillCatalog = skillCatalog;
        _cachedSkillCatalogRevision = catalogRevision;
    }

    private void SetBarrierProfileDefinitionsCached(
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions,
        ISkillCatalog skillCatalog
    )
    {
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> resolved =
            barrierProfileDefinitions ?? EmptyBarrierProfileDefinitions;
        long catalogRevision = skillCatalog?.GetRevision() ?? long.MinValue;
        int incomingCount = resolved.Count;
        if (
            ReferenceEquals(_barrierProfileDefinitionsSource, resolved)
            && _barrierProfileDefinitionsSourceCount == incomingCount
            && ReferenceEquals(_cachedBarrierSkillCatalog, skillCatalog)
            && _cachedBarrierSkillCatalogRevision == catalogRevision
        )
        {
            return;
        }
        RebuildBarrierProfileDefinitions(resolved);
        _barrierProfileDefinitionsSource = resolved;
        _barrierProfileDefinitionsSourceCount = incomingCount;
        _cachedBarrierSkillCatalog = skillCatalog;
        _cachedBarrierSkillCatalogRevision = catalogRevision;
    }

    internal SkillDefinition GetSkillDefinitionTyped(StringName skillId)
    {
        return TryGetSkillDefinitionTyped(skillId, out SkillDefinition skillDefinition)
            ? skillDefinition
            : null;
    }

    internal bool TryGetSkillDefinitionTyped(
        StringName skillId,
        out SkillDefinition skillDefinition
    )
    {
        skillDefinition = null;
        StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
        if (IsEmpty(normalizedSkillId))
        {
            return false;
        }
        return _skillDefinitionsById.TryGetValue(normalizedSkillId, out skillDefinition)
            && skillDefinition != null;
    }

    private void RebuildSkillDefinitions(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        _skillDefinitionRebuildCount++;
        _skillDefinitionsById = new Dictionary<StringName, SkillDefinition>(
            skillDefinitions?.Count ?? 0
        );
        if (skillDefinitions != null)
        {
            foreach ((StringName skillId, SkillDefinition skillDefinition) in skillDefinitions)
            {
                StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
                if (!IsEmpty(normalizedSkillId) && skillDefinition != null)
                {
                    _skillDefinitionsById[normalizedSkillId] = skillDefinition;
                }
            }
        }
        _skillDefinitionsReadOnlyView = _skillDefinitionsById.Count == 0
            ? EmptySkillDefinitions
            : new ReadOnlyDictionary<StringName, SkillDefinition>(_skillDefinitionsById);
    }

    private void RebuildBarrierProfileDefinitions(
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfileDefinitions
    )
    {
        _barrierProfileRebuildCount++;
        _barrierProfileDefinitionsById = barrierProfileDefinitions == null
            ? new Dictionary<StringName, BarrierProfileDefinition>()
            : new Dictionary<StringName, BarrierProfileDefinition>(barrierProfileDefinitions);
        _barrierProfileDefinitionsReadOnlyView = _barrierProfileDefinitionsById.Count == 0
            ? EmptyBarrierProfileDefinitions
            : new ReadOnlyDictionary<StringName, BarrierProfileDefinition>(
                _barrierProfileDefinitionsById
            );
    }

    private static HashSet<StringName> DecodeStringNameSet(IEnumerable<StringName> values)
    {
        var result = new HashSet<StringName>();
        if (values == null)
        {
            return result;
        }
        foreach (StringName value in values)
        {
            StringName normalizedValue = ProgressionDataUtils.to_string_name(value);
            if (!IsEmpty(normalizedValue))
            {
                result.Add(normalizedValue);
            }
        }
        return result;
    }

    internal void PushActionMetadata(BattleAiRuntimeActionPlan.RuntimeActionMetadata metadata)
    {
        _action_metadata_stack.Add(RuntimeActionMetadata.FromPlanMetadata(metadata));
    }

    internal void PopActionMetadata()
    {
        if (_action_metadata_stack.Count == 0)
        {
            return;
        }
        _action_metadata_stack.RemoveAt(_action_metadata_stack.Count - 1);
    }

    internal Dictionary<string, object> MergeCurrentActionMetadataTyped(
        IReadOnlyDictionary<string, object> metadata = null
    )
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (metadata != null)
        {
            foreach (KeyValuePair<string, object> entry in metadata)
            {
                if (!string.IsNullOrEmpty(entry.Key))
                    result[entry.Key] = entry.Value;
            }
        }

        RuntimeActionMetadata merged =
            _action_metadata_stack.Count > 0
                ? _action_metadata_stack[^1].Clone()
                : new RuntimeActionMetadata();
        RuntimeActionMetadata incoming = RuntimeActionMetadata.FromTraceDictionary(metadata);
        merged.MergeFrom(incoming);
        Dictionary<string, object> runtimeMetadata = merged.ToTraceDictionary(
            includeRuntimeExport: true
        );
        foreach (KeyValuePair<string, object> entry in runtimeMetadata)
        {
            result[entry.Key] = entry.Value;
        }
        return result;
    }

    internal BattleUnitState ResolveForcedTargetUnit(StringName target_filter)
    {
        SanitizedBattleView view = ResolveEffectiveSanitizedView();
        if (!view.IsValid || unit_state == null)
        {
            return null;
        }
        if (BattleTypedNames.ToTargetFilter(target_filter) != BattleTargetFilter.Enemy)
        {
            return null;
        }

        BattleStatusEffectState tauntEntry = unit_state.GetStatusEffect(StatusTaunted);
        if (
            tauntEntry == null
            || !BattleCognitionRules.MeetsMinimum(
                unit_state,
                BattleCognitionKind.Sapient
            )
        )
        {
            return null;
        }
        StringName sourceId = ProgressionDataUtils.to_string_name(tauntEntry.source_unit_id);
        if (IsEmpty(sourceId))
        {
            return null;
        }
        if (!BattleAiSanitizedBridge.TryGetUnit(view, sourceId, out BattleUnitState sourceUnit))
        {
            return null;
        }
        if (sourceUnit == null || !sourceUnit.IsAlive())
        {
            return null;
        }
        if (sourceUnit.faction_id == unit_state.faction_id)
        {
            return null;
        }
        if (!BattleAiSanitizedEntryBridge.CanTargetUnit(view, grid_service, unit_state, sourceUnit)) return null;
        return sourceUnit;
    }

    internal StringName NextActionTraceId(StringName action_id)
    {
        _action_trace_nonce += 1;
        StringName normalizedActionId = !IsEmpty(action_id) ? action_id : AnonymousAction;
        return new StringName($"{normalizedActionId}_{_action_trace_nonce}");
    }

    internal void RecordActionTrace(AiActionTrace actionTrace)
    {
        if (!trace_enabled || actionTrace == null || actionTrace.IsEmpty())
        {
            return;
        }
        _action_trace_entries.Add(actionTrace);
    }

    internal void MarkActionTraceChosen(
        StringName action_trace_id,
        BattleAiDecision decision = null
    )
    {
        if (IsEmpty(action_trace_id))
        {
            return;
        }

        foreach (AiActionTrace actionTrace in _action_trace_entries)
        {
            if (actionTrace.TraceId != action_trace_id)
            {
                continue;
            }

            actionTrace.MarkChosen(decision);
            return;
        }
    }

    internal void RecordScoredActionPolicy(BattleAiDecision decision, string opportunity, StringName rejection)
    {
        if (!trace_enabled || decision?.command == null)
            return;
        AiActionTrace trace = _action_trace_entries.Find(entry => entry.TraceId == decision.action_trace_id);
        if (trace == null)
        {
            decision.action_trace_id = NextActionTraceId(decision.action_id);
            trace = new AiActionTrace(decision.action_trace_id,
                decision.action_id.ToString(), decision.score_bucket_id.ToString());
            trace.ApplyBestDecision(decision);
            RecordActionTrace(trace);
        }
        if (opportunity != null)
            trace.Metadata["combat_opportunity"] = opportunity;
        if (!IsEmpty(rejection))
        {
            trace.GateRejected = true;
            trace.GateRejectionReason = rejection.ToString();
        }
    }

    internal BattleAiTurnTraceProjection BuildTurnTraceTyped(BattleAiDecision decision)
    {
        string resolvedBrainId = unit_state != null ? unit_state.ai_brain_id.ToString() : "";
        string resolvedStateId = unit_state != null ? unit_state.ai_state_id.ToString() : "";
        if (decision != null)
        {
            resolvedBrainId = decision.brain_id.ToString();
            resolvedStateId = decision.state_id.ToString();
        }

        int turnStartedTu = -1;
        if (unit_state != null && unit_state.ai_blackboard != null)
        {
            turnStartedTu = unit_state.ai_blackboard.GetInt("turn_started_tu", 0);
        }

        BattleAiScoreInput scoreInput = ResolveDecisionScoreInput(decision);
        SanitizedBattleView traceView = ResolveEffectiveSanitizedView();
        return new BattleAiTurnTraceProjection
        {
            BattleId = traceView.IsValid ? traceView.BattleId.ToString() : "",
            TurnStartedTu = turnStartedTu,
            UnitId = unit_state != null ? unit_state.unit_id.ToString() : "",
            UnitName = unit_state != null ? unit_state.display_name : "",
            FactionId = unit_state != null ? unit_state.faction_id.ToString() : "",
            BrainId = resolvedBrainId,
            StateId = resolvedStateId,
            ActionId = decision != null ? decision.action_id.ToString() : "",
            ReasonText = decision != null ? decision.reason_text : "",
            Command = decision != null ? AiCommandSummary.FromCommand(decision.command) : new AiCommandSummary(),
            Transition = BuildTransitionProjection(decision?.Transition),
            ScoreInput = scoreInput,
            ActionTraces = BuildActionTracePayloads(),
        };
    }

    private static BattleAiTraceTransitionProjection BuildTransitionProjection(
        BattleAiStateResolver.TransitionResult result
    )
    {
        if (result == null)
        {
            return new BattleAiTraceTransitionProjection();
        }

        var matchedConditions = new List<BattleAiTraceTransitionConditionProjection>();
        foreach (BattleAiStateResolver.TransitionConditionTrace condition in result.MatchedConditions)
        {
            if (condition != null)
            {
                matchedConditions.Add(BuildTransitionConditionProjection(condition));
            }
        }

        return new BattleAiTraceTransitionProjection
        {
            PreviousStateId = result.PreviousStateId.ToString(),
            StateId = result.StateId.ToString(),
            RuleId = result.RuleId.ToString(),
            Reason = result.Reason,
            MatchedConditions = matchedConditions,
        };
    }

    private static BattleAiTraceTransitionConditionProjection BuildTransitionConditionProjection(
        BattleAiStateResolver.TransitionConditionTrace condition
    )
    {
        if (condition == null)
        {
            return new BattleAiTraceTransitionConditionProjection();
        }
        return new BattleAiTraceTransitionConditionProjection
        {
            Predicate = condition.Predicate.ToString(),
            BasisPoints = condition.BasisPoints,
            MaxDistance = condition.MaxDistance,
            StateIds = BuildStringList(condition.StateIds),
            Affordances = BuildStringList(condition.Affordances),
        };
    }

    private static List<string> BuildStringList(
        IReadOnlyList<StringName> values
    )
    {
        var result = new List<string>();
        if (values == null)
        {
            return result;
        }
        foreach (StringName value in values)
        {
            result.Add(value.ToString());
        }
        return result;
    }

    internal IReadOnlyList<AiActionTrace> GetActionTracesTyped()
    {
        return new List<AiActionTrace>(_action_trace_entries);
    }

    internal IReadOnlyList<string> GetMutationGuardViolationsTyped()
    {
        return new List<string>(_mutation_guard_violation_entries);
    }

    private List<AiActionTrace> BuildActionTracePayloads()
    {
        return new List<AiActionTrace>(_action_trace_entries);
    }

    internal void ClearMutationGuardViolations()
    {
        _mutation_guard_violation_entries.Clear();
    }

    internal void SetMutationGuardViolations(IEnumerable<string> violations)
    {
        _mutation_guard_violation_entries.Clear();
        foreach (string violation in violations ?? Array.Empty<string>())
        {
            if (!string.IsNullOrEmpty(violation))
            {
                _mutation_guard_violation_entries.Add(violation);
            }
        }
    }

    private static bool _is_runtime_fixed_metadata_key(string key)
    {
        return RuntimeFixedMetadataKeys.Contains(key ?? "");
    }

    private static BattleAiScoreInput ResolveDecisionScoreInput(BattleAiDecision decision)
    {
        if (decision == null)
        {
            return null;
        }
        return decision.score_input ?? decision.skill_score_input;
    }

    private static bool IsEmpty(StringName value)
    {
        return value == null || string.IsNullOrEmpty(value.ToString());
    }
}
