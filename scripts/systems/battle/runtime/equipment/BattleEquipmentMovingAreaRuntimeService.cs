using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleEquipmentMovingAreaRuntimeService : IDisposable
{
    private IBattleEquipmentAbilityRuntimePort _runtime;
    private BattleEquipmentAbilityRuntimeService _equipment;
    private readonly BattleEquipmentMovingAreaActionResolver _actions;
    private bool _processing;
    private bool _pendingScan;

    internal BattleEquipmentMovingAreaRuntimeService(
        IBattleEquipmentAbilityRuntimePort runtime,
        BattleEquipmentAbilityRuntimeService equipment
    )
    {
        _runtime = runtime;
        _equipment = equipment;
        _actions = new BattleEquipmentMovingAreaActionResolver(runtime);
    }

    internal bool HasActiveAreas(BattleState state) =>
        state?.EquipmentMovingAreaState?.Activations.Count > 0;

    internal void Reconcile(BattleState state)
    {
        if (state == null || _equipment == null)
            return;
        int now = state.timeline?.current_tu ?? 0;
        var activeEntries = new Dictionary<string, MovingAreaEntry>(StringComparer.Ordinal);
        var bindingBuffer = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>();
        foreach (BattleUnitState source in state.GetUnitsTyped())
        {
            if (source?.IsAlive() != true)
                continue;
            foreach (MovingAreaEntry entry in Definitions(source, bindingBuffer))
                activeEntries[entry.ActivationKey] = entry;
        }

        foreach (string key in state.EquipmentMovingAreaState.Activations.Keys.ToArray())
        {
            BattleEquipmentMovingAreaActivationState activation =
                state.EquipmentMovingAreaState.Activations[key];
            bool valid = activation != null
                && activation.ExpiresAtTu > now
                && activeEntries.TryGetValue(key, out MovingAreaEntry current)
                && DefinitionEligible(current.SourceUnit, current.Definition)
                && current.SourceUnit.unit_id == activation.SourceUnitId
                && current.Source.SourceEquipmentInstanceId == activation.SourceEquipmentInstanceId
                && current.Source.SourceKind == activation.SourceKind
                && current.Source.EffectiveInstanceKey.ToString() == activation.SourceEffectiveKey;
            if (valid)
                continue;
            RemoveActivation(state, key, activation);
        }

        RefreshCapacityDeltas(state);
    }

    internal void OnGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        BattleState state = context?.BattleState;
        BattleUnitState source = context?.SourceUnit;
        if (state == null || source?.IsAlive() != true || context.SkillId == "")
            return;

        MovingAreaEntry selected = SelectActivation(source, context.BindingId, context.SkillId);
        if (selected == null)
            return;

        BattleEquipmentMovingAreaActivationState activation = BuildActivation(
            selected,
            state.timeline?.current_tu ?? 0
        );
        if (context.IsPreview)
        {
            PreviewActivation(context, activation);
            return;
        }

        Reconcile(state);
        selected = SelectActivation(source, context.BindingId, context.SkillId);
        if (selected == null)
            return;
        activation = BuildActivation(selected, state.timeline?.current_tu ?? 0);
        state.EquipmentMovingAreaState.Activations[selected.ActivationKey] = activation;
        ApplyActivatedSourceStatus(state, activation);
        ApplySourceArmorClassGrant(state, selected.ActivationKey, activation);
        RefreshCapacityDeltas(state);
        ProcessContacts(state, context.Batch);
        context.Batch?.AddChangedUnitId(source.unit_id);
    }

    internal void ProcessContacts(BattleState state, BattleEventBatch batch)
    {
        if (state == null || batch == null || _runtime == null)
            return;
        if (_processing)
        {
            _pendingScan = true;
            return;
        }

        _processing = true;
        try
        {
            do
            {
                _pendingScan = false;
                ProcessContactPass(state, batch);
            } while (_pendingScan);
        }
        finally
        {
            _processing = false;
        }
    }

    private void ProcessContactPass(BattleState state, BattleEventBatch batch)
    {
        Reconcile(state);
        int now = state.timeline?.current_tu ?? 0;
        BattleEquipmentMovingAreaState owner = state.EquipmentMovingAreaState;
        foreach (StringName targetId in state.GetUnitIdsTyped(sorted: true))
        {
            BattleUnitState target = state.GetUnit(targetId);
            if (target?.IsAlive() != true)
                continue;

            var candidatesByGroup = new Dictionary<StringName, List<AreaContactCandidate>>();
            foreach (
                KeyValuePair<string, BattleEquipmentMovingAreaActivationState> pair
                in owner.Activations.OrderBy(value => value.Key, StringComparer.Ordinal)
            )
            {
                BattleEquipmentMovingAreaActivationState activation = pair.Value;
                BattleUnitState source = state.GetUnit(activation.SourceUnitId);
                if (!Covers(state, source, target, activation))
                    continue;
                if (!candidatesByGroup.TryGetValue(activation.ReplacementGroupId, out var group))
                {
                    group = new List<AreaContactCandidate>();
                    candidatesByGroup.Add(activation.ReplacementGroupId, group);
                }
                group.Add(new AreaContactCandidate(pair.Key, source, activation));
            }

            foreach (StringName groupId in candidatesByGroup.Keys.OrderBy(value => value.ToString(), StringComparer.Ordinal))
            {
                string cadenceKey = BattleEquipmentMovingAreaState.CadenceKey(targetId, groupId);
                if (
                    owner.NextEligibleTuByTargetGroup.TryGetValue(cadenceKey, out int nextEligible)
                    && now < nextEligible
                )
                {
                    continue;
                }

                AreaContactCandidate selected = candidatesByGroup[groupId]
                    .OrderByDescending(value => value.Activation.Priority)
                    .ThenBy(value => value.ActivationKey, StringComparer.Ordinal)
                    .First();
                if (!Covers(state, selected.Source, target, selected.Activation))
                    continue;
                // Claim before canonical damage/status resolution. Recursive movement, rescue,
                // or source teardown cannot submit a second contact at this TU.
                owner.NextEligibleTuByTargetGroup[cadenceKey] = checked(
                    now + selected.Activation.ContactIntervalTu
                );
                AttackEffectResolutionResult result = _actions.ResolveContact(
                    selected.Activation,
                    selected.Source,
                    target,
                    state,
                    batch
                );
                batch.AddChangedUnitId(target.unit_id);
                _runtime.AppendDamageResultLogLines(
                    batch,
                    "移动装备领域",
                    target.display_name,
                    result
                );
                if (!target.IsAlive())
                {
                    _runtime.HandleUnitDefeatedByRuntimeEffect(
                        target,
                        selected.Source,
                        batch,
                        $"{target.display_name} 被移动装备领域击倒。",
                        new BattleDefeatHandlingOptions(recordEnemyDefeatedAchievement: true)
                    );
                }
            }
        }
        RefreshCapacityDeltas(state);
    }

    private void PreviewActivation(
        BattleEquipmentAbilityGrantedSkillUsedContext context,
        BattleEquipmentMovingAreaActivationState activation
    )
    {
        var damagePreviews = new List<BattleDamagePreviewResult>();
        BattleState state = context.BattleState;
        int now = state.timeline?.current_tu ?? 0;
        foreach (StringName targetId in state.GetUnitIdsTyped(sorted: true))
        {
            BattleUnitState target = state.GetUnit(targetId);
            if (!Covers(state, context.SourceUnit, target, activation))
                continue;
            string cadenceKey = BattleEquipmentMovingAreaState.CadenceKey(
                targetId,
                activation.ReplacementGroupId
            );
            if (
                state.EquipmentMovingAreaState.NextEligibleTuByTargetGroup.TryGetValue(
                    cadenceKey,
                    out int due
                )
                && now < due
            )
            {
                continue;
            }
            BattleDamagePreviewResult preview = _actions.PreviewContact(
                activation,
                BattleDamagePreviewWorkingSet.FromDetachedState(
                    context.SourceUnit,
                    target,
                    state
                )
            );
            if (preview != null)
                damagePreviews.Add(preview);
        }
        context.PreviewActionSink?.Invoke(
            new BattleEquipmentAbilityActionPreviewResult
            {
                BindingId = activation.BindingId,
                ActionId = activation.AreaId,
                ActionKind = "moving_area",
                TriggerSkillId = context.SkillId,
                TriggerProbabilityBasisPoints = 10000,
                Guaranteed = true,
                Applied = true,
                DamagePreviews = damagePreviews.AsReadOnly(),
            }
        );
    }

    private MovingAreaEntry SelectActivation(
        BattleUnitState source,
        StringName submittedBindingId,
        StringName skillId
    )
    {
        List<MovingAreaEntry> entries = Definitions(source)
            .Where(entry => entry.Definition.ActivationSkillId == skillId)
            .ToList();
        if (entries.Count == 0)
            return null;

        // The submitted grant identifies the badge source. Definitions from another
        // equipment instance cannot upgrade this activation.
        MovingAreaEntry anchor = entries.FirstOrDefault(
            entry => entry.Binding.BindingId == submittedBindingId
        );
        if (anchor == null)
            return null;
        return entries
            .Where(
                entry => entry.Source.EffectiveInstanceKey == anchor.Source.EffectiveInstanceKey
                    && entry.Source.SourceKind == anchor.Source.SourceKind
            )
            .OrderByDescending(entry => entry.Definition.Priority)
            .ThenBy(entry => entry.Binding.BindingId.ToString(), StringComparer.Ordinal)
            .ThenBy(entry => entry.Definition.AreaId.ToString(), StringComparer.Ordinal)
            .FirstOrDefault();
    }

    private IEnumerable<MovingAreaEntry> Definitions(
        BattleUnitState source,
        List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding> bindingBuffer = null
    )
    {
        if (source == null || _equipment == null)
            yield break;
        foreach (
            BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active
            in _equipment.CollectActiveBindings(source, bindingBuffer)
        )
        {
            foreach (
                EquipmentMovingAreaDefinition definition
                in active.Binding?.GetProfiles<EquipmentMovingAreaDefinition>() ?? Array.Empty<EquipmentMovingAreaDefinition>()
            )
            {
                if (!DefinitionEligible(source, definition))
                    continue;
                string key = BuildActivationKey(active.Source, active.Binding.BindingId, definition.AreaId);
                yield return new MovingAreaEntry(
                    key,
                    source,
                    active.Source,
                    active.Binding,
                    definition
                );
            }
        }
    }

    private static bool DefinitionEligible(
        BattleUnitState source,
        EquipmentMovingAreaDefinition definition
    ) =>
        source?.IsAlive() == true
        && definition != null
        && definition.AreaId != ""
        && definition.ActivationSkillId != ""
        && definition.Radius >= 0
        && definition.DurationTu > 0
        && definition.ContactIntervalTu > 0
        && (definition.RequiredTraitId == "" || source.HasEffectiveTrait(definition.RequiredTraitId))
        && (definition.RequiredStatusId == "" || source.HasStatusEffect(definition.RequiredStatusId));

    private static string BuildActivationKey(
        BattleEquipmentAbilitySourceReadView source,
        StringName bindingId,
        StringName areaId
    ) => $"{source?.EffectiveInstanceKey}\u001f{bindingId}\u001f{areaId}";

    private static BattleEquipmentMovingAreaActivationState BuildActivation(
        MovingAreaEntry entry,
        int now
    )
    {
        EquipmentMovingAreaDefinition definition = entry.Definition;
        int saveDc = BattleEquipmentMovingAreaActionResolver.ResolveFrozenSaveDc(
            entry.SourceUnit,
            definition
        );
        return new BattleEquipmentMovingAreaActivationState(
            entry.SourceUnit.unit_id,
            entry.Source.SourceEquipmentInstanceId,
            entry.Source.EffectiveInstanceKey.ToString(),
            entry.Source.SourceKind,
            entry.Binding.BindingId,
            definition.AreaId,
            definition.ReplacementGroupId,
            definition.ActivatedSourceStatusId,
            definition.Priority,
            now,
            checked(now + definition.DurationTu),
            definition.Radius,
            definition.ContactIntervalTu,
            definition.TargetTeamFilter,
            definition.DamageDiceCount,
            definition.DamageDiceSides,
            definition.DamageTag,
            saveDc,
            definition.SaveAbility,
            definition.SaveTag,
            definition.HalfDamageOnSaveSuccess,
            definition.IgnoreHalfResistance,
            definition.SaveFailureStatusId,
            definition.SaveFailureStatusDurationTu,
            definition.MovementCapacityDelta,
            definition.SourceArmorClassBonus
        );
    }

    private void RefreshCapacityDeltas(BattleState state)
    {
        if (state == null)
            return;
        foreach (BattleUnitState target in state.GetUnitsTyped())
        {
            if (target == null)
                continue;
            int delta = 0;
            if (target.IsAlive())
                delta = BattleEquipmentAttackModifierResolver.ResolveMovingAreaCapacityDelta(
                    state,
                    target,
                    _runtime?.GetGridService()
                );
            target.EquipmentTemporalState.MovingAreaCapacityDelta = delta;
        }
    }

    private bool Covers(
        BattleState state,
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentMovingAreaActivationState activation
    ) =>
        state != null
        && activation != null
        && source?.IsAlive() == true
        && target?.IsAlive() == true
        && source.unit_id != target.unit_id
        && BattleTargetTeamRules.IsUnitValidForFilter(
            source,
            target,
            activation.TargetTeamFilter
        )
        && BattleEquipmentMovingAreaRules.CoversTarget(
            state,
            _runtime?.GetGridService(),
            source,
            target,
            activation.Radius
        );

    private static void ApplySourceArmorClassGrant(
        BattleState state,
        string activationKey,
        BattleEquipmentMovingAreaActivationState activation
    )
    {
        if (activation?.SourceArmorClassBonus <= 0)
            return;
        BattleUnitState source = state?.GetUnit(activation.SourceUnitId);
        if (source == null)
            return;
        source.EquipmentDefenseState.TimedGrants[DefenseGrantKey(activationKey)] =
            new BattleEquipmentTimedDefenseGrant(
                $"moving_area:{activation.ReplacementGroupId}",
                activation.ExpiresAtTu,
                activation.SourceArmorClassBonus,
                0,
                0,
                false,
                false,
                false,
                activation.ActivatedSourceStatusId
            );
    }

    private static void ApplyActivatedSourceStatus(
        BattleState state,
        BattleEquipmentMovingAreaActivationState activation
    )
    {
        if (activation == null || activation.ActivatedSourceStatusId == "")
            return;
        BattleUnitState source = state?.GetUnit(activation.SourceUnitId);
        if (source == null)
            return;
        CombatEffectDefinition effect = BattleRuntimeEffectDefinitions.Status(
            activation.ActivatedSourceStatusId,
            1,
            Math.Max(activation.ExpiresAtTu - (state.timeline?.current_tu ?? 0), 1),
            stackBehavior: "refresh",
            stackLimit: 1,
            countsAsDebuffOverride: true,
            countsAsDebuff: false
        );
        BattleStatusSourceIdentity identity = BattleStatusSourceIdentity.EquipmentAbility(
            source.unit_id,
            activation.BindingId
        );
        BattleStatusEffectState status = BattleStatusSemanticTable.MergeStatus(
            effect,
            source.unit_id,
            source.GetStatusEffect(activation.ActivatedSourceStatusId),
            activation.ActivatedSourceStatusId,
            identity,
            SkillProgressionEligibility.Ineligible
        );
        if (status == null)
            return;
        status.remove_on_source_deactivated = true;
        status.source_provenance_unit_id = source.unit_id;
        status.source_provenance_source_kind = BattleEquipmentAbilitySourceState.ToStringName(
            activation.SourceKind
        );
        status.source_provenance_effective_key = activation.SourceEffectiveKey;
        status.source_provenance_binding_id = activation.BindingId;
        status.source_provenance_action_id = activation.AreaId;
        source.SetStatusEffect(status);
    }

    private static void RemoveActivation(
        BattleState state,
        string activationKey,
        BattleEquipmentMovingAreaActivationState activation
    )
    {
        state?.EquipmentMovingAreaState.Activations.Remove(activationKey);
        BattleUnitState source = state?.GetUnit(activation?.SourceUnitId ?? "");
        source?.EquipmentDefenseState.TimedGrants.Remove(DefenseGrantKey(activationKey));
        RemoveActivatedSourceStatus(source, activation);
    }

    private static void RemoveActivatedSourceStatus(
        BattleUnitState source,
        BattleEquipmentMovingAreaActivationState activation
    )
    {
        if (source == null || activation == null || activation.ActivatedSourceStatusId == "")
            return;
        BattleStatusEffectState status = source.GetStatusEffect(activation.ActivatedSourceStatusId);
        if (
            status == null
            || status.source_provenance_unit_id != source.unit_id
            || status.source_provenance_binding_id != activation.BindingId
            || status.source_provenance_effective_key != activation.SourceEffectiveKey
            || BattleEquipmentAbilitySourceState.ToSourceKind(status.source_provenance_source_kind)
                != activation.SourceKind
        )
        {
            return;
        }
        if (!status.HasSourceContributionsTyped())
        {
            source.EraseStatusEffect(activation.ActivatedSourceStatusId);
            return;
        }
        if (
            status.RemoveSourceContributionTyped(
                BattleStatusSourceIdentity.EquipmentAbility(source.unit_id, activation.BindingId)
            )
        )
        {
            if (!status.HasSourceContributionsTyped())
                source.EraseStatusEffect(activation.ActivatedSourceStatusId);
            else
                status.RebuildSourceContributionAggregateTyped();
        }
    }

    private static string DefenseGrantKey(string activationKey) =>
        $"moving_area\u001f{activationKey}";

    public void Dispose()
    {
        _actions.Dispose();
        _runtime = null;
        _equipment = null;
    }

    private sealed record MovingAreaEntry(
        string ActivationKey,
        BattleUnitState SourceUnit,
        BattleEquipmentAbilitySourceReadView Source,
        EquipmentAbilityBindingDefinition Binding,
        EquipmentMovingAreaDefinition Definition
    );

    private sealed record AreaContactCandidate(
        string ActivationKey,
        BattleUnitState Source,
        BattleEquipmentMovingAreaActivationState Activation
    );
}
