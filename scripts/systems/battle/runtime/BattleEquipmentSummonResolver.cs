using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentSummonResolver
{
    private BattleRuntimeModule _runtime;
    private BattleEquipmentAbilityRuntimeService _owner;
    private BattleEquipmentAbilityConditionEvaluator _conditionEvaluator;
    private BattleEquipmentAbilityStateResolver _abilityStateResolver;

    internal void Setup(
        BattleRuntimeModule runtime,
        BattleEquipmentAbilityRuntimeService owner,
        BattleEquipmentAbilityConditionEvaluator conditionEvaluator,
        BattleEquipmentAbilityStateResolver abilityStateResolver
    )
    {
        _runtime = runtime;
        _owner = owner;
        _conditionEvaluator = conditionEvaluator;
        _abilityStateResolver = abilityStateResolver;
    }

    internal void DisposeRuntime()
    {
        _runtime = null;
        _owner = null;
        _conditionEvaluator = null;
        _abilityStateResolver = null;
    }

    internal void CollectSummonedUnitAttackRollModifierActions(
        BattleAttackCheckPolicyContext context,
        BattleUnitState attacker,
        BattleUnitState target,
        List<BattleAttackRollModifierSpec> result
    )
    {
        BattleState state = context?.battle_state ?? _runtime?.GetState();
        if (state == null || attacker == null || result == null)
            return;

        foreach (BattleUnitState owner in state.GetUnitsTyped())
        {
            if (owner == null || !owner.IsAlive() || owner.faction_id == attacker.faction_id)
                continue;
            foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _owner.CollectActiveBindings(owner))
            {
                EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
                if (binding?.Reactions == null)
                    continue;
                foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
                {
                    if (
                        reaction == null
                        || reaction.Trigger != EquipmentAbilityTriggerKind.OnHit
                        || reaction.Timing != EquipmentAbilityTimingKind.BeforeHit
                        || !_conditionEvaluator.ConditionGroupPasses(
                            reaction.ConditionGroup,
                            owner,
                            attacker,
                            EquipmentAbilityFactContext.FromAttackCheck(context, state),
                            activeBinding
                        )
                    )
                    {
                        continue;
                    }
                    foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
                    {
                        if (
                            action == null
                            || action.Kind != EquipmentAbilityActionKind.SummonedUnitAttackRollModifier
                            || action.PayloadDefinition is not SummonedUnitAttackRollModifierActionPayloadDefinition payload
                            || !SummonedUnitModifierSelectorMatches(payload.TargetSelector)
                            || !_conditionEvaluator.ConditionGroupPasses(
                                action.ConditionGroup,
                                owner,
                                attacker,
                                EquipmentAbilityFactContext.FromAttackCheck(context, state),
                                activeBinding
                            )
                        )
                        {
                            continue;
                        }

                        EquipmentAbilityBindingDefinition sourceBinding = _abilityStateResolver.ResolveStateBinding(
                            activeBinding,
                            binding,
                            payload.SourceBindingId
                        );
                        int count = CountLivingSummonedUnits(
                            state,
                            owner,
                            activeBinding.Source,
                            sourceBinding?.BindingId ?? payload.SourceBindingId,
                            payload.StateKey,
                            attacker,
                            Math.Max(payload.Radius, 0)
                        );
                        if (count < Math.Max(payload.MinUnits, 1))
                            continue;

                        int delta = BattleEquipmentAttackModifierResolver.ClampSignedModifier(
                            count * payload.BonusPerUnit,
                            payload.MaxAbsoluteBonus
                        );
                        if (delta == 0)
                            continue;
                        result.Add(
                            new BattleAttackRollModifierSpec
                            {
                                source_domain = "equipment_ability",
                                source_id = binding.BindingId,
                                source_instance_id =
                                    activeBinding.Source?.SourceEquipmentInstanceId.ToString()
                                    ?? "",
                                label = BattleEquipmentAbilityRuntimeService.ResolveActionLabel(binding, payload.Label),
                                modifier_delta = delta,
                                stack_key = action.ActionId != ""
                                    ? action.ActionId
                                    : binding.BindingId,
                                stack_mode = payload.StackMode == ""
                                    ? BattleEquipmentAbilityRuntimeService.StackModeMax
                                    : payload.StackMode,
                                target_team_filter = "any",
                                endpoint_mode = "target",
                                footprint_mode = "any_cell",
                                applies_to = "attack_roll",
                            }
                        );
                    }
                }
            }
        }
    }

    private static bool SummonedUnitModifierSelectorMatches(StringName selector)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(selector);
        return normalized == ""
            || normalized == "attacker"
            || normalized == "attack_source"
            || normalized == "source_attacker";
    }

    internal void ResolveSummonUnitsAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        SummonUnitsActionPayloadDefinition payload,
        BattleEquipmentAbilityOnKillContext context,
        BattleEquipmentAbilityOnKillResult result
    )
    {
        BattleState state = context?.BattleState ?? _runtime?.GetState();
        if (
            state == null
            || context?.SourceUnit == null
            || binding == null
            || payload == null
            || payload.StateKey == ""
        )
        {
            return;
        }

        BattleUnitState anchorUnit = BattleEquipmentAbilityRuntimeService.ResolveSubject(
            payload.AnchorSelector == "" ? new StringName("defeated") : payload.AnchorSelector,
            context.SourceUnit,
            context.DefeatedUnit
        ) ?? context.SourceUnit;

        int currentCount = CountLivingSummonedUnits(
            state,
            context.SourceUnit,
            activeBinding.Source,
            binding.BindingId,
            payload.StateKey
        );
        int capacity = Math.Max(payload.MaxLivingUnits, 0) - currentCount;
        if (capacity <= 0)
            return;

        int requested = Math.Max(
            BattleEquipmentAbilityRuntimeService.RollDiceExpression(payload.CountDice),
            0
        );
        int toCreate = Math.Min(requested, capacity);
        if (toCreate <= 0)
            return;

        IReadOnlyList<BattleUnitState> createdUnits = TryCreateSummonedUnitsAtomically(
            state,
            context.SourceUnit,
            activeBinding.Source,
            binding,
            payload,
            anchorUnit,
            toCreate
        );
        int created = createdUnits.Count;

        if (created > 0)
        {
            AppendSummonChanges(context.Batch, createdUnits);
            result?.AddSummonResult(
                new BattleEquipmentAbilitySummonResult
                {
                    BindingId = binding.BindingId,
                    ActionId = action?.ActionId ?? "",
                    RequestedCount = requested,
                    CreatedCount = created,
                }
            );
        }
    }

    internal bool ResolveSummonUnitsAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        SummonUnitsActionPayloadDefinition payload,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        BattleState state = context?.BattleState ?? _runtime?.GetState();
        if (
            state == null
            || context?.SourceUnit == null
            || binding == null
            || payload == null
            || payload.StateKey == ""
        )
        {
            return false;
        }

        BattleUnitState anchorUnit = BattleEquipmentAbilityRuntimeService.ResolveSubject(
            payload.AnchorSelector == "" ? new StringName("skill_target") : payload.AnchorSelector,
            context.SourceUnit,
            context.TargetUnit
        ) ?? context.SourceUnit;

        if (payload.RitualProfile != null
            && (context.SourceUnit.EquipmentRitualState.Phase is BattleEquipmentRitualPhase.Active or BattleEquipmentRitualPhase.Ending
                || context.TargetCoord == null))
            return false;

        int currentCount = CountLivingSummonedUnits(
            state,
            context.SourceUnit,
            activeBinding.Source,
            binding.BindingId,
            payload.StateKey
        );
        int capacity = Math.Max(payload.MaxLivingUnits, 0) - currentCount;
        if (capacity <= 0)
            return false;

        int requested = context.IsPreview
            ? EstimateDiceExpression(payload.CountDice)
            : Math.Max(
                BattleEquipmentAbilityRuntimeService.RollDiceExpression(payload.CountDice),
                0
            );
        int toCreate = Math.Min(requested, capacity);
        if (toCreate <= 0)
            return false;

        IReadOnlyList<BattleUnitState> createdUnits = TryCreateSummonedUnitsAtomically(
            state,
            context.SourceUnit,
            activeBinding.Source,
            binding,
            payload,
            anchorUnit,
            toCreate,
            payload.RitualProfile != null ? context.TargetCoord : null
        );
        int created = createdUnits.Count;

        if (created <= 0)
            return false;

        if (payload.RitualProfile != null)
        {
            int frozenDc = BattleSaveResolver.ResolveSaveDc(context.SourceUnit,
                BattleRuntimeEffectDefinitions.Create("status", saveDcMode: "caster_spell",
                    saveDcSourceAbility: "intelligence", saveDcBonus: payload.RitualProfile.OnHitSaveDcBonus));
            using BattleGridService previewGrid = context.IsPreview ? new BattleGridService() : null;
            BattleEquipmentRitualRuntime ritualRuntime = context.IsPreview
                ? new BattleEquipmentRitualRuntime(state,
                    new BattleConcealmentService(state, previewGrid, () => throw new InvalidOperationException("Preview cannot roll.")),
                    null, null)
                : _runtime?.GetEquipmentRitualRuntime();
            if (ritualRuntime?.Begin(context.SourceUnit, createdUnits[0],
                activeBinding.Source, binding, payload.RitualProfile,
                createdUnits[0].ai_blackboard.summon_expires_at_tu, frozenDc,
                _runtime.GetDamageResolver()?.AttachEquipmentSaveModifierPorts(
                    BattleSaveContext.Empty, state, true, BattleDamageOriginKind.EquipmentDirectReaction)
                    ?? BattleSaveContext.Empty) != true)
            {
                RollBackCreatedSummons(state, createdUnits);
                return false;
            }
        }

        AppendSummonChanges(context.Batch, createdUnits);
        context.Batch?.AddLogLine(
            $"{context.SourceUnit.display_name} 触发 {BattleEquipmentAbilityRuntimeService.ResolveActionLabel(binding, action?.ActionId.ToString() ?? "")}。"
        );
        return true;
    }

    private static int EstimateDiceExpression(DiceExpressionDefinition dice)
    {
        if (dice == null)
            return 0;
        StringName policy = ProgressionDataUtils.to_string_name(dice.PreviewPolicy);
        long doubledTotal = Math.Max(dice.FlatBonus, 0) * 2L;
        foreach (
            DiceExpressionTermDefinition term
            in dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>()
        )
        {
            if (term == null || term.DiceCount <= 0 || term.DiceSides <= 0)
                continue;
            long faceValue = policy == "maximum"
                ? term.DiceSides * 2L
                : policy == "minimum"
                    ? 2L
                    : term.DiceSides + 1L;
            doubledTotal += (long)term.DiceCount * faceValue;
        }
        return (int)Math.Min(Math.Max((doubledTotal + 1L) / 2L, 0L), int.MaxValue);
    }

    internal bool ResolveCommandSummonedUnitsAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        CommandSummonedUnitsActionPayloadDefinition payload,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        BattleState state = context?.BattleState ?? _runtime?.GetState();
        BattleUnitState sourceUnit = context?.SourceUnit;
        BattleUnitState targetUnit = context?.TargetUnit;
        if (
            state == null
            || sourceUnit == null
            || targetUnit == null
            || payload == null
            || payload.SourceBindingId == ""
            || payload.StateKey == ""
            || !targetUnit.IsAlive()
            || !BattleTargetTeamRules.IsUnitValidForFilter(
                sourceUnit,
                targetUnit,
                BattleTypedNames.TargetFilterEnemy
            )
            || BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, targetUnit)
                > Math.Max(payload.MaximumTargetRange, 0)
            || !BattleObservationRules.CanTarget(
                state,
                _runtime?._grid_service,
                sourceUnit,
                targetUnit
            )
            || (
                payload.RequiresSourceLos
                && !BattleSkillLineOfSightRules.HasClearTargetLine(
                    state,
                    _runtime?._grid_service,
                    sourceUnit,
                    targetUnit
                )
            )
        )
        {
            return false;
        }

        List<BattleUnitState> summons = CollectLivingSummonedUnits(
            state,
            sourceUnit,
            activeBinding.Source,
            payload.SourceBindingId,
            payload.StateKey
        );
        if (summons.Count == 0)
            return false;
        foreach (BattleUnitState summon in summons)
        {
            summon.ai_blackboard.summon_command_target_unit_id = targetUnit.unit_id;
            context.Batch?.AddChangedUnitId(summon.unit_id);
        }
        context.Batch?.AddLogLine(
            $"{sourceUnit.display_name} 命令召唤物优先攻击 {targetUnit.display_name}。"
        );
        return true;
    }

    internal bool ResolveConsumeSummonedUnitsAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        ConsumeSummonedUnitsActionPayloadDefinition payload,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        BattleState state = context?.BattleState ?? _runtime?.GetState();
        if (
            state == null
            || context?.SourceUnit == null
            || binding == null
            || payload == null
            || payload.StateKey == ""
            || payload.Count <= 0
        )
        {
            return false;
        }

        StringName sourceBindingId = payload.SourceBindingId != ""
            ? payload.SourceBindingId
            : binding.BindingId;
        List<BattleUnitState> summons = CollectLivingSummonedUnits(
            state,
            context.SourceUnit,
            activeBinding.Source,
            sourceBindingId,
            payload.StateKey
        );
        SortSummonsForConsumption(summons, context.TargetUnit);
        int removed = 0;
        foreach (BattleUnitState summon in summons)
        {
            if (removed >= payload.Count)
                break;
            RemoveSummonedUnit(state, summon, context.Batch, "召唤单位被消耗。");
            removed++;
        }
        return removed > 0;
    }

    internal bool RemoveExpiredSummonedUnits(BattleState state, BattleEventBatch batch)
    {
        int currentTu = Math.Max(state?.timeline?.current_tu ?? -1, -1);
        if (state == null || currentTu < 0)
            return false;
        _runtime?.GetEquipmentRitualRuntime()?.Refresh(batch);
        bool changed = false;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            BattleAiBlackboard blackboard = unit?.ai_blackboard;
            if (
                unit == null
                || !unit.IsAlive()
                || blackboard?.summoned != true
            )
            {
                continue;
            }
            bool sourceValid = HasValidSummonSource(state, blackboard);
            bool expired = blackboard.summon_expires_at_tu >= 0
                && currentTu >= blackboard.summon_expires_at_tu;
            if (sourceValid && !expired)
                continue;
            RemoveSummonedUnit(
                state,
                unit,
                batch,
                sourceValid ? "召唤单位持续时间结束。" : "召唤来源失效，召唤单位消散。"
            );
            changed = true;
        }
        return changed;
    }

    private bool HasValidSummonSource(BattleState state, BattleAiBlackboard blackboard)
    {
        if (state == null || blackboard == null
            || blackboard.summon_source_unit_id == ""
            || !state.TryGetUnitTyped(blackboard.summon_source_unit_id, out BattleUnitState sourceUnit)
            || sourceUnit?.IsAlive() != true)
            return false;
        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active
            in _runtime?.GetEquipmentAbilityRuntimeService()?.CollectActiveBindings(sourceUnit)
                ?? Array.Empty<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>())
        {
            if (active.Binding.BindingId == blackboard.summon_binding_id
                && active.Source.SourceEquipmentInstanceId
                    == blackboard.summon_source_equipment_instance_id)
                return true;
        }
        return false;
    }

    private void RemoveSummonedUnit(
        BattleState state,
        BattleUnitState unit,
        BattleEventBatch batch,
        string logLine
    )
    {
        if (state == null || unit == null)
            return;
        if (_runtime?.GetState() == state)
        {
            _runtime.RemoveSummonedUnitFromBattle(unit, batch, logLine);
            return;
        }
        List<Vector2I> previousCoords = new(unit.GetOccupiedCoordsTyped());
        unit.MarkDead();
        _runtime?._grid_service.ClearUnitOccupancy(state, unit);
        batch?.AddChangedUnitId(unit.unit_id);
        foreach (Vector2I coord in previousCoords)
            batch?.AddChangedCoord(coord);
        if (!string.IsNullOrEmpty(logLine))
            batch?.AddLogLine(logLine);
    }

    private IReadOnlyList<BattleUnitState> TryCreateSummonedUnitsAtomically(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        SummonUnitsActionPayloadDefinition payload,
        BattleUnitState anchorUnit,
        int count,
        Vector2I? requestedCoord = null
    )
    {
        if (
            state == null
            || sourceUnit == null
            || binding == null
            || payload == null
            || anchorUnit == null
            || count <= 0
        )
        {
            return Array.Empty<BattleUnitState>();
        }

        var spawnCoords = new List<Vector2I>();
        IEnumerable<Vector2I> candidates = requestedCoord.HasValue
            ? new[] { requestedCoord.Value }
            : CollectSummonSpawnCoords(state, anchorUnit, payload.SpawnRadius);
        foreach (Vector2I coord in candidates)
        {
            if (requestedCoord.HasValue && (_runtime._grid_service.GetDistance(sourceUnit.GetAnchorCoord(), coord) > payload.SpawnRadius
                || BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, _runtime._grid_service, sourceUnit, coord).Count == 0))
                continue;
            BattleUnitState probe = BuildSummonedUnit(
                state,
                sourceUnit,
                source,
                binding,
                payload,
                coord
            );
            if (
                probe != null
                && _runtime._grid_service.CanPlaceUnit(state, probe, coord, true)
            )
            {
                spawnCoords.Add(coord);
                if (spawnCoords.Count >= count)
                    break;
            }
        }
        if (spawnCoords.Count < count)
            return Array.Empty<BattleUnitState>();

        var created = new List<BattleUnitState>(count);
        foreach (Vector2I coord in spawnCoords)
        {
            BattleUnitState summoned = BuildSummonedUnit(
                state,
                sourceUnit,
                source,
                binding,
                payload,
                coord
            );
            if (summoned == null)
            {
                RollBackCreatedSummons(state, created);
                return Array.Empty<BattleUnitState>();
            }
            BattleReactionBudgetRules.InitializeUnitForAdmission(state, summoned);
            BattleEquipmentIlluminationRules.ProjectBindings(summoned, _runtime.GetEquipmentAbilityBindingIndexTyped());
            BattleEquipmentHuntRules.ProjectBindings(summoned, _runtime.GetEquipmentAbilityBindingIndexTyped());
            state.SetUnit(summoned);
            if (!_runtime._grid_service.PlaceUnit(state, summoned, coord, true))
            {
                state.RemoveUnit(summoned.unit_id);
                RollBackCreatedSummons(state, created);
                return Array.Empty<BattleUnitState>();
            }
            AddSummonedUnitToFactionList(state, sourceUnit, summoned);
            created.Add(summoned);
        }
        return created.AsReadOnly();
    }

    private void RollBackCreatedSummons(
        BattleState state,
        IReadOnlyList<BattleUnitState> summons
    )
    {
        foreach (BattleUnitState summon in summons ?? Array.Empty<BattleUnitState>())
        {
            if (summon == null)
                continue;
            _runtime?._grid_service.ClearUnitOccupancy(state, summon);
            state?.ally_unit_ids.Remove(summon.unit_id);
            state?.enemy_unit_ids.Remove(summon.unit_id);
            state?.RemoveUnit(summon.unit_id);
        }
    }

    private static void AppendSummonChanges(
        BattleEventBatch batch,
        IReadOnlyList<BattleUnitState> summons
    )
    {
        if (batch == null)
            return;
        foreach (BattleUnitState summon in summons ?? Array.Empty<BattleUnitState>())
        {
            if (summon == null)
                continue;
            batch.AddChangedUnitId(summon.unit_id);
            foreach (Vector2I occupiedCoord in summon.GetOccupiedCoordsTyped())
                batch.AddChangedCoord(occupiedCoord);
        }
    }

    private BattleUnitState BuildSummonedUnit(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        SummonUnitsActionPayloadDefinition payload,
        Vector2I coord
    )
    {
        if (state == null || sourceUnit == null || binding == null || payload == null)
            return null;
        EquipmentSummonLevelScalingDefinition scaling = payload.LevelScaling;
        int rank = BattleEquipmentRitualRules.ResolveRank(sourceUnit.HighestProfessionRank);
        int hpMax = Math.Max(payload.HpMax + (scaling?.HpPerRank ?? 0) * rank, 1);
        int actionPoints = Math.Max(payload.ActionPoints, 0);
        int movePoints = Math.Max(payload.MovePoints, 0);
        StringName unitId = BuildSummonedUnitId(
            state,
            payload.UnitIdPrefix == "" ? new StringName("summoned_unit") : payload.UnitIdPrefix,
            sourceUnit.unit_id,
            binding.BindingId,
            payload.StateKey
        );
        BattleUnitState unit = new()
        {
            unit_id = unitId,
            display_name = string.IsNullOrWhiteSpace(payload.UnitDisplayName)
                ? unitId.ToString()
                : payload.UnitDisplayName,
            faction_id = sourceUnit.faction_id,
            control_mode = payload.ControlMode == "" ? new StringName("ai") : payload.ControlMode,
            ai_brain_id = payload.AiBrainId,
            ai_state_id = payload.AiStateId,
        };
        unit.SetAnchorCoord(coord);
        unit.SetBodySizeCategory(
            payload.BodySizeCategory == "" ? new StringName("tiny") : payload.BodySizeCategory
        );
        unit.SetBaseCognitionKindTyped(payload.CognitionKind);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hpMax);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, Math.Max(payload.ArmorClass + BattleEquipmentRitualRules.RankQuotient(rank, scaling?.ArmorClassRankDivisor ?? 0), 1));
        unit.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, payload.AttackBonus + BattleEquipmentRitualRules.RankQuotient(rank, scaling?.AttackBonusRankDivisor ?? 0));
        unit.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, payload.BaseAttackBonus);
        unit.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, actionPoints);
        unit.SetCombatResources(hpMax, 0, 0, 0, actionPoints, movePoints);
        if (scaling != null)
        {
            unit.attribute_snapshot.SetValue("strength", scaling.Strength);
            unit.attribute_snapshot.SetValue("agility", scaling.Agility);
            unit.attribute_snapshot.SetValue("constitution", scaling.Constitution);
            unit.attribute_snapshot.SetValue("intelligence", scaling.Intelligence);
            unit.attribute_snapshot.SetValue("willpower", scaling.Willpower);
            unit.attribute_snapshot.SetValue("perception", scaling.Perception);
            unit.attribute_snapshot.SetValue("strength_modifier", AttributeSnapshot.CalculateScoreModifier(scaling.Strength));
            unit.attribute_snapshot.SetValue("agility_modifier", AttributeSnapshot.CalculateScoreModifier(scaling.Agility));
            unit.attribute_snapshot.SetValue("constitution_modifier", AttributeSnapshot.CalculateScoreModifier(scaling.Constitution));
            unit.attribute_snapshot.SetValue("intelligence_modifier", AttributeSnapshot.CalculateScoreModifier(scaling.Intelligence));
            unit.attribute_snapshot.SetValue("willpower_modifier", AttributeSnapshot.CalculateScoreModifier(scaling.Willpower));
            unit.attribute_snapshot.SetValue("perception_modifier", AttributeSnapshot.CalculateScoreModifier(scaling.Perception));
            unit.SetActionThresholdTyped(scaling.ActionThresholdTu);
            unit.SetActionProgressTyped(0);
            unit.attribute_snapshot.SetValue(AttributeService.ACTION_THRESHOLD, scaling.ActionThresholdTu);
            if (scaling.ResistanceDamageTag != "")
                unit.SetDamageResistanceTyped(scaling.ResistanceDamageTag, scaling.ResistanceKind);
        }
        foreach (StringName tag in payload.CreatureTypeTags ?? Array.Empty<StringName>())
            unit.AddCreatureTypeTagTyped(tag);
        foreach (StringName tag in payload.MovementTags ?? Array.Empty<StringName>())
            unit.AddMovementTagTyped(tag);
        foreach (StringName skillId in payload.KnownActiveSkillIds ?? Array.Empty<StringName>())
        {
            StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
            if (normalizedSkillId == "")
                continue;
            unit.AddKnownActiveSkill(normalizedSkillId);
            unit.SetKnownSkillLevelTyped(
                normalizedSkillId,
                normalizedSkillId == _runtime?.GetBasicAttackSkillId() ? 0 : 1,
                preserveZero: true
            );
        }
        WeaponDice naturalWeaponDice = BuildNaturalWeaponDice(payload.NaturalWeaponDamageDice);
        if (naturalWeaponDice != null && scaling != null)
            naturalWeaponDice.flat_bonus += BattleEquipmentRitualRules.RankQuotient(rank, scaling.WeaponDamageRankDivisor);
        if (
            naturalWeaponDice != null
            && payload.NaturalWeaponProfileTypeId != ""
            && payload.NaturalWeaponDamageTag != ""
        )
        {
            unit.SetNaturalWeaponProjectionTyped(
                payload.NaturalWeaponProfileTypeId,
                payload.NaturalWeaponDamageTag,
                Math.Max(payload.NaturalWeaponAttackRange, 1),
                naturalWeaponDice,
                payload.NaturalWeaponFamily == ""
                    ? new StringName("natural")
                    : payload.NaturalWeaponFamily
            );
        }
        unit.ai_blackboard.summoned = true;
        unit.ai_blackboard.temporary_unit = true;
        unit.ai_blackboard.summon_source_unit_id = sourceUnit.unit_id;
        unit.ai_blackboard.summon_source_equipment_instance_id =
            source?.SourceEquipmentInstanceId ?? "";
        unit.ai_blackboard.summon_binding_id = binding.BindingId;
        unit.ai_blackboard.summon_state_key = payload.StateKey;
        unit.ai_blackboard.summon_expires_at_tu = payload.DurationTu > 0
            ? Math.Max(state.timeline?.current_tu ?? 0, 0) + payload.DurationTu
            : -1;
        return unit;
    }

    private static WeaponDice BuildNaturalWeaponDice(DiceExpressionDefinition dice)
    {
        if (dice?.Terms == null || dice.Terms.Count == 0)
            return null;
        DiceExpressionTermDefinition term = dice.Terms[0];
        if (term == null || term.DiceCount <= 0 || term.DiceSides <= 0)
            return null;
        return new WeaponDice
        {
            dice_count = term.DiceCount,
            dice_sides = term.DiceSides,
            flat_bonus = dice.FlatBonus,
        };
    }

    private IEnumerable<Vector2I> CollectSummonSpawnCoords(
        BattleState state,
        BattleUnitState anchorUnit,
        int radius
    )
    {
        if (state == null || anchorUnit == null)
            yield break;
        int resolvedRadius = Math.Max(radius, 0);
        Vector2I anchor = anchorUnit.GetAnchorCoord();
        var coords = new List<Vector2I>();
        for (int y = anchor.Y - resolvedRadius; y <= anchor.Y + resolvedRadius; y++)
        {
            for (int x = anchor.X - resolvedRadius; x <= anchor.X + resolvedRadius; x++)
            {
                Vector2I coord = new(x, y);
                if (_runtime._grid_service.GetDistance(anchor, coord) <= resolvedRadius)
                    coords.Add(coord);
            }
        }
        coords.Sort(
            (left, right) =>
            {
                int leftDistance = _runtime._grid_service.GetDistance(anchor, left);
                int rightDistance = _runtime._grid_service.GetDistance(anchor, right);
                if (leftDistance != rightDistance)
                    return leftDistance.CompareTo(rightDistance);
                if (left.Y != right.Y)
                    return left.Y.CompareTo(right.Y);
                return left.X.CompareTo(right.X);
            }
        );
        foreach (Vector2I coord in coords)
            yield return coord;
    }

    private static void AddSummonedUnitToFactionList(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleUnitState summoned
    )
    {
        if (state == null || sourceUnit == null || summoned == null)
            return;
        if (state.ally_unit_ids.Contains(sourceUnit.unit_id))
        {
            if (!state.ally_unit_ids.Contains(summoned.unit_id))
                state.ally_unit_ids.Add(summoned.unit_id);
            return;
        }
        if (state.enemy_unit_ids.Contains(sourceUnit.unit_id))
        {
            if (!state.enemy_unit_ids.Contains(summoned.unit_id))
                state.enemy_unit_ids.Add(summoned.unit_id);
            return;
        }
        if (sourceUnit.faction_id == "player")
            state.ally_unit_ids.Add(summoned.unit_id);
        else
            state.enemy_unit_ids.Add(summoned.unit_id);
    }

    private static StringName BuildSummonedUnitId(
        BattleState state,
        StringName prefix,
        StringName sourceUnitId,
        StringName bindingId,
        StringName stateKey
    )
    {
        string baseId = string.Join(
            "_",
            SanitizeIdPart(prefix.ToString()),
            SanitizeIdPart(sourceUnitId.ToString()),
            SanitizeIdPart(bindingId.ToString()),
            SanitizeIdPart(stateKey.ToString())
        );
        for (int suffix = 1; suffix < 10000; suffix++)
        {
            StringName candidate = new($"{baseId}_{suffix}");
            if (state?.GetUnit(candidate) == null)
                return candidate;
        }
        return new StringName($"{baseId}_{Guid.NewGuid():N}");
    }

    private static string SanitizeIdPart(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "summon";
        char[] chars = value.ToCharArray();
        for (int index = 0; index < chars.Length; index++)
        {
            char c = chars[index];
            if (!char.IsLetterOrDigit(c) && c != '_')
                chars[index] = '_';
        }
        return new string(chars);
    }

    internal int CountLivingSummonedUnits(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleEquipmentAbilitySourceReadView source,
        StringName bindingId,
        StringName stateKey,
        BattleUnitState radiusSubject = null,
        int radius = -1
    ) => CollectLivingSummonedUnits(
        state,
        sourceUnit,
        source,
        bindingId,
        stateKey,
        radiusSubject,
        radius
    ).Count;

    private List<BattleUnitState> CollectLivingSummonedUnits(
        BattleState state,
        BattleUnitState sourceUnit,
        BattleEquipmentAbilitySourceReadView source,
        StringName bindingId,
        StringName stateKey,
        BattleUnitState radiusSubject = null,
        int radius = -1
    )
    {
        var result = new List<BattleUnitState>();
        if (state == null || sourceUnit == null)
            return result;
        StringName sourceEquipmentInstanceId = source?.SourceEquipmentInstanceId ?? "";
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            if (
                !EquipmentAbilitySharedFacts.SummonedUnitMatches(
                    unit,
                    sourceUnit.unit_id,
                    sourceEquipmentInstanceId,
                    bindingId,
                    stateKey
                )
            )
            {
                continue;
            }
            if (
                radiusSubject != null
                && radius >= 0
                && DistanceBetweenUnits(unit, radiusSubject) > radius
            )
            {
                continue;
            }
            result.Add(unit);
        }
        return result;
    }

    private int DistanceBetweenUnits(BattleUnitState first, BattleUnitState second)
    {
        if (first == null || second == null)
            return 999999;
        int best = 999999;
        foreach (Vector2I firstCoord in first.GetOccupiedCoordsTyped())
        {
            foreach (Vector2I secondCoord in second.GetOccupiedCoordsTyped())
                best = Math.Min(best, _runtime._grid_service.GetDistance(firstCoord, secondCoord));
        }
        return best;
    }

    private void SortSummonsForConsumption(
        List<BattleUnitState> summons,
        BattleUnitState targetUnit
    )
    {
        if (summons == null)
            return;
        summons.Sort(
            (left, right) =>
            {
                int leftDistance = targetUnit != null ? DistanceBetweenUnits(left, targetUnit) : 0;
                int rightDistance = targetUnit != null ? DistanceBetweenUnits(right, targetUnit) : 0;
                if (leftDistance != rightDistance)
                    return leftDistance.CompareTo(rightDistance);
                return string.CompareOrdinal(left?.unit_id.ToString(), right?.unit_id.ToString());
            }
        );
    }
}
