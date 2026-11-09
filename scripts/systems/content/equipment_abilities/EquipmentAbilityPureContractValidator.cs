#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

/// <summary>
/// Catalog-free publish contract for equipment-ability packs: closed vocabulary, then
/// action lanes per container, reaction and action gates, condition domains and fact
/// types, subjects, use-sites and parameters, as declared by
/// <see cref="EquipmentAbilitySupportContract"/>. JSON import, the offline CLI and direct
/// ImportModel rebuilds call this same entry; only the base pointer differs
/// (<c>/entries/N</c> or <c>/packs/N</c>). External catalog membership stays with the
/// registry's binding validator.
/// </summary>
internal static class EquipmentAbilityPureContractValidator
{
    internal const string ActionLaneUnsupported = "equipment_ability.contract.action.lane_unsupported";
    internal const string ActionGateUnsupported = "equipment_ability.contract.action.gate_unsupported";
    internal const string ActionOutcomeUnsupported = "equipment_ability.contract.action.outcome_unsupported";
    internal const string ReactionTriggerTimingUnsupported = "equipment_ability.contract.reaction.trigger_timing_unsupported";
    internal const string ReactionOnceScopeUnsupported = "equipment_ability.contract.reaction.once_scope_unsupported";
    internal const string ReactionCooldownUnsupported = "equipment_ability.contract.reaction.cooldown_unsupported";
    internal const string ReactionProjectedCategoriesUnsupported = "equipment_ability.contract.reaction.projected_effect_categories_unsupported";
    internal const string RollGateInvalid = "equipment_ability.contract.roll_gate.invalid";
    internal const string OutcomeTableInvalid = "equipment_ability.contract.outcome_table.invalid";
    internal const string WorldEffectUnsupported = "equipment_ability.contract.world_effect.unsupported";
    internal const string FatalSuccessConditionGroupUnsupported = "equipment_ability.contract.fatal_success.condition_group_unsupported";
    internal const string FatalSuccessRollGateUnsupported = "equipment_ability.contract.fatal_success.roll_gate_unsupported";
    internal const string OverlayConditionLeafUnsupported = "equipment_ability.contract.overlay.condition_leaf_unsupported";
    internal const string ConditionSubjectUnsupported = "equipment_ability.contract.condition.subject_unsupported";
    internal const string ConditionCompareUnsupported = "equipment_ability.contract.condition.compare_unsupported";
    internal const string ConditionParameterInvalid = "equipment_ability.contract.condition.parameter_invalid";
    internal const string ConditionParameterUnsupported = "equipment_ability.contract.condition.parameter_unsupported";
    internal const string FactDomainUnsupported = "equipment_ability.contract.fact.domain_unsupported";
    internal const string FactSubjectUnsupported = "equipment_ability.contract.fact.subject_unsupported";
    internal const string FactValueTypeMismatch = "equipment_ability.contract.fact.value_type_mismatch";
    internal const string FactParameterInvalid = "equipment_ability.contract.fact.parameter_invalid";
    internal const string FactParameterUnsupported = "equipment_ability.contract.fact.parameter_unsupported";
    internal const string FactUseSiteUnsupported = "equipment_ability.contract.fact.use_site_unsupported";
    internal const string FactEventUnavailable = "equipment_ability.contract.fact.event_unavailable";

    private const int MaxGateDice = 64;

    internal static void Validate(
        EquipmentAbilityContentPackImportModel pack,
        string sourceLabel,
        string basePointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(diagnostics);
        EquipmentAbilityImportVocabularyValidator.Validate(
            sourceLabel ?? "",
            basePointer ?? "",
            pack,
            diagnostics
        );
        new Walker(sourceLabel ?? "", diagnostics).Pack(pack, basePointer ?? "");
    }

    private sealed class Walker
    {
        private readonly string _sourceLabel;
        private readonly List<ContentJsonDiagnostic> _diagnostics;
        private readonly HashSet<object> _checkedDice = new(ReferenceEqualityComparer.Instance);

        internal Walker(string sourceLabel, List<ContentJsonDiagnostic> diagnostics)
        {
            _sourceLabel = sourceLabel;
            _diagnostics = diagnostics;
        }

        internal void Pack(EquipmentAbilityContentPackImportModel pack, string pointer)
        {
            for (int index = 0; index < pack.bindings.Count; index++)
            {
                if (pack.bindings[index] != null)
                    Binding(pack.bindings[index], $"{pointer}/bindings/{index}");
            }
        }

        private void Binding(EquipmentAbilityBindingImportModel binding, string pointer)
        {
            for (int index = 0; index < binding.reactions.Count; index++)
            {
                if (binding.reactions[index] != null)
                    Reaction(binding.reactions[index], $"{pointer}/reactions/{index}");
            }
            for (int index = 0; index < binding.fatal_intercepts.Count; index++)
            {
                if (binding.fatal_intercepts[index] != null)
                    FatalIntercept(binding.fatal_intercepts[index], $"{pointer}/fatal_intercepts/{index}");
            }
            for (int index = 0; index < binding.granted_actions.Count; index++)
            {
                EquipmentGrantedActionImportModel grant = binding.granted_actions[index];
                if (grant != null)
                {
                    Group(
                        grant.availability_conditions,
                        $"{pointer}/granted_actions/{index}/availability_conditions",
                        EquipmentAbilityConditionDomain.GrantedAvailability,
                        null
                    );
                }
            }
            for (int index = 0; index < binding.weapon_profile_overlays.Count; index++)
            {
                EquipmentWeaponProfileOverlayImportModel overlay = binding.weapon_profile_overlays[index];
                if (overlay != null)
                {
                    Group(
                        overlay.condition_group,
                        $"{pointer}/weapon_profile_overlays/{index}/condition_group",
                        EquipmentAbilityConditionDomain.WeaponProfileOverlay,
                        null
                    );
                }
            }
            if (binding.world_effects.Count > 0)
            {
                Add(
                    WorldEffectUnsupported,
                    "World effects have no runtime owner; the container must be empty.",
                    $"{pointer}/world_effects",
                    binding.world_effects.Count.ToString()
                );
            }
            UnreadDiceFacts(binding, pointer);
        }

        private void Reaction(EquipmentAbilityReactionImportModel reaction, string pointer)
        {
            IReadOnlyList<EquipmentAbilityLaneContract>? pairLanes = null;
            if (
                EquipmentAbilityClosedVocabulary.IsKnownTrigger(reaction.trigger)
                && EquipmentAbilityClosedVocabulary.IsKnownTiming(reaction.timing)
            )
            {
                pairLanes = EquipmentAbilitySupportContract.LanesFor(reaction.trigger, reaction.timing);
                if (pairLanes.Count == 0)
                {
                    Add(
                        ReactionTriggerTimingUnsupported,
                        $"Trigger {reaction.trigger} has no runtime lane for timing {reaction.timing}.",
                        $"{pointer}/timing",
                        reaction.timing
                    );
                    pairLanes = null;
                }
            }

            bool hasBonusDamage = HasActionKind(reaction.actions, "add_damage_dice");
            var reactionLanes = new List<EquipmentAbilityLaneContract>();
            var actionLanes = new List<IReadOnlyList<EquipmentAbilityLaneContract>?>(reaction.actions.Count);
            for (int index = 0; index < reaction.actions.Count; index++)
            {
                IReadOnlyList<EquipmentAbilityLaneContract>? lanes = ResolveActionLanes(
                    reaction.actions[index],
                    $"{pointer}/actions/{index}",
                    pairLanes,
                    outcomeEntry: false,
                    hasBonusDamage
                );
                actionLanes.Add(lanes);
                AppendLanes(reactionLanes, lanes);
            }

            var outcomeLanes = new List<(EquipmentAbilityActionImportModel Action, string Pointer, IReadOnlyList<EquipmentAbilityLaneContract>? Lanes)>();
            EquipmentOutcomeTableImportModel? table = reaction.outcome_table;
            bool lanesKnown = pairLanes != null;
            bool outcomeSupported = !lanesKnown || AnyLane(pairLanes!, lane => lane.OutcomeActions);
            if (table != null && !outcomeSupported)
            {
                Add(
                    ActionOutcomeUnsupported,
                    $"No runtime lane of {reaction.trigger}/{reaction.timing} draws an outcome table.",
                    $"{pointer}/outcome_table",
                    table.table_id
                );
            }
            // An unsupported table already fails as a whole; its entries are not resolved per lane.
            if (table != null && outcomeSupported)
            {
                for (int entryIndex = 0; entryIndex < table.entries.Count; entryIndex++)
                {
                    EquipmentOutcomeEntryImportModel entry = table.entries[entryIndex];
                    if (entry == null)
                        continue;
                    for (int index = 0; index < entry.actions.Count; index++)
                    {
                        string actionPointer = $"{pointer}/outcome_table/entries/{entryIndex}/actions/{index}";
                        IReadOnlyList<EquipmentAbilityLaneContract>? lanes = ResolveActionLanes(
                            entry.actions[index],
                            actionPointer,
                            pairLanes,
                            outcomeEntry: true,
                            hasBonusDamage
                        );
                        outcomeLanes.Add((entry.actions[index], actionPointer, lanes));
                        AppendLanes(reactionLanes, lanes);
                    }
                }
            }

            if (table != null)
                OutcomeTable(table, $"{pointer}/outcome_table");

            if (reaction.roll_gate != null)
            {
                if (lanesKnown && !AllLanes(reactionLanes, lane => lane.ReactionRollGate))
                {
                    Add(
                        ActionGateUnsupported,
                        $"Reaction roll_gate is not read by lane {FirstLane(reactionLanes, lane => !lane.ReactionRollGate)}.",
                        $"{pointer}/roll_gate",
                        ""
                    );
                }
                RollGate(reaction.roll_gate, $"{pointer}/roll_gate");
            }
            if (reaction.once_scope != "" && lanesKnown && !AllLanes(reactionLanes, lane => lane.OnceScope))
            {
                Add(
                    ReactionOnceScopeUnsupported,
                    $"once_scope is not consumed by lane {FirstLane(reactionLanes, lane => !lane.OnceScope)}.",
                    $"{pointer}/once_scope",
                    reaction.once_scope
                );
            }
            if (reaction.cooldown_tu > 0 && lanesKnown && !AllLanes(reactionLanes, lane => lane.Cooldown))
            {
                Add(
                    ReactionCooldownUnsupported,
                    $"cooldown_tu is not checked by lane {FirstLane(reactionLanes, lane => !lane.Cooldown)}.",
                    $"{pointer}/cooldown_tu",
                    reaction.cooldown_tu.ToString()
                );
            }
            if (
                reaction.projected_effect_categories.Count > 0
                && lanesKnown
                && (reaction.trigger != "on_hit" || reaction.timing != "after_hit")
            )
            {
                Add(
                    ReactionProjectedCategoriesUnsupported,
                    "projected_effect_categories is only read for on_hit/after_hit reactions.",
                    $"{pointer}/projected_effect_categories",
                    reaction.trigger
                );
            }

            Group(
                reaction.condition_group,
                $"{pointer}/condition_group",
                EquipmentAbilityConditionDomain.Reaction,
                lanesKnown ? reactionLanes : null
            );
            for (int index = 0; index < reaction.actions.Count; index++)
            {
                if (reaction.actions[index] != null)
                    ReactionAction(reaction.actions[index], $"{pointer}/actions/{index}", actionLanes[index]);
            }
            foreach ((EquipmentAbilityActionImportModel action, string actionPointer, IReadOnlyList<EquipmentAbilityLaneContract>? lanes) in outcomeLanes)
            {
                if (action != null)
                    ReactionAction(action, actionPointer, lanes);
            }
        }

        private IReadOnlyList<EquipmentAbilityLaneContract>? ResolveActionLanes(
            EquipmentAbilityActionImportModel action,
            string pointer,
            IReadOnlyList<EquipmentAbilityLaneContract>? pairLanes,
            bool outcomeEntry,
            bool reactionHasBonusDamage
        )
        {
            if (
                action == null
                || pairLanes == null
                || !EquipmentAbilityPayloadKindCatalog.Actions.ContainsKey(action.kind ?? "")
            )
            {
                return null;
            }
            var lanes = new List<EquipmentAbilityLaneContract>();
            foreach (EquipmentAbilityLaneContract lane in pairLanes)
            {
                if (!Contains(lane.ActionKinds, action.kind!))
                    continue;
                if (outcomeEntry && !lane.OutcomeActions)
                    continue;
                if (
                    lane.RequiresLinkedBonusDamageState
                    && (
                        outcomeEntry
                        || !reactionHasBonusDamage
                        || action.payload is not ModifyAbilityStateActionPayloadImportModel statePayload
                        || statePayload.operation != "set"
                    )
                )
                {
                    continue;
                }
                lanes.Add(lane);
            }
            if (lanes.Count == 0)
            {
                Add(
                    ActionLaneUnsupported,
                    outcomeEntry
                        ? $"Action kind {action.kind} has no runtime lane for outcome-table actions of this trigger/timing."
                        : $"Action kind {action.kind} has no runtime lane for this trigger/timing.",
                    $"{pointer}/kind",
                    action.kind ?? ""
                );
            }
            return lanes;
        }

        private void ReactionAction(
            EquipmentAbilityActionImportModel action,
            string pointer,
            IReadOnlyList<EquipmentAbilityLaneContract>? lanes
        )
        {
            bool lanesKnown = lanes != null && lanes.Count > 0;
            if (action.roll_gate != null)
            {
                if (lanesKnown && !AllLanes(lanes!, lane => lane.ActionRollGate))
                {
                    Add(
                        ActionGateUnsupported,
                        $"Action roll_gate is not read by lane {FirstLane(lanes!, lane => !lane.ActionRollGate)}.",
                        $"{pointer}/roll_gate",
                        ""
                    );
                }
                RollGate(action.roll_gate, $"{pointer}/roll_gate");
            }
            IReadOnlyList<EquipmentAbilityLaneContract>? factLanes = lanesKnown ? lanes : null;
            Group(
                action.condition_group,
                $"{pointer}/condition_group",
                EquipmentAbilityConditionDomain.Reaction,
                factLanes
            );
            switch (action.payload)
            {
                case HealFromFactActionPayloadImportModel heal when heal.amount_fact != null:
                    UseSiteFact(
                        heal.amount_fact,
                        $"{pointer}/payload/amount_fact",
                        EquipmentAbilityFactUseSite.HealAmount,
                        factLanes
                    );
                    break;
                case AddDamageDiceActionPayloadImportModel bonus when bonus.dice != null:
                    _checkedDice.Add(bonus.dice);
                    for (int index = 0; index < bonus.dice.terms.Count; index++)
                    {
                        DiceExpressionTermImportModel term = bonus.dice.terms[index];
                        if (term?.count_bonus_fact != null)
                        {
                            UseSiteFact(
                                term.count_bonus_fact,
                                $"{pointer}/payload/dice/terms/{index}/count_bonus_fact",
                                EquipmentAbilityFactUseSite.DiceCountBonus,
                                factLanes
                            );
                        }
                    }
                    break;
            }
        }

        private void FatalIntercept(EquipmentFatalInterceptImportModel intercept, string pointer)
        {
            for (int index = 0; index < intercept.success_actions.Count; index++)
            {
                EquipmentAbilityActionImportModel action = intercept.success_actions[index];
                if (action == null)
                    continue;
                string actionPointer = $"{pointer}/success_actions/{index}";
                if (
                    EquipmentAbilityPayloadKindCatalog.Actions.ContainsKey(action.kind ?? "")
                    && !Contains(EquipmentAbilitySupportContract.FatalSuccessActionKinds, action.kind!)
                )
                {
                    Add(
                        ActionLaneUnsupported,
                        "Fatal intercept success actions support apply_status or trigger_skill.",
                        $"{actionPointer}/kind",
                        action.kind ?? ""
                    );
                }
                if (action.condition_group != null)
                {
                    Add(
                        FatalSuccessConditionGroupUnsupported,
                        "Fatal intercept success actions never read a condition group; it must be null.",
                        $"{actionPointer}/condition_group",
                        ""
                    );
                }
                if (action.roll_gate != null)
                {
                    Add(
                        FatalSuccessRollGateUnsupported,
                        "Fatal intercept success actions never read a roll gate; it must be null.",
                        $"{actionPointer}/roll_gate",
                        ""
                    );
                }
            }
        }

        private void OutcomeTable(EquipmentOutcomeTableImportModel table, string pointer)
        {
            if (table.roll == null)
                Add(OutcomeTableInvalid, "Outcome table requires a roll.", $"{pointer}/roll", "");
            else
                GateDice(table.roll, $"{pointer}/roll", OutcomeTableInvalid);
            if (table.entries.Count == 0)
                Add(OutcomeTableInvalid, "Outcome table requires at least one entry.", $"{pointer}/entries", "0");
            for (int index = 0; index < table.entries.Count; index++)
            {
                EquipmentOutcomeEntryImportModel entry = table.entries[index];
                if (entry != null && entry.min_roll > entry.max_roll)
                {
                    Add(
                        OutcomeTableInvalid,
                        "Outcome entry min_roll must not exceed max_roll.",
                        $"{pointer}/entries/{index}/min_roll",
                        $"{entry.min_roll}>{entry.max_roll}"
                    );
                }
            }
        }

        private void RollGate(EquipmentRollGateImportModel gate, string pointer)
        {
            if ((gate.rng_stream ?? "") == "")
                Add(RollGateInvalid, "Roll gate requires rng_stream.", $"{pointer}/rng_stream", "");
            if (!Contains(EquipmentAbilitySupportContract.RollGateCompareOperators, gate.compare ?? ""))
            {
                Add(
                    RollGateInvalid,
                    "Roll gate compare must be eq, lt, lte, gt or gte.",
                    $"{pointer}/compare",
                    gate.compare ?? ""
                );
            }
            if (gate.roll == null)
                Add(RollGateInvalid, "Roll gate requires a roll.", $"{pointer}/roll", "");
            else
                GateDice(gate.roll, $"{pointer}/roll", RollGateInvalid);
        }

        /// <summary>Gate and outcome dice: fixed positive terms without scaling; count_bonus_fact is checked by the dice walk.</summary>
        private void GateDice(DiceExpressionImportModel dice, string pointer, string ruleId)
        {
            if (dice.terms.Count == 0)
            {
                Add(ruleId, "Roll requires at least one dice term.", $"{pointer}/terms", "0");
                return;
            }
            if ((dice.preview_policy ?? "") != "")
                Add(ruleId, "Roll must not declare preview_policy.", $"{pointer}/preview_policy", dice.preview_policy ?? "");
            long totalDice = 0;
            for (int index = 0; index < dice.terms.Count; index++)
            {
                DiceExpressionTermImportModel term = dice.terms[index];
                if (
                    term == null
                    || term.dice_count <= 0
                    || term.dice_sides <= 0
                    || term.count_bonus_multiplier != 0.0f
                    || term.max_dice_count != 0
                )
                {
                    Add(
                        ruleId,
                        "Roll terms require positive dice_count and dice_sides without count scaling.",
                        $"{pointer}/terms/{index}",
                        ""
                    );
                    continue;
                }
                totalDice += term.dice_count;
            }
            if (totalDice > MaxGateDice)
                Add(ruleId, $"Roll must not exceed {MaxGateDice} dice.", $"{pointer}/terms", totalDice.ToString());
        }

        private void Group(
            EquipmentAbilityConditionGroupImportModel? group,
            string pointer,
            EquipmentAbilityConditionDomain domain,
            IReadOnlyList<EquipmentAbilityLaneContract>? lanes
        )
        {
            if (group == null)
                return;
            for (int index = 0; index < group.conditions.Count; index++)
            {
                if (group.conditions[index] != null)
                    Condition(group.conditions[index], $"{pointer}/conditions/{index}", domain, lanes);
            }
            for (int index = 0; index < group.groups.Count; index++)
                Group(group.groups[index], $"{pointer}/groups/{index}", domain, lanes);
        }

        private void Condition(
            EquipmentAbilityConditionImportModel condition,
            string pointer,
            EquipmentAbilityConditionDomain domain,
            IReadOnlyList<EquipmentAbilityLaneContract>? lanes
        )
        {
            if (
                domain == EquipmentAbilityConditionDomain.WeaponProfileOverlay
                && EquipmentAbilityPayloadKindCatalog.Conditions.ContainsKey(condition.kind ?? "")
                && condition.kind != "has_equipment_tag"
            )
            {
                Add(
                    OverlayConditionLeafUnsupported,
                    "Weapon profile overlays only evaluate has_equipment_tag conditions.",
                    $"{pointer}/kind",
                    condition.kind ?? ""
                );
                return;
            }
            switch (condition.payload)
            {
                case HasEquipmentTagConditionPayloadImportModel tag when condition.kind == "has_equipment_tag":
                    LeafSubject(tag.subject, $"{pointer}/payload/subject", domain);
                    if ((tag.equipment_selector ?? "") == "")
                    {
                        Add(
                            ConditionParameterInvalid,
                            "has_equipment_tag requires equipment_selector.",
                            $"{pointer}/payload/equipment_selector",
                            ""
                        );
                    }
                    break;
                case HasStatusConditionPayloadImportModel status when condition.kind == "has_status":
                    LeafSubject(status.subject, $"{pointer}/payload/subject", domain);
                    // Only the reaction leaf matches the status against the binding that
                    // applied it; granted availability tests presence and would ignore it.
                    if (status.require_source_binding_match && domain != EquipmentAbilityConditionDomain.Reaction)
                    {
                        Add(
                            ConditionParameterUnsupported,
                            $"require_source_binding_match is not evaluated in the {domain} condition domain.",
                            $"{pointer}/payload/require_source_binding_match",
                            "true"
                        );
                    }
                    break;
                case CompareFactConditionPayloadImportModel compare when condition.kind == "compare_fact":
                    Compare(compare, $"{pointer}/payload", domain, lanes);
                    break;
            }
        }

        private void LeafSubject(string subject, string pointer, EquipmentAbilityConditionDomain domain)
        {
            IReadOnlyList<string> allowed = domain == EquipmentAbilityConditionDomain.Reaction
                ? EquipmentAbilitySupportContract.ReactionUnitSubjects
                : EquipmentAbilitySupportContract.HolderSubjects;
            if (!Contains(allowed, subject ?? ""))
            {
                Add(
                    ConditionSubjectUnsupported,
                    $"Subject '{subject}' does not resolve to a unit in the {domain} condition domain.",
                    pointer,
                    subject ?? ""
                );
            }
        }

        private void Compare(
            CompareFactConditionPayloadImportModel compare,
            string pointer,
            EquipmentAbilityConditionDomain domain,
            IReadOnlyList<EquipmentAbilityLaneContract>? lanes
        )
        {
            string op = compare.compare ?? "";
            bool knownOperator = Contains(EquipmentAbilitySupportContract.CompareOperators, op);
            if (!knownOperator)
            {
                Add(
                    ConditionCompareUnsupported,
                    "compare must be eq, lt, lte, gt, gte or contains.",
                    $"{pointer}/compare",
                    op
                );
            }
            EquipmentAbilityFactValueType? left = compare.left == null
                ? null
                : Operand(compare.left, $"{pointer}/left", EquipmentAbilityFactUseSite.CompareOperand, domain, lanes);
            EquipmentAbilityFactValueType? right = compare.right == null
                ? null
                : Operand(compare.right, $"{pointer}/right", EquipmentAbilityFactUseSite.CompareOperand, domain, lanes);
            if (!knownOperator || left == null || right == null)
                return;

            if (op == "contains")
            {
                if (left != EquipmentAbilityFactValueType.StringNameSet)
                    Mismatch($"{pointer}/left/value_kind", "contains requires a string_name_set fact on the left.", left.Value);
                else if (right != EquipmentAbilityFactValueType.StringName)
                    Mismatch($"{pointer}/right/value_kind", "contains requires a string_name value on the right.", right.Value);
                else if (
                    domain == EquipmentAbilityConditionDomain.GrantedAvailability
                    && compare.right!.query_kind != "literal"
                )
                {
                    Add(
                        FactDomainUnsupported,
                        "Granted availability only tests contains against a string_name literal.",
                        $"{pointer}/right/query_kind",
                        compare.right.query_kind
                    );
                }
                return;
            }

            bool leftInteger = EquipmentAbilitySupportContract.IsIntegerResolvable(left.Value);
            bool rightInteger = EquipmentAbilitySupportContract.IsIntegerResolvable(right.Value);
            bool stringEquality =
                op == "eq"
                && domain == EquipmentAbilityConditionDomain.Reaction
                && left == EquipmentAbilityFactValueType.StringName;
            if (stringEquality)
            {
                if (right != EquipmentAbilityFactValueType.StringName)
                    Mismatch($"{pointer}/right/value_kind", "eq on a string_name requires a string_name on the right.", right.Value);
                return;
            }
            if (!leftInteger)
                Mismatch($"{pointer}/left/value_kind", $"{op} requires an integer value on the left.", left.Value);
            else if (!rightInteger)
                Mismatch($"{pointer}/right/value_kind", $"{op} requires an integer value on the right.", right.Value);
        }

        private void UseSiteFact(
            EquipmentAbilityFactQueryImportModel query,
            string pointer,
            EquipmentAbilityFactUseSite useSite,
            IReadOnlyList<EquipmentAbilityLaneContract>? lanes
        )
        {
            EquipmentAbilityFactValueType? type = Operand(
                query,
                pointer,
                useSite,
                EquipmentAbilityConditionDomain.Reaction,
                lanes
            );
            if (type != null && !EquipmentAbilitySupportContract.IsIntegerResolvable(type.Value))
                Mismatch($"{pointer}/value_kind", $"{useSite} requires an integer fact.", type.Value);
        }

        /// <summary>Checks one query and returns its resolved value type, or null when it is unknown or rejected.</summary>
        private EquipmentAbilityFactValueType? Operand(
            EquipmentAbilityFactQueryImportModel query,
            string pointer,
            EquipmentAbilityFactUseSite useSite,
            EquipmentAbilityConditionDomain domain,
            IReadOnlyList<EquipmentAbilityLaneContract>? lanes
        )
        {
            // Closed-vocabulary failures are reported by the vocabulary pass; do not cascade.
            if (
                !EquipmentAbilityClosedVocabulary.IsKnownFactValueKind(query.value_kind)
                || !EquipmentAbilityClosedVocabulary.IsKnownFactSubject(query.subject)
                || !EquipmentAbilityClosedVocabulary.IsKnownFactAggregation(query.aggregation)
            )
            {
                return null;
            }
            if (query.query_kind == "literal")
            {
                if (EquipmentAbilitySupportContract.TryGetLiteralValueType(query.value_kind, out EquipmentAbilityFactValueType literalType))
                    return literalType;
                Add(
                    FactValueTypeMismatch,
                    "Literal value_kind must be int, bool or string_name.",
                    $"{pointer}/value_kind",
                    query.value_kind
                );
                return null;
            }
            if (
                query.query_kind != "fact"
                || !EquipmentAbilitySupportContract.TryGetFact(query.fact_id, out EquipmentAbilityFactContract fact)
            )
            {
                return null;
            }
            if (
                domain == EquipmentAbilityConditionDomain.GrantedAvailability
                && !fact.AvailableInGrantedAvailability
            )
            {
                Add(
                    FactDomainUnsupported,
                    $"Fact {fact.FactId} is not available to granted availability.",
                    $"{pointer}/fact_id",
                    fact.FactId
                );
                return null;
            }

            bool valid = FactSubject(query, fact, pointer, domain);
            valid &= FactParameters(query, fact, pointer, domain);
            if (fact.IsEventFact && lanes != null)
            {
                foreach (EquipmentAbilityLaneContract lane in lanes)
                {
                    if (Contains(lane.CapturedEventFacts, fact.FactId))
                        continue;
                    Add(
                        FactEventUnavailable,
                        $"Event fact {fact.FactId} is not captured by lane {lane.LaneId} and would always read its default.",
                        $"{pointer}/fact_id",
                        fact.FactId
                    );
                    valid = false;
                    break;
                }
            }
            bool anchorQuery = fact.FactId == "summoned_unit_count" && query.int_literal > 0;
            if (!anchorQuery && !EquipmentAbilitySupportContract.FactValueKindMatches(fact.ValueType, query.value_kind))
            {
                Add(
                    FactValueTypeMismatch,
                    $"Fact {fact.FactId} resolves to {fact.ValueType}; value_kind {query.value_kind} does not match.",
                    $"{pointer}/value_kind",
                    query.value_kind
                );
                return null;
            }
            return valid ? fact.ValueType : null;
        }

        private bool FactSubject(
            EquipmentAbilityFactQueryImportModel query,
            EquipmentAbilityFactContract fact,
            string pointer,
            EquipmentAbilityConditionDomain domain
        )
        {
            string subject = query.subject ?? "";
            bool supported = domain == EquipmentAbilityConditionDomain.Reaction
                ? fact.SubjectPolicy != EquipmentAbilityFactSubjectPolicy.Required
                    || Contains(EquipmentAbilitySupportContract.ReactionUnitSubjects, subject)
                : Contains(EquipmentAbilitySupportContract.HolderSubjects, subject);
            if (supported)
                return true;
            Add(
                FactSubjectUnsupported,
                $"Fact {fact.FactId} cannot read subject '{subject}' in the {domain} condition domain.",
                $"{pointer}/subject",
                subject
            );
            return false;
        }

        private bool FactParameters(
            EquipmentAbilityFactQueryImportModel query,
            EquipmentAbilityFactContract fact,
            string pointer,
            EquipmentAbilityConditionDomain domain
        )
        {
            bool valid = true;
            switch (fact.FactId)
            {
                case "attribute_value":
                    valid &= RequireParameter(query.attribute_id, fact, $"{pointer}/attribute_id");
                    break;
                case "status_stacks":
                case "source_status_total_stacks":
                    valid &= RequireParameter(query.status_id, fact, $"{pointer}/status_id");
                    break;
                case "equipment_ability_state":
                    valid &= RequireParameter(query.state_key, fact, $"{pointer}/state_key");
                    break;
                case "summoned_unit_count" when query.int_literal > 0:
                    // A radius reads value_kind as the anchor subject; it must be a unit the
                    // domain resolves (the holder only, outside reactions).
                    IReadOnlyList<string> anchors = domain == EquipmentAbilityConditionDomain.Reaction
                        ? EquipmentAbilitySupportContract.ReactionUnitSubjects
                        : EquipmentAbilitySupportContract.HolderAnchorSubjects;
                    if (!Contains(anchors, query.value_kind ?? ""))
                    {
                        Add(
                            FactParameterInvalid,
                            $"A summon radius requires value_kind to name an anchor subject the {domain} condition domain resolves.",
                            $"{pointer}/value_kind",
                            query.value_kind ?? ""
                        );
                        valid = false;
                    }
                    break;
            }
            if (
                (query.aggregation ?? "") != ""
                && !Contains(EquipmentAbilitySupportContract.AggregatedFacts, fact.FactId)
            )
            {
                Add(
                    FactParameterUnsupported,
                    $"Fact {fact.FactId} does not apply an aggregation.",
                    $"{pointer}/aggregation",
                    query.aggregation ?? ""
                );
                valid = false;
            }
            return valid;
        }

        private bool RequireParameter(string value, EquipmentAbilityFactContract fact, string pointer)
        {
            if ((value ?? "") != "")
                return true;
            Add(FactParameterInvalid, $"Fact {fact.FactId} requires this parameter.", pointer, "");
            return false;
        }

        private void Mismatch(string pointer, string message, EquipmentAbilityFactValueType actual) =>
            Add(FactValueTypeMismatch, message, pointer, actual.ToString());

        /// <summary>
        /// Only add_damage_dice reads <c>count_bonus_fact</c>; every other dice carrier
        /// ignores it, so a non-null value anywhere else is rejected.
        /// </summary>
        private void UnreadDiceFacts(EquipmentAbilityBindingImportModel binding, string pointer)
        {
            foreach (PropertyInfo property in ImportProperties(binding.GetType()))
            {
                if (property.Name == nameof(EquipmentAbilityBindingImportModel.world_effects))
                    continue;
                VisitDice(property.GetValue(binding), $"{pointer}/{property.Name}");
            }
        }

        private void VisitDice(object? value, string pointer)
        {
            if (value == null || value is string)
                return;
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is decimal)
                return;
            if (value is DiceExpressionImportModel dice)
            {
                if (_checkedDice.Contains(dice))
                    return;
                for (int index = 0; index < dice.terms.Count; index++)
                {
                    if (dice.terms[index]?.count_bonus_fact != null)
                    {
                        Add(
                            FactUseSiteUnsupported,
                            "Only add_damage_dice reads count_bonus_fact; this dice carrier would ignore it.",
                            $"{pointer}/terms/{index}/count_bonus_fact",
                            dice.terms[index].count_bonus_fact.fact_id
                        );
                    }
                }
                return;
            }
            if (value is IEnumerable sequence)
            {
                int index = 0;
                foreach (object? element in sequence)
                {
                    VisitDice(element, $"{pointer}/{index}");
                    index++;
                }
                return;
            }
            if (!type.Name.EndsWith("ImportModel", StringComparison.Ordinal))
                return;
            foreach (PropertyInfo property in ImportProperties(type))
                VisitDice(property.GetValue(value), $"{pointer}/{property.Name}");
        }

        private static PropertyInfo[] ImportProperties(Type type) =>
            type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private void Add(string ruleId, string message, string pointer, string actual) =>
            _diagnostics.Add(new ContentJsonDiagnostic(ruleId, message, _sourceLabel, pointer, Actual: actual ?? ""));
    }

    private static bool HasActionKind(IReadOnlyList<EquipmentAbilityActionImportModel> actions, string kind)
    {
        foreach (EquipmentAbilityActionImportModel action in actions)
        {
            if (action?.kind == kind)
                return true;
        }
        return false;
    }

    private static void AppendLanes(
        List<EquipmentAbilityLaneContract> target,
        IReadOnlyList<EquipmentAbilityLaneContract>? lanes
    )
    {
        if (lanes == null)
            return;
        foreach (EquipmentAbilityLaneContract lane in lanes)
        {
            if (!target.Contains(lane))
                target.Add(lane);
        }
    }

    private static bool AnyLane(
        IReadOnlyList<EquipmentAbilityLaneContract> lanes,
        Func<EquipmentAbilityLaneContract, bool> predicate
    )
    {
        foreach (EquipmentAbilityLaneContract lane in lanes)
        {
            if (predicate(lane))
                return true;
        }
        return false;
    }

    private static bool AllLanes(
        IReadOnlyList<EquipmentAbilityLaneContract> lanes,
        Func<EquipmentAbilityLaneContract, bool> predicate
    )
    {
        foreach (EquipmentAbilityLaneContract lane in lanes)
        {
            if (!predicate(lane))
                return false;
        }
        return true;
    }

    private static string FirstLane(
        IReadOnlyList<EquipmentAbilityLaneContract> lanes,
        Func<EquipmentAbilityLaneContract, bool> predicate
    )
    {
        foreach (EquipmentAbilityLaneContract lane in lanes)
        {
            if (predicate(lane))
                return lane.LaneId;
        }
        return "";
    }

    private static bool Contains(IReadOnlyList<string> values, string value)
    {
        foreach (string candidate in values)
        {
            if (string.Equals(candidate, value, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
