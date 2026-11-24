using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentRangedRuntimeService : IBattleEquipmentRangedRuntime
{
    private static readonly StringName Empty = "";
    private static readonly StringName NightTag = "night";
    private static readonly StringName EchoSkillId = "equipment_ranged_first_hit_bonus";
    private static readonly StringName MarkSkillId = "equipment_ranged_mark_bonus";
    private static readonly StringName VolleySkillId = "equipment_ranged_volley";

    private IBattleEquipmentRangedRuntimePort _runtime;
    private BattleEquipmentAbilityRuntimeService _abilityRuntime;
    private BattleDamageResolver _damageResolver;
    private ulong _nextCommandSequence;

    internal void Setup(
        IBattleEquipmentRangedRuntimePort runtime,
        BattleEquipmentAbilityRuntimeService abilityRuntime,
        BattleDamageResolver damageResolver
    )
    {
        _runtime = runtime;
        _abilityRuntime = abilityRuntime;
        _damageResolver = damageResolver;
    }

    internal void DisposeRuntime()
    {
        _damageResolver = null;
        _abilityRuntime = null;
        _runtime = null;
        _nextCommandSequence = 0;
    }

    internal IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
        CollectAugmentOptions(
            BattleUnitState source,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects,
            BattleUnitState anchor = null
        )
    {
        var result = new List<BattleEquipmentRangedAugmentOptionSnapshot>();
        if (!QualifiesNormalRangedCommand(source, skill, effects))
            return result;

        bool enhanced = IsEnhanced(source);
        CollectBurstOptions(source, effects, anchor, result);
        var selected = new Dictionary<StringName, BattleEquipmentRangedModifierSource>();
        foreach (BattleEquipmentRangedModifierSource candidate in CollectSources(source))
        {
            EquipmentRangedModifierDefinition modifier = candidate.Modifier;
            if (modifier?.ModifierId == "" || modifier.VolleyUsesPerBattle <= 0)
                continue;
            if (
                !selected.TryGetValue(modifier.ModifierId, out BattleEquipmentRangedModifierSource current)
                || CompareSource(candidate, current) < 0
            )
            {
                selected[modifier.ModifierId] = candidate;
            }
        }

        foreach (BattleEquipmentRangedModifierSource sourceModifier in selected.Values)
        {
            EquipmentRangedModifierDefinition modifier = sourceModifier.Modifier;
            source.EquipmentRangedRuntimeState.TryGet(
                sourceModifier.VolleyStateKey,
                out BattleEquipmentRangedSourceRuntimeState state
            );
            int remaining = Math.Max(
                modifier.VolleyUsesPerBattle
                    - (state?.VolleyUses ?? 0)
                    - (state?.VolleyReservations ?? 0),
                0
            );
            result.Add(
                new BattleEquipmentRangedAugmentOptionSnapshot
                {
                    ModifierId = modifier.ModifierId,
                    Available = remaining > 0,
                    UnavailableReason = remaining > 0 ? "" : $"本场{ResolveVolleyDisplayLabel(modifier)}次数已耗尽。",
                    RemainingUses = remaining,
                    MainDirectDamageMultiplierPercent =
                        Math.Max(modifier.MainDirectDamageMultiplierPercent, 100),
                    FirstHitBonusDice = modifier.FirstHitBonusDice,
                    FocusDice = modifier.FocusDice,
                    EnhancedFocusDice = modifier.EnhancedFocusDice,
                    ScatterDice = modifier.ScatterDice,
                    EnhancedScatterDice = modifier.EnhancedScatterDice,
                    ScatterRadius = Math.Max(modifier.ScatterRadius, 0),
                    AdditionalTargetLimit = Math.Max(
                        modifier.ScatterAdditionalTargetLimit,
                        0
                    ),
                    Enhanced = enhanced,
                }
            );
        }
        result.Sort(
            static (left, right) => string.CompareOrdinal(
                left.ModifierId.ToString(),
                right.ModifierId.ToString()
            )
        );
        return result;
    }

    internal bool CanSelectScatterAdditionalTarget(
        BattleUnitState source,
        BattleUnitState anchor,
        BattleUnitState candidate,
        IReadOnlyCollection<StringName> selectedIds,
        int radius
    )
    {
        if (
            source?.IsAlive() != true
            || anchor?.IsAlive() != true
            || candidate?.IsAlive() != true
            || candidate.unit_id == anchor.unit_id
            || candidate.faction_id == source.faction_id
            || candidate.faction_id != anchor.faction_id
            || selectedIds?.Contains(candidate.unit_id) == true
            || _runtime?.GetState() == null
            || _runtime.GetGridService() == null
            || !BattleObservationRules.CanTarget(
                _runtime.GetState(),
                _runtime.GetGridService(),
                source,
                candidate
            )
        )
        {
            return false;
        }
        return _runtime.GetGridService().GetDistanceBetweenUnits(anchor, candidate)
                <= Math.Max(radius, 0)
            && BattleSkillLineOfSightRules.HasClearTargetLine(
                _runtime.GetState(),
                _runtime.GetGridService(),
                anchor,
                candidate
            );
    }

    internal IReadOnlyList<BattleEquipmentRangedMarkView>
        CollectMarksForTarget(BattleUnitState target)
    {
        var result = new List<BattleEquipmentRangedMarkView>();
        BattleState state = _runtime?.GetState();
        int now = state?.timeline?.current_tu ?? 0;
        if (target == null || state == null)
            return result;
        foreach (BattleState.BattleUnitEntry entry in state.GetUnitEntriesTyped())
        {
            BattleUnitState source = entry.Unit;
            if (source?.IsAlive() != true)
                continue;
            IReadOnlyList<BattleEquipmentRangedModifierSource> activeSources =
                CollectSources(source);
            int flatBonus = 0;
            foreach (BattleEquipmentRangedModifierSource active in activeSources)
                flatBonus = Math.Max(flatBonus, active.Modifier?.MarkDamageFlatBonus ?? 0);
            foreach (BattleEquipmentRangedModifierSource active in activeSources)
            {
                if (active.Modifier?.MarkBonusDice == null
                    || !source.EquipmentRangedRuntimeState.TryGet(
                        active.StableStateKey,
                        out BattleEquipmentRangedSourceRuntimeState mark)
                    || mark.MarkTargetUnitId != target.unit_id
                    || mark.MarkExpiresAtTu <= now)
                    continue;
                result.Add(new BattleEquipmentRangedMarkView(
                    source.unit_id,
                    target.unit_id,
                    mark.MarkExpiresAtTu,
                    Math.Max(mark.MarkExpiresAtTu - now, 0),
                    active.Modifier.MarkBonusDice,
                    flatBonus,
                    active.Modifier.MarkDamageTag,
                    ResolveMarkDisplayLabel(active.Modifier)
                ));
            }
        }
        result.Sort(static (left, right) =>
        {
            int sourceOrder = string.CompareOrdinal(
                left.SourceUnitId.ToString(), right.SourceUnitId.ToString());
            if (sourceOrder != 0)
                return sourceOrder;
            int expiryOrder = left.ExpiresAtTu.CompareTo(right.ExpiresAtTu);
            return expiryOrder != 0
                ? expiryOrder
                : string.CompareOrdinal(left.DamageTag.ToString(), right.DamageTag.ToString());
        });
        return result.AsReadOnly();
    }

    internal void ReconcileActiveSources(BattleUnitState source)
    {
        if (source?.EquipmentRangedRuntimeState == null)
            return;
        var activeKeys = new HashSet<StringName>();
        foreach (BattleEquipmentRangedModifierSource active in CollectSources(source))
            activeKeys.Add(active.StableStateKey);
        foreach (KeyValuePair<StringName, BattleEquipmentRangedSourceRuntimeState> entry in source.EquipmentRangedRuntimeState.Sources)
        {
            if (activeKeys.Contains(entry.Key) || entry.Value == null)
                continue;
            entry.Value.MarkTargetUnitId = "";
            entry.Value.MarkExpiresAtTu = 0;
        }
    }

    internal bool BeginCommand(
        BattleUnitState source,
        BattleCommand command,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleEventBatch batch,
        bool preview = false
    )
    {
        if (source == null || command == null || source.EquipmentRangedCommandState != null)
            return false;
        IReadOnlyList<BattleEquipmentRangedModifierSource> sources = CollectSources(source);
        bool qualified = QualifiesNormalRangedCommand(source, skill, effects);
        if (!qualified && command.GetEquipmentRangedAugmentMode() != BattleEquipmentRangedAugmentMode.None)
            return false;

        StringName anchorId = command.target_unit_id;
        if (anchorId == "" && command.TargetUnitIdsTyped.Count > 0)
            anchorId = command.TargetUnitIdsTyped[0];
        BattleWeaponProjectionValues weapon = source.GetWeaponProjectionReadViewTyped().Values;
        var state = new BattleEquipmentRangedCommandState
        {
            CommandSequence = preview ? 0UL : ++_nextCommandSequence,
            SkillId = skill?.SkillId ?? Empty,
            Qualified = qualified,
            Sources = sources,
            AugmentMode = command.GetEquipmentRangedAugmentMode(),
            AugmentModifierId = command.GetEquipmentRangedAugmentModifierId(),
            AnchorTargetUnitId = anchorId,
            EventBatch = batch,
            PreviewOnly = preview,
            WeaponProfileKind = weapon.ProfileKind,
            WeaponItemId = weapon.ItemId,
            WeaponInstanceId = weapon.InstanceId,
            WeaponProfileTypeId = weapon.ProfileTypeId,
            WeaponDiceCount = BurstWeaponDice(weapon).DiceCount,
            WeaponDiceSides = BurstWeaponDice(weapon).DiceSides,
            HasWeaponDamageEffect = HasWeaponDamage(effects),
        };
        state.SetScatterTargets(command.GetEquipmentRangedAugmentTargetUnitIds());
        state.SetMarksAtCommandStart(CaptureMarksAtCommandStart(source, sources));

        if (
            !ValidateAugmentSelection(source, state, out _)
            || (!preview
                && state.AugmentMode != BattleEquipmentRangedAugmentMode.None
                && !TryReserveVolley(source, state))
        )
        {
            return false;
        }
        source.EquipmentRangedCommandState = state;
        return true;
    }

    internal void MarkTransferredToPending(BattleUnitState source, SkillCostTransaction transaction)
    {
        BattleEquipmentRangedCommandState state = source?.EquipmentRangedCommandState;
        if (state == null || transaction == null)
            return;
        state.TransferredToPendingCast = true;
        transaction.EquipmentRangedCommandState = state.Clone();
    }

    internal void ResumePendingCommand(
        BattleUnitState source,
        BattleEquipmentRangedCommandState state,
        BattleEventBatch batch
    )
    {
        if (source == null)
            return;
        BattleEquipmentRangedCommandState clone = state?.Clone();
        if (clone != null)
        {
            clone.TransferredToPendingCast = false;
            clone.EventBatch = batch;
        }
        source.EquipmentRangedCommandState = clone;
    }

    internal void CancelPendingCommand(
        BattleUnitState source,
        BattleEquipmentRangedCommandState state
    )
    {
        ReleaseReservation(source, state);
        if (state?.Qualified == true)
            BattleEquipmentCommandSupportRules.ClearPrecisionOnCommandCompleted(_runtime?.GetState(), source);
    }

    internal void CompleteCommand(BattleUnitState source)
    {
        BattleEquipmentRangedCommandState command = source?.EquipmentRangedCommandState;
        if (command == null)
            return;
        if (command.PreviewOnly)
        {
            if (command.Qualified)
                BattleEquipmentCommandSupportRules.ClearPrecisionOnCommandCompleted(_runtime?.GetState(), source);
            source.EquipmentRangedCommandState = null;
            return;
        }
        if (command.TransferredToPendingCast)
        {
            source.EquipmentRangedCommandState = null;
            return;
        }
        try
        {
            if (!command.Qualified)
                return;
            command.ResolutionCompleted = true;
            if (source.IsAlive() && WeaponSourceStillValid(source, command))
            {
                CreateMarksAfterCommand(source, command);
                ResolveVolleyAfterCommand(source, command);
            }
        }
        finally
        {
            ReleaseReservation(source, command);
            if (command.Qualified)
                BattleEquipmentCommandSupportRules.ClearPrecisionOnCommandCompleted(_runtime?.GetState(), source);
            source.EquipmentRangedCommandState = null;
        }
    }

    internal void SealCommand(BattleUnitState source)
    {
        BattleEquipmentRangedCommandState command = source?.EquipmentRangedCommandState;
        if (command == null)
            return;
        if (command.PreviewOnly || command.TransferredToPendingCast)
        {
            CompleteCommand(source);
            return;
        }
        command.AwaitingPostReactionCompletion = true;
    }

    internal void CompleteReadyCommands(BattleEventBatch batch)
    {
        BattleState state = _runtime?.GetState();
        if (state == null)
            return;
        foreach (BattleState.BattleUnitEntry entry in state.GetUnitEntriesTyped())
        {
            BattleUnitState source = entry.Unit;
            if (source?.EquipmentRangedCommandState?.AwaitingPostReactionCompletion != true)
                continue;
            source.EquipmentRangedCommandState.EventBatch = batch;
            CompleteCommand(source);
        }
    }

    internal void ApplyPreview(
        BattleUnitState source,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattlePreview preview
    )
    {
        BattleEquipmentRangedCommandState command = source?.EquipmentRangedCommandState;
        if (command?.PreviewOnly != true || !command.Qualified || preview?.allowed != true)
            return;
        if (preview.TargetUnitIdsTyped.Count == 0
            && preview.RandomChainImpactCandidateUnitIdsTyped.Count == 0)
            return;

        BattleSkillDamagePreview current = preview.DamagePreviewTyped
            ?? new BattleSkillDamagePreview(false, 0, 0, Array.Empty<BattleDamageEffectRange>());
        int multiplierPercent = 100;
        foreach (BattleEquipmentRangedModifierSource modifierSource in command.Sources)
        {
            if (IsSourceActive(source, modifierSource))
                multiplierPercent = Math.Max(multiplierPercent,
                    modifierSource.Modifier?.MainDirectDamageMultiplierPercent ?? 100);
        }
        int minimum = current.MinDamage;
        int maximum = current.MaxDamage;
        StringName[] originalTargetIds = preview.TargetUnitIdsTyped.Distinct().ToArray();
        foreach (BattleDamageEffectRange range in current.DamageRanges ?? Array.Empty<BattleDamageEffectRange>())
        {
            CombatEffectDefinition effect = range.EffectIndex >= 0
                && range.EffectIndex < (effects?.Count ?? 0)
                    ? effects[range.EffectIndex]
                    : null;
            double existingMultiplier = Math.Max(effect?.PreResistanceDamageMultiplier ?? 1.0, 0.0);
            int nativeMinimum = checked(range.Power + range.SkillDiceRange.MinDamage
                + range.WeaponDiceRange.MinDamage);
            int nativeMaximum = checked(range.Power + range.SkillDiceRange.MaxDamage
                + range.WeaponDiceRange.MaxDamage);
            minimum = checked(minimum
                + ApplyPreviewMultiplier(nativeMinimum, existingMultiplier * multiplierPercent / 100.0)
                - ApplyPreviewMultiplier(nativeMinimum, existingMultiplier));
            maximum = checked(maximum
                + ApplyPreviewMultiplier(nativeMaximum, existingMultiplier * multiplierPercent / 100.0)
                - ApplyPreviewMultiplier(nativeMaximum, existingMultiplier));
        }
        int originalTargetCount = Math.Max(originalTargetIds.Length, 1);
        BattleEquipmentRangedModifierSource firstHit = ResolveBestFirstHitBonusSource(source, command);
        AddDiceRange(firstHit?.Modifier?.FirstHitBonusDice, originalTargetCount, ref minimum, ref maximum);

        BattleEquipmentRangedModifierSource selected = ResolveSelectedAugmentSource(source, command);
        if (selected?.Modifier != null && command.AugmentMode != BattleEquipmentRangedAugmentMode.None)
        {
            bool enhanced = IsEnhanced(source);
            DiceExpressionDefinition volleyDice = command.AugmentMode switch
            {
                BattleEquipmentRangedAugmentMode.Focus when enhanced =>
                    selected.Modifier.EnhancedFocusDice ?? selected.Modifier.FocusDice,
                BattleEquipmentRangedAugmentMode.Focus => selected.Modifier.FocusDice,
                BattleEquipmentRangedAugmentMode.Scatter when enhanced =>
                    selected.Modifier.EnhancedScatterDice ?? selected.Modifier.ScatterDice,
                _ => selected.Modifier.ScatterDice,
            };
            int volleyTargets = command.AugmentMode == BattleEquipmentRangedAugmentMode.Focus
                ? 1
                : 1 + command.ScatterTargetUnitIds.Count;
            AddDiceRange(volleyDice, volleyTargets, ref minimum, ref maximum);
            foreach (StringName targetId in command.ScatterTargetUnitIds)
            {
                if (!preview.ContainsTargetUnitId(targetId))
                    preview.AddTargetUnitId(targetId);
            }
        }
        preview.SetDamagePreview(new BattleSkillDamagePreview(
            current.HasDamage || minimum > 0 || maximum > 0,
            minimum,
            maximum,
            current.DamageRanges ?? Array.Empty<BattleDamageEffectRange>()
        ));
        preview.SetEquipmentRangedDamagePreview(BuildCanonicalSupplementPreview(
            source,
            command,
            effects,
            originalTargetIds,
            preview
        ));
    }

    internal void HandleUnitDefeated(BattleUnitState defeated)
    {
        BattleState state = _runtime?.GetState();
        if (defeated == null || state == null)
            return;
        foreach (BattleState.BattleUnitEntry entry in state.GetUnitEntriesTyped())
        {
            BattleUnitState source = entry.Unit;
            if (source == null)
                continue;
            if (source.unit_id == defeated.unit_id)
            {
                ReleaseReservation(source, source.EquipmentRangedCommandState);
                source.EquipmentRangedCommandState = null;
            }
            foreach (KeyValuePair<StringName, BattleEquipmentRangedSourceRuntimeState> pair in source.EquipmentRangedRuntimeState.Sources)
            {
                if (pair.Value != null
                    && (source.unit_id == defeated.unit_id
                        || pair.Value.MarkTargetUnitId == defeated.unit_id))
                {
                    pair.Value.MarkTargetUnitId = "";
                    pair.Value.MarkExpiresAtTu = 0;
                }
            }
        }
    }

    int IBattleEquipmentRangedRuntime.ResolveMainDirectDamageMultiplierPercent(
        BattleUnitState source,
        BattleUnitState target,
        DamageResolutionContext context
    )
    {
        BattleEquipmentRangedCommandState command = source?.EquipmentRangedCommandState;
        if (
            !IsQualifiedMainDirect(command, context)
            || source?.IsAlive() != true
            || !IsEnemyTargetIncludingDefeated(source, target)
            || !WeaponSourceStillValid(source, command)
        )
            return 100;
        int result = 100;
        foreach (BattleEquipmentRangedModifierSource modifierSource in command.Sources)
        {
            if (!IsSourceActive(source, modifierSource))
                continue;
            result = Math.Max(
                result,
                modifierSource.Modifier?.MainDirectDamageMultiplierPercent ?? 100
            );
        }
        return Math.Max(result, 100);
    }

    AttackEffectResolutionResult
        IBattleEquipmentRangedRuntime.ResolveAfterMainDirectDamage(
            BattleUnitState source,
            BattleUnitState target,
            IReadOnlyList<CombatEffectDefinition> effects,
            DamageResolutionContext context,
            AttackEffectResolutionResult parentResult,
            Vector2I targetCoordAtResolutionStart
        )
    {
        BattleEquipmentRangedCommandState command = source?.EquipmentRangedCommandState;
        if (
            !IsQualifiedMainDirect(command, context)
            || source?.IsAlive() != true
            || !WeaponSourceStillValid(source, command)
            || target == null
            || !IsEnemyTargetIncludingDefeated(source, target)
            || !HasDamageEffect(effects)
            || (context.HasAttackCheck && !context.AttackSuccess)
            || (!context.HasAttackCheck && !parentResult.Applied)
        )
        {
            return parentResult;
        }

        command.ResolutionStarted = true;
        command.EventBatch = context.DamageApplicationHookBatch ?? command.EventBatch;
        command.RecordHit(target, targetCoordAtResolutionStart);

        CombatEffectDefinition parentDamageEffect = FirstDamageEffect(effects);
        BattleEquipmentRangedMarkSnapshot mark = ResolveConsumableMark(
            source,
            target,
            command,
            context
        );
        if (mark != null)
        {
            EquipmentRangedModifierDefinition modifier = mark.Source.Modifier;
            CombatEffectDefinition markEffect = BuildDiceDamageEffect(
                modifier.MarkBonusDice,
                modifier.MarkDamageTag,
                ResolveMarkFlatBonus(source, command)
            ).WithPreResistanceDamageMultiplier(
                Math.Max(parentDamageEffect?.PreResistanceDamageMultiplier ?? 1.0, 0.0)
            );
            AttackEffectResolutionResult markResult = ResolveSupplement(
                source,
                target,
                markEffect,
                context,
                MarkSkillId,
                BattleDamageMultiplierPolicy.Normal
            );
            parentResult = MergeDamage(parentResult, markResult);
            CommitMarkConsumption(source, target, command, mark);
        }

        if (command.TryCommitFirstHitBonus(target.unit_id))
        {
            BattleEquipmentRangedModifierSource bonusSource =
                ResolveBestFirstHitBonusSource(source, command);
            if (bonusSource?.Modifier?.FirstHitBonusDice != null)
            {
                AttackEffectResolutionResult bonusResult = ResolveSupplement(
                    source,
                    target,
                    BuildDiceDamageEffect(
                        bonusSource.Modifier.FirstHitBonusDice,
                        bonusSource.Modifier.BonusDamageTag,
                        0
                    ),
                    context,
                    EchoSkillId,
                    BattleDamageMultiplierPolicy.FixedEquipmentSupplement
                );
                parentResult = MergeDamage(parentResult, bonusResult);
            }
        }
        return parentResult;
    }

    private IReadOnlyList<BattleEquipmentRangedModifierSource> CollectSources(
        BattleUnitState source
    )
    {
        var result = new List<BattleEquipmentRangedModifierSource>();
        if (source == null || _abilityRuntime == null)
            return result;
        foreach (
            BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active
            in _abilityRuntime.CollectActiveBindings(source)
        )
        {
            foreach (
                EquipmentRangedModifierDefinition modifier in
                    active.Binding?.GetProfiles<EquipmentRangedModifierDefinition>()
                    ?? Array.Empty<EquipmentRangedModifierDefinition>()
            )
            {
                if (modifier?.ModifierId == "")
                    continue;
                result.Add(
                    new BattleEquipmentRangedModifierSource(
                        modifier,
                        active.Binding.BindingId,
                        active.Source.SourceEquipmentInstanceId,
                        active.Source.EffectiveInstanceKey
                    )
                );
            }
        }
        result.Sort(CompareSource);
        return result.AsReadOnly();
    }

    private bool QualifiesNormalRangedCommand(
        BattleUnitState source,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        if (source?.IsAlive() != true || skill?.CombatProfile == null)
            return false;
        BattleUnitWeaponProjectionReadView weapon = source.GetWeaponProjectionReadViewTyped();
        if (
            !weapon.OwnerPresent
            || weapon.Values.AttackRange <= 0
            || weapon.Values.RangeType != "ranged"
        )
        {
            return false;
        }
        bool validWeaponSource = weapon.Values.ProfileKind
                == BattleUnitState.ToStringName(BattleWeaponProfileKind.Natural)
            || (
                weapon.Values.ProfileKind
                    == BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped)
                && weapon.Values.ItemId != ""
                && _abilityRuntime?.ResolveItemDef(weapon.Values.ItemId)?.IsWeapon() == true
                && _abilityRuntime.ResolveItemDef(weapon.Values.ItemId).GetWeaponRangeType()
                    == "ranged"
            );
        return validWeaponSource
            && BattleAttackDeliveryRules.Resolve(skill, effects, source)
                == BattleAttackDeliveryKind.RangedWeapon;
    }

    private static bool WeaponSourceStillValid(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        if (source == null || command == null)
            return false;
        BattleUnitWeaponProjectionReadView projection = source.GetWeaponProjectionReadViewTyped();
        if (
            !projection.OwnerPresent
            || projection.Values.AttackRange <= 0
            || projection.Values.RangeType != "ranged"
            || projection.Values.ProfileKind != command.WeaponProfileKind
            || projection.Values.ProfileTypeId != command.WeaponProfileTypeId
        )
        {
            return false;
        }
        if (
            command.WeaponProfileKind
            == BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped)
        )
        {
            return projection.Values.ItemId == command.WeaponItemId
                && projection.Values.InstanceId == command.WeaponInstanceId;
        }
        return command.WeaponProfileKind
            == BattleUnitState.ToStringName(BattleWeaponProfileKind.Natural);
    }

    private bool TryReserveVolley(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        if (!ValidateAugmentSelection(source, command, out BattleEquipmentRangedModifierSource selected))
            return false;
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Burst)
            return TryReserveBurst(source, command, selected);
        BattleEquipmentRangedSourceRuntimeState state =
            source.EquipmentRangedRuntimeState.GetOrCreate(selected.VolleyStateKey);
        if (
            state.VolleyUses + state.VolleyReservations
            >= selected.Modifier.VolleyUsesPerBattle
        )
        {
            return false;
        }
        state.VolleyReservations++;
        command.ReservationHeld = true;
        command.ReservedSourceStateKey = selected.VolleyStateKey;
        return true;
    }

    private bool ValidateAugmentSelection(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command,
        out BattleEquipmentRangedModifierSource selected
    )
    {
        selected = null;
        if (command == null)
            return false;
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.None)
            return command.AugmentModifierId == "" && command.ScatterTargetUnitIds.Count == 0;
        selected = ResolveSelectedAugmentSource(source, command);
        if (selected?.Modifier == null || command.AnchorTargetUnitId == "")
            return false;
        if (!_runtime.GetState().TryGetUnitTyped(command.AnchorTargetUnitId, out BattleUnitState anchor)
            || !IsLegalEnemy(source, anchor))
            return false;
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Focus)
            return command.ScatterTargetUnitIds.Count == 0 && HasAvailableVolleyUse(source, selected);
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Burst)
            return ValidateBurstSelection(source, command, selected);
        if (command.AugmentMode != BattleEquipmentRangedAugmentMode.Scatter
            || command.ScatterTargetUnitIds.Count > Math.Max(selected.Modifier.ScatterAdditionalTargetLimit, 0))
            return false;
        var selectedIds = new List<StringName>();
        foreach (StringName targetId in command.ScatterTargetUnitIds)
        {
            if (!_runtime.GetState().TryGetUnitTyped(targetId, out BattleUnitState candidate)
                || !CanSelectScatterAdditionalTarget(source, anchor, candidate, selectedIds,
                    selected.Modifier.ScatterRadius))
                return false;
            selectedIds.Add(targetId);
        }
        return HasAvailableVolleyUse(source, selected);
    }

    private static bool HasAvailableVolleyUse(
        BattleUnitState source,
        BattleEquipmentRangedModifierSource selected
    )
    {
        source.EquipmentRangedRuntimeState.TryGet(selected.VolleyStateKey,
            out BattleEquipmentRangedSourceRuntimeState state);
        return (state?.VolleyUses ?? 0) + (state?.VolleyReservations ?? 0)
            < selected.Modifier.VolleyUsesPerBattle;
    }

    private void ResolveVolleyAfterCommand(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Burst) return;
        if (
            !command.ReservationHeld
            || command.AnchorTargetUnitId == ""
            || !command.HitTarget(command.AnchorTargetUnitId)
            || command.AnchorFirstHitCoord == null
        )
        {
            return;
        }
        BattleEquipmentRangedModifierSource selected = ResolveSelectedAugmentSource(
            source,
            command
        );
        if (
            selected?.Modifier == null
            || selected.VolleyStateKey != command.ReservedSourceStateKey
            || !IsSourceActive(source, selected)
        )
        {
            return;
        }

        var targets = new List<BattleUnitState>();
        BattleState state = _runtime?.GetState();
        if (state == null)
            return;
        state.TryGetUnitTyped(command.AnchorTargetUnitId, out BattleUnitState anchor);
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Focus)
        {
            if (IsLegalEnemy(source, anchor))
                targets.Add(anchor);
        }
        else if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Scatter)
        {
            AddValidScatterTarget(source, command, selected.Modifier, anchor, targets);
            foreach (StringName targetId in command.ScatterTargetUnitIds)
            {
                if (state.TryGetUnitTyped(targetId, out BattleUnitState target))
                    AddValidScatterTarget(source, command, selected.Modifier, target, targets);
            }
        }
        if (targets.Count == 0)
            return;

        BattleEquipmentRangedSourceRuntimeState usage =
            source.EquipmentRangedRuntimeState.GetOrCreate(selected.VolleyStateKey);
        usage.VolleyReservations = Math.Max(usage.VolleyReservations - 1, 0);
        usage.VolleyUses++;
        command.ReservationHeld = false;
        bool enhanced = IsEnhanced(source);
        DiceExpressionDefinition dice = command.AugmentMode switch
        {
            BattleEquipmentRangedAugmentMode.Focus when enhanced =>
                selected.Modifier.EnhancedFocusDice ?? selected.Modifier.FocusDice,
            BattleEquipmentRangedAugmentMode.Focus => selected.Modifier.FocusDice,
            BattleEquipmentRangedAugmentMode.Scatter when enhanced =>
                selected.Modifier.EnhancedScatterDice ?? selected.Modifier.ScatterDice,
            _ => selected.Modifier.ScatterDice,
        };
        foreach (BattleUnitState target in targets)
        {
            if (!source.IsAlive())
                break;
            bool wasAlive = target.IsAlive();
            _ = ResolveSupplement(
                source,
                target,
                BuildDiceDamageEffect(dice, selected.Modifier.BonusDamageTag, 0),
                DamageResolutionContext
                    .ForSkill(VolleySkillId)
                    .WithBattleState(state)
                    .WithDamageApplicationHookContext(
                        command.EventBatch,
                        BattleEffectOrigin.EquipmentAbility()
                    ),
                VolleySkillId,
                BattleDamageMultiplierPolicy.FixedEquipmentSupplement
            );
            if (wasAlive && !target.IsAlive())
            {
                _runtime.HandleUnitDefeatedByRuntimeEffect(
                    target,
                    source,
                    command.EventBatch,
                    $"{target.display_name} 被{ResolveVolleyDisplayLabel(selected.Modifier)}击倒。",
                    new BattleDefeatHandlingOptions(
                        recordEnemyDefeatedAchievement: true,
                        killProvenance: BattleKillProvenance.None
                    )
                );
            }
        }
    }

    private void AddValidScatterTarget(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command,
        EquipmentRangedModifierDefinition modifier,
        BattleUnitState target,
        List<BattleUnitState> result
    )
    {
        if (
            !IsLegalEnemy(source, target)
            || !BattleObservationRules.CanTarget(
                _runtime?.GetState(),
                _runtime?.GetGridService(),
                source,
                target
            )
            || result.Exists(value => value.unit_id == target.unit_id)
            || BattleGridDistanceService.GetDistanceFromUnitToCoord(
                target,
                command.AnchorFirstHitCoord.Value
            ) > Math.Max(modifier.ScatterRadius, 0)
            || !BattleSkillLineOfSightRules.HasClearLineFromCellToUnit(
                _runtime?.GetState(),
                _runtime?.GetGridService(),
                new BattleUnitReadView(source),
                command.AnchorFirstHitCoord.Value,
                new BattleUnitReadView(target)
            )
        )
        {
            return;
        }
        result.Add(target);
    }

    private void CreateMarksAfterCommand(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        int now = _runtime?.GetState()?.timeline?.current_tu ?? 0;
        BattleUnitState target = ResolveMarkCreationTarget(source, command);
        if (target == null)
            return;
        foreach (BattleEquipmentRangedModifierSource modifierSource in command.Sources)
        {
            EquipmentRangedModifierDefinition modifier = modifierSource.Modifier;
            if (
                modifier?.MarkBonusDice == null
                || modifier.MarkDurationTu <= 0
                || modifier.MarkCooldownTu <= 0
                || !IsSourceActive(source, modifierSource)
            )
            {
                continue;
            }
            BattleEquipmentRangedSourceRuntimeState runtimeState =
                source.EquipmentRangedRuntimeState.GetOrCreate(modifierSource.StableStateKey);
            if (runtimeState.MarkCooldownUntilTu > now)
                continue;
            runtimeState.MarkTargetUnitId = target.unit_id;
            runtimeState.MarkExpiresAtTu = checked(now + modifier.MarkDurationTu);
            runtimeState.MarkCooldownUntilTu = checked(now + modifier.MarkCooldownTu);
            command.EventBatch?.AddLogLine(
                $"{target.display_name} 被{ResolveMarkDisplayLabel(modifier)}锁定，持续 {modifier.MarkDurationTu} TU。"
            );
            _runtime?.AppendChangedUnitId(command.EventBatch, target.unit_id);
        }
    }

    private BattleUnitState ResolveMarkCreationTarget(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        BattleState state = _runtime?.GetState();
        if (state == null)
            return null;
        if (
            command.AnchorTargetUnitId != ""
            && command.HitTarget(command.AnchorTargetUnitId)
            && state.TryGetUnitTyped(command.AnchorTargetUnitId, out BattleUnitState anchor)
            && IsLegalEnemy(source, anchor)
        )
        {
            return anchor;
        }
        foreach (StringName targetId in command.HitTargetOrder)
        {
            if (
                state.TryGetUnitTyped(targetId, out BattleUnitState target)
                && IsLegalEnemy(source, target)
            )
            {
                return target;
            }
        }
        return null;
    }

    private IReadOnlyList<BattleEquipmentRangedMarkSnapshot> CaptureMarksAtCommandStart(
        BattleUnitState source,
        IReadOnlyList<BattleEquipmentRangedModifierSource> sources
    )
    {
        var result = new List<BattleEquipmentRangedMarkSnapshot>();
        int now = _runtime?.GetState()?.timeline?.current_tu ?? 0;
        foreach (BattleEquipmentRangedModifierSource modifierSource in sources)
        {
            if (modifierSource.Modifier?.MarkBonusDice == null)
                continue;
            if (
                source.EquipmentRangedRuntimeState.TryGet(
                    modifierSource.StableStateKey,
                    out BattleEquipmentRangedSourceRuntimeState state
                )
                && state.MarkTargetUnitId != ""
                && state.MarkExpiresAtTu > now
            )
            {
                result.Add(
                    new BattleEquipmentRangedMarkSnapshot(
                        modifierSource.StableStateKey,
                        state.MarkTargetUnitId,
                        state.MarkExpiresAtTu,
                        modifierSource
                    )
                );
            }
        }
        return result;
    }

    private BattleEquipmentRangedMarkSnapshot ResolveConsumableMark(
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentRangedCommandState command,
        DamageResolutionContext context
    )
    {
        int now = context?.BattleState?.timeline?.current_tu
            ?? _runtime?.GetState()?.timeline?.current_tu
            ?? 0;
        foreach (BattleEquipmentRangedMarkSnapshot mark in command.MarksAtCommandStart)
        {
            if (
                mark.TargetUnitId != target.unit_id
                || mark.ExpiresAtTu <= now
                || command.HasConsumedMark(mark.SourceStateKey)
                || !IsSourceActive(source, mark.Source)
            )
            {
                continue;
            }
            if (
                source.EquipmentRangedRuntimeState.TryGet(
                    mark.SourceStateKey,
                    out BattleEquipmentRangedSourceRuntimeState state
                )
                && state.MarkTargetUnitId == target.unit_id
                && state.MarkExpiresAtTu == mark.ExpiresAtTu
            )
            {
                return mark;
            }
        }
        return null;
    }

    private void CommitMarkConsumption(
        BattleUnitState source,
        BattleUnitState target,
        BattleEquipmentRangedCommandState command,
        BattleEquipmentRangedMarkSnapshot mark
    )
    {
        command.CommitConsumedMark(mark.SourceStateKey);
        if (
            source.EquipmentRangedRuntimeState.TryGet(
                mark.SourceStateKey,
                out BattleEquipmentRangedSourceRuntimeState state
            )
            && state.MarkTargetUnitId == mark.TargetUnitId
            && state.MarkExpiresAtTu == mark.ExpiresAtTu
        )
        {
            state.MarkTargetUnitId = "";
            state.MarkExpiresAtTu = 0;
            command.EventBatch?.AddLogLine(
                $"{target?.display_name ?? "目标"} 的{ResolveMarkDisplayLabel(mark.Source?.Modifier)}被本次远程攻击消耗。"
            );
            if (target != null)
                _runtime?.AppendChangedUnitId(command.EventBatch, target.unit_id);
        }
    }

    private int ResolveMarkFlatBonus(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        int result = 0;
        foreach (BattleEquipmentRangedModifierSource modifierSource in command.Sources)
        {
            if (IsSourceActive(source, modifierSource))
                result = Math.Max(result, modifierSource.Modifier?.MarkDamageFlatBonus ?? 0);
        }
        return Math.Max(result, 0);
    }

    private BattleEquipmentRangedModifierSource ResolveBestFirstHitBonusSource(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        BattleEquipmentRangedModifierSource result = null;
        foreach (BattleEquipmentRangedModifierSource candidate in command.Sources)
        {
            if (
                candidate.Modifier?.FirstHitBonusDice == null
                || !IsSourceActive(source, candidate)
            )
            {
                continue;
            }
            if (result == null || CompareSource(candidate, result) < 0)
                result = candidate;
        }
        return result;
    }

    private BattleEquipmentRangedModifierSource ResolveSelectedAugmentSource(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        BattleEquipmentRangedModifierSource result = null;
        foreach (BattleEquipmentRangedModifierSource candidate in command.Sources)
        {
            if (
                candidate.Modifier?.ModifierId != command.AugmentModifierId
                || (command.AugmentMode == BattleEquipmentRangedAugmentMode.Burst
                    ? candidate.Modifier.BurstUsesPerBattle <= 0
                    : candidate.Modifier.VolleyUsesPerBattle <= 0)
                || !IsSourceActive(source, candidate)
            )
            {
                continue;
            }
            if (result == null || CompareSource(candidate, result) < 0)
                result = candidate;
        }
        return result;
    }

    private bool IsSourceActive(
        BattleUnitState source,
        BattleEquipmentRangedModifierSource expected
    )
    {
        foreach (BattleEquipmentRangedModifierSource active in CollectSources(source))
        {
            if (
                active.StableStateKey == expected.StableStateKey
                && active.Modifier?.ModifierId == expected.Modifier?.ModifierId
            )
            {
                return true;
            }
        }
        return false;
    }

    private static void AddDiceRange(
        DiceExpressionDefinition dice,
        int repetitions,
        ref int minimum,
        ref int maximum
    )
    {
        if (dice == null || repetitions <= 0)
            return;
        int diceMinimum = Math.Max(dice.FlatBonus, 0);
        int diceMaximum = Math.Max(dice.FlatBonus, 0);
        foreach (DiceExpressionTermDefinition term in dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>())
        {
            int count = Math.Max(term.DiceCount, 0);
            int sides = Math.Max(term.DiceSides, 0);
            diceMinimum = checked(diceMinimum + count);
            diceMaximum = checked(diceMaximum + count * sides);
        }
        minimum = checked(minimum + diceMinimum * repetitions);
        maximum = checked(maximum + diceMaximum * repetitions);
    }

    private static int ApplyPreviewMultiplier(int value, double multiplier) =>
        Math.Max((int)Math.Clamp(Math.Round(Math.Max(value, 0) * Math.Max(multiplier, 0.0),
            MidpointRounding.AwayFromZero), 0.0, int.MaxValue), 0);

    private void ReleaseReservation(
        BattleUnitState source,
        BattleEquipmentRangedCommandState command
    )
    {
        if (source == null || command?.ReservationHeld != true)
            return;
        if (command.AugmentMode == BattleEquipmentRangedAugmentMode.Burst)
        {
            ReleaseBurstReservation(source, command);
            return;
        }
        BattleEquipmentRangedSourceRuntimeState state =
            source.EquipmentRangedRuntimeState.GetOrCreate(command.ReservedSourceStateKey);
        state.VolleyReservations = Math.Max(state.VolleyReservations - 1, 0);
        command.ReservationHeld = false;
    }

    private AttackEffectResolutionResult ResolveSupplement(
        BattleUnitState source,
        BattleUnitState target,
        CombatEffectDefinition effect,
        DamageResolutionContext parentContext,
        StringName skillId,
        BattleDamageMultiplierPolicy multiplierPolicy
    )
    {
        if (source == null || target == null || effect == null || _damageResolver == null)
            return default;
        DamageResolutionContext context = DamageResolutionContext
            .ForSkill(skillId)
            .WithBattleState(parentContext?.BattleState ?? _runtime?.GetState())
            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus)
            .WithDamageMultiplierPolicy(multiplierPolicy)
            .WithDamageApplicationHookContext(
                parentContext?.DamageApplicationHookBatch,
                BattleEffectOrigin.EquipmentAbility()
            );
        if (parentContext?.IsPreview == true)
            context = context.WithPreviewMode();
        if (parentContext?.IsDetachedPreview == true)
            context = context.WithDetachedPreviewMode();
        return _damageResolver.ResolveEffects(source, target, new[] { effect }, context);
    }

    private static CombatEffectDefinition BuildDiceDamageEffect(
        DiceExpressionDefinition dice,
        StringName damageTag,
        int flatBonus
    )
    {
        DiceExpressionTermDefinition term =
            dice?.Terms != null && dice.Terms.Count > 0 ? dice.Terms[0] : null;
        return BattleRuntimeEffectDefinitions.Damage(
            damageTag,
            term?.DiceCount ?? 0,
            term?.DiceSides ?? 0,
            Math.Max(flatBonus + (dice?.FlatBonus ?? 0), 0)
        );
    }

    private static bool IsQualifiedMainDirect(
        BattleEquipmentRangedCommandState command,
        DamageResolutionContext context
    ) =>
        command?.Qualified == true
        && context?.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect
        && context.SkillId == command.SkillId;

    private bool IsEnhanced(BattleUnitState source)
    {
        IReadOnlyList<StringName> tags =
            _runtime?.GetState()?.GetEnvironmentSnapshot()?.GlobalEnvironmentTags
            ?? Array.Empty<StringName>();
        return tags.Contains(NightTag)
            || (
                source != null
                && _runtime?.GetState() != null
                && _runtime.GetGridService() != null
                && BattleLocalIlluminationRules.IsUnitMoonlit(
                    _runtime.GetState(),
                    _runtime.GetGridService(),
                    new BattleUnitReadView(source)
                )
            );
    }

    private static bool IsLegalEnemy(BattleUnitState source, BattleUnitState target) =>
        source?.IsAlive() == true
        && target?.IsAlive() == true
        && source.faction_id != target.faction_id;

    private static bool IsEnemyTargetIncludingDefeated(
        BattleUnitState source,
        BattleUnitState target
    ) => source != null
        && target != null
        && source.unit_id != target.unit_id
        && source.faction_id != target.faction_id;

    private static bool HasDamageEffect(IReadOnlyList<CombatEffectDefinition> effects)
    {
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
            if (effect?.EffectKind == BattleEffectKind.Damage)
                return true;
        return false;
    }

    private static CombatEffectDefinition FirstDamageEffect(
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
            if (effect?.EffectKind == BattleEffectKind.Damage)
                return effect;
        return null;
    }

    private static int CompareSource(
        BattleEquipmentRangedModifierSource left,
        BattleEquipmentRangedModifierSource right
    )
    {
        int modifier = string.CompareOrdinal(
            left?.Modifier?.ModifierId.ToString() ?? "",
            right?.Modifier?.ModifierId.ToString() ?? ""
        );
        if (modifier != 0)
            return modifier;
        int binding = string.CompareOrdinal(
            left?.BindingId.ToString() ?? "",
            right?.BindingId.ToString() ?? ""
        );
        if (binding != 0)
            return binding;
        return string.CompareOrdinal(
            left?.EffectiveInstanceKey.ToString() ?? "",
            right?.EffectiveInstanceKey.ToString() ?? ""
        );
    }

    private static AttackEffectResolutionResult MergeDamage(
        AttackEffectResolutionResult parent,
        AttackEffectResolutionResult child
    )
    {
        parent.Applied |= child.Applied;
        parent.Damage += Math.Max(child.Damage, 0);
        parent.HpDamage += Math.Max(child.HpDamage, 0);
        parent.ShieldAbsorbed += Math.Max(child.ShieldAbsorbed, 0);
        parent.TemporaryHpAbsorbed += Math.Max(child.TemporaryHpAbsorbed, 0);
        parent.ShieldBroken |= child.ShieldBroken;
        parent.HasDamageEvent |= child.HasDamageEvent;
        parent.AnyImmune |= child.AnyImmune;
        parent.AnyHalf |= child.AnyHalf;
        parent.AnyDouble |= child.AnyDouble;
        parent.FixedMitigationTotal += Math.Max(child.FixedMitigationTotal, 0);
        parent.DamageEvents = MergeArrays(parent.DamageEvents, child.DamageEvents);
        parent.EquipmentDurabilityEvents = MergeArrays(
            parent.EquipmentDurabilityEvents,
            child.EquipmentDurabilityEvents
        );
        parent.Diagnostics = MergeArrays(parent.Diagnostics, child.Diagnostics);
        return parent;
    }

    private static T[] MergeArrays<T>(T[] first, T[] second)
    {
        int firstCount = first?.Length ?? 0;
        int secondCount = second?.Length ?? 0;
        if (firstCount == 0)
            return secondCount == 0 ? Array.Empty<T>() : (T[])second.Clone();
        if (secondCount == 0)
            return first;
        var merged = new T[firstCount + secondCount];
        Array.Copy(first, merged, firstCount);
        Array.Copy(second, 0, merged, firstCount, secondCount);
        return merged;
    }

    private static string ResolveMarkDisplayLabel(EquipmentRangedModifierDefinition modifier) =>
        string.IsNullOrWhiteSpace(modifier?.MarkDisplayLabel)
            ? "远程标记"
            : modifier.MarkDisplayLabel.Trim();

    private static string ResolveVolleyDisplayLabel(EquipmentRangedModifierDefinition modifier) =>
        string.IsNullOrWhiteSpace(modifier?.VolleyDisplayLabel)
            ? "齐射"
            : modifier.VolleyDisplayLabel.Trim();
}
