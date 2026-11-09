using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentRitualRuntime
{
    private readonly BattleState _state;
    private readonly BattleConcealmentService _concealment;
    private readonly Action<BattleUnitState, BattleEventBatch, string> _removeSummon;
    private readonly Func<BattleUnitState, StringName, StringName, bool> _hasSource;
    internal BattleEquipmentRitualRuntime(BattleState state, BattleConcealmentService concealment,
        Action<BattleUnitState, BattleEventBatch, string> removeSummon,
        Func<BattleUnitState, StringName, StringName, bool> hasSource)
    { _state = state; _concealment = concealment; _removeSummon = removeSummon; _hasSource = hasSource; }

    internal bool Begin(BattleUnitState owner, BattleUnitState summon,
        BattleEquipmentAbilitySourceReadView source, EquipmentAbilityBindingDefinition binding,
        EquipmentRitualProfileDefinition profile, int expiresAtTu,
        int frozenOnHitSaveDc, BattleSaveContext saveContext = default)
    {
        if (owner == null || summon == null || source == null || binding == null || profile == null
            || owner.EquipmentRitualState.Phase is BattleEquipmentRitualPhase.Active or BattleEquipmentRitualPhase.Ending)
            return false;
        CombatEffectDefinition effect = EndSaveEffect(profile);
        BattleSaveProbabilityResult frozen = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(owner, owner, effect, saveContext);
        int sequence = owner.EquipmentRitualState.Sequence + 1;
        var ritual = new BattleEquipmentRitualState
        {
            Phase = BattleEquipmentRitualPhase.Active,
            Token = $"equipment_ritual:{owner.unit_id}:{sequence}", Sequence = sequence,
            SourceEquipmentInstanceId = source.SourceEquipmentInstanceId, BindingId = binding.BindingId,
            SummonUnitId = summon.unit_id, ExpiresAtTu = expiresAtTu, Profile = profile,
            FrozenSaveAbilityValue = frozen.AbilityValue, FrozenSaveAbilityModifier = frozen.AbilityModifier,
            FrozenSaveBonus = frozen.Bonus,
            FrozenSaveAdvantage = frozen.AdvantageState, FrozenOnHitSaveDc = frozenOnHitSaveDc,
        };
        owner.EquipmentRitualState = ritual;
        if (profile.ObservationRadius > 0)
            _concealment?.GrantObservationSense(owner, ritual.Token, expiresAtTu, profile.ObservationRadius,
                profile.SeeInvisible, profile.IgnoreMagicalDarkness);
        return true;
    }

    internal bool OnInsightConsumed(BattleUnitState owner, int now) =>
        owner != null && BattleEquipmentRitualRules.TryPrepare(owner.EquipmentRitualState, now);

    internal BattleUnitState FindRitualOwner(BattleUnitState summon)
    {
        if (summon?.ai_blackboard?.summoned != true) return null;
        if (!_state.TryGetUnitTyped(summon.ai_blackboard.summon_source_unit_id, out var owner)) return null;
        return owner?.EquipmentRitualState?.SummonUnitId == summon.unit_id ? owner : null;
    }

    internal bool HasActiveUnderwaterBreathing(BattleUnitState owner, int now) =>
        owner?.EquipmentRitualState?.IsActive(now) == true
        && owner.EquipmentRitualState.Profile?.UnderwaterBreathing == true;

    // Invoke after the ordinary attack hit is confirmed, then execute the returned
    // effect through the canonical damage/status resolver exactly once.
    internal bool TryCreateOnHitEffect(BattleUnitState summon, BattleUnitState target,
        int now, out CombatEffectDefinition effect)
    {
        effect = null;
        var ritual = FindRitualOwner(summon)?.EquipmentRitualState;
        if (target?.IsAlive() != true || ritual?.IsActive(now) != true
            || ritual.Profile.OnHitStatusId == "" || now < ritual.NextOnHitSaveAtTu)
            return false;
        var candidate = BattleRuntimeEffectDefinitions.Create("status",
            statusId: ritual.Profile.OnHitStatusId,
            saveDc: ritual.FrozenOnHitSaveDc, saveAbility: ritual.Profile.OnHitSaveAbility,
            saveTag: BattleStatusSemanticTable.GetApplicationImmunityTag(ritual.Profile.OnHitStatusId),
            appliedStatusDurationTu: ritual.Profile.OnHitStatusDurationTu,
            durationTu: ritual.Profile.OnHitStatusDurationTu);
        var preview = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(summon, target, candidate);
        if (preview.Immune || !preview.HasSave) return false;
        ritual.NextOnHitSaveAtTu = checked(now + ritual.Profile.OnHitCooldownTu);
        effect = candidate;
        return true;
    }

    internal void Refresh(BattleEventBatch batch, bool battleEnding = false)
    {
        int now = Math.Max(_state.timeline?.current_tu ?? 0, 0);
        foreach (var owner in _state.GetUnitsTyped())
        {
            var ritual = owner?.EquipmentRitualState;
            if (ritual?.Phase != BattleEquipmentRitualPhase.Active) continue;
            bool summonAlive = _state.TryGetUnitTyped(ritual.SummonUnitId, out var summon) && summon.IsAlive();
            if (battleEnding || !owner.IsAlive() || !summonAlive || now >= ritual.ExpiresAtTu
                || _hasSource?.Invoke(owner, ritual.SourceEquipmentInstanceId, ritual.BindingId) != true)
                End(owner, batch);
        }
    }

    internal bool End(BattleUnitState owner, BattleEventBatch batch, BattleSaveContext saveContext = default)
    {
        var ritual = owner?.EquipmentRitualState;
        if (ritual?.Phase != BattleEquipmentRitualPhase.Active) return false;
        ritual.Phase = BattleEquipmentRitualPhase.Ending;
        ritual.PreparationExpiresAtTu = -1;
        _concealment?.RemoveObservationSense(owner, ritual.Token);
        if (_state.TryGetUnitTyped(ritual.SummonUnitId, out var summon) && summon.IsAlive())
            _removeSummon?.Invoke(summon, batch, "仪式结束，召唤单位消散。");
        var frozenTarget = new BattleUnitState { unit_id = owner.unit_id };
        frozenTarget.attribute_snapshot.SetValue(ritual.Profile.EndSaveAbility, ritual.FrozenSaveAbilityValue);
        // The canonical resolver computes the same ability modifier and natural-roll rules.
        frozenTarget.attribute_snapshot.SetValue(ritual.Profile.EndSaveAbility + "_modifier",
            ritual.FrozenSaveAbilityModifier);
        frozenTarget.ReplaceSaveBonusesTyped(new Dictionary<StringName, int>
            { [ritual.Profile.EndSaveAbility] = ritual.FrozenSaveBonus });
        StringName tag = "equipment_ritual_cost";
        frozenTarget.ReplaceSaveTagsTyped(
            ritual.FrozenSaveAdvantage == "advantage" ? new[] { tag } : Array.Empty<StringName>(),
            ritual.FrozenSaveAdvantage == "disadvantage" ? new[] { tag } : Array.Empty<StringName>(),
            Array.Empty<StringName>());
        BattleSaveResult save = BattleSaveResolver.ResolveSaveResult(frozenTarget, frozenTarget,
            EndSaveEffect(ritual.Profile), saveContext);
        if (!save.Success)
        {
            int previous = owner.PersistentHpMaxPenalty;
            owner.PersistentHpMaxPenalty = Math.Max(previous, ritual.Profile.HpMaxPenalty);
            int delta = owner.PersistentHpMaxPenalty - previous;
            int hpMax = BattleEquipmentRitualRules.ApplyHpMaxPenalty(
                owner.attribute_snapshot.GetValue(AttributeService.HP_MAX), delta);
            owner.attribute_snapshot.SetValue(AttributeService.HP_MAX, hpMax);
            owner.SetCurrentHp(Math.Min(owner.GetCurrentHp(), hpMax));
        }
        ritual.Phase = BattleEquipmentRitualPhase.Settled;
        batch?.AddChangedUnitId(owner.unit_id);
        return true;
    }

    private static CombatEffectDefinition EndSaveEffect(EquipmentRitualProfileDefinition profile) =>
        BattleRuntimeEffectDefinitions.Create("status", saveAbility: profile.EndSaveAbility,
            saveDc: profile.EndSaveDc, saveTag: "equipment_ritual_cost");
}
